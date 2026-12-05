// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Net.Security;
using System.Net.Sockets;

namespace HSB;

/// <summary>
/// Where a <see cref="Response"/> writes its bytes and where upgraded protocols (WebSocket) read from. The response
/// knows nothing about sockets or TLS: HTTP/1.1 uses <see cref="ConnectionResponseTransport"/>, other protocols
/// (HTTP/2 streams multiplexed on one connection) provide their own implementation.
/// </summary>
internal interface IResponseTransport
{
    void Write(ReadOnlyMemory<byte> data);
    ValueTask WriteAsync(ReadOnlyMemory<byte> data);
    int Read(byte[] buffer, int offset, int count);
    ValueTask<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken);
    void SetReadTimeout(int milliseconds);
    void SetWriteTimeout(int milliseconds);

    /// <summary>Closes the connection; never throws.</summary>
    void Close();
}

/// <summary>HTTP/1.x over one connection: a plain socket, or an <see cref="SslStream"/>.</summary>
internal sealed class ConnectionResponseTransport(Socket socket, SslStream? sslStream)
    : IResponseTransport
{
    public void Write(ReadOnlyMemory<byte> data)
    {
        if (data.IsEmpty)
        {
            return;
        }

        if (sslStream != null)
        {
            sslStream.Write(data.Span);
        }
        else
        {
            var totalSent = 0;
            while (totalSent < data.Length)
            {
                var sent = socket.Send(data.Span[totalSent..], SocketFlags.None);
                if (sent <= 0)
                {
                    throw new SocketException((int) SocketError.ConnectionReset);
                }

                totalSent += sent;
            }
        }
    }

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> data)
    {
        if (sslStream != null)
        {
            await sslStream.WriteAsync(data);
            await sslStream.FlushAsync();
        }
        else
        {
            var sent = 0;
            while (sent < data.Length)
            {
                sent += await socket.SendAsync(data[sent..], SocketFlags.None);
            }
        }
    }

    public int Read(byte[] buffer, int offset, int count)
    {
        return sslStream != null
            ? sslStream.Read(buffer, offset, count)
            : socket.Receive(buffer, offset, count, SocketFlags.None);
    }

    public ValueTask<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        return sslStream != null
            ? sslStream.ReadAsync(buffer.AsMemory(offset, count), cancellationToken)
            : socket.ReceiveAsync(buffer.AsMemory(offset, count), SocketFlags.None, cancellationToken);
    }

    public void SetReadTimeout(int milliseconds)
    {
        socket.ReceiveTimeout = milliseconds;
        if (sslStream != null)
        {
            sslStream.ReadTimeout = milliseconds;
        }
    }

    public void SetWriteTimeout(int milliseconds)
    {
        socket.SendTimeout = milliseconds;
        if (sslStream != null)
        {
            sslStream.WriteTimeout = milliseconds;
        }
    }

    public void Close()
    {
        try
        {
            sslStream?.Close();
        }
        catch
        {
            // ignored
        }

        try
        {
            socket.Shutdown(SocketShutdown.Both);
        }
        catch
        {
            // ignored
        }

        try
        {
            socket.Close();
        }
        catch
        {
            // ignored
        }
    }
}
