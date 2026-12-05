// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Buffers;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace HSB.Http;

internal static class TransportConnectionFactory
{
    public static ITransportConnection Create(Socket socket, SslStream? sslStream)
    {
        if (sslStream != null)
        {
            return new SslTransportConnection(socket, sslStream);
        }

        return new SocketTransportConnection(socket);
    }
}

internal sealed class SocketTransportConnection : ITransportConnection
{
    private readonly Socket socket;
    private int closed;

    public SocketTransportConnection(Socket socket)
    {
        this.socket = socket;
    }

    public Socket Socket => socket;
    public EndPoint? RemoteEndPoint => socket.RemoteEndPoint;

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        return socket.ReceiveAsync(buffer, SocketFlags.None, cancellationToken);
    }

    public ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        return WriteAllAsync(buffer, cancellationToken);
    }

    public void SetTimeouts(int receiveTimeoutMilliseconds, int sendTimeoutMilliseconds)
    {
        socket.ReceiveTimeout = receiveTimeoutMilliseconds;
        socket.SendTimeout = sendTimeoutMilliseconds;
    }

    public void Close()
    {
        if (Interlocked.Exchange(ref closed, 1) == 1)
        {
            return;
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

    public void Dispose()
    {
        Close();
    }

    private async ValueTask WriteAllAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken)
    {
        var totalSent = 0;
        while (totalSent < buffer.Length)
        {
            totalSent += await socket.SendAsync(buffer[totalSent..], SocketFlags.None, cancellationToken);
        }
    }
}

internal sealed class SslTransportConnection : ITransportConnection
{
    private readonly Socket socket;
    private readonly SslStream sslStream;
    private int closed;

    public SslTransportConnection(Socket socket, SslStream sslStream)
    {
        this.socket = socket;
        this.sslStream = sslStream;
    }

    public Socket Socket => socket;
    public EndPoint? RemoteEndPoint => socket.RemoteEndPoint;

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        return sslStream.ReadAsync(buffer, cancellationToken);
    }

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        await sslStream.WriteAsync(buffer, cancellationToken);
        await sslStream.FlushAsync(cancellationToken);
    }

    public void SetTimeouts(int receiveTimeoutMilliseconds, int sendTimeoutMilliseconds)
    {
        socket.ReceiveTimeout = receiveTimeoutMilliseconds;
        socket.SendTimeout = sendTimeoutMilliseconds;
        sslStream.ReadTimeout = receiveTimeoutMilliseconds;
        sslStream.WriteTimeout = sendTimeoutMilliseconds;
    }

    public void Close()
    {
        if (Interlocked.Exchange(ref closed, 1) == 1)
        {
            return;
        }

        try
        {
            sslStream.Dispose();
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

    public void Dispose()
    {
        Close();
    }
}

