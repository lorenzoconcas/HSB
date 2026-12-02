using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using HSB.Constants.TLS.Manual;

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

/// <summary>HTTP/1.x over one connection: a plain socket, a native <see cref="SslStream"/> or the experimental TLS handler.</summary>
internal sealed class ConnectionResponseTransport(Socket socket, SslStream? sslStream, Tls12Handler? tlsHandler)
    : IResponseTransport
{
    public void Write(ReadOnlyMemory<byte> data)
    {
        if (data.IsEmpty)
        {
            return;
        }

        if (tlsHandler != null)
        {
            if (MemoryMarshal.TryGetArray(data, out var segment) && segment.Array != null)
            {
                tlsHandler.Write(segment.Array, segment.Offset, segment.Count);
            }
            else
            {
                var bytes = data.ToArray();
                tlsHandler.Write(bytes, 0, bytes.Length);
            }
        }
        else if (sslStream != null)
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
        if (tlsHandler != null)
        {
            Write(data);
        }
        else if (sslStream != null)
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
        if (tlsHandler != null)
        {
            return tlsHandler.Read(buffer, offset, count);
        }

        return sslStream != null
            ? sslStream.Read(buffer, offset, count)
            : socket.Receive(buffer, offset, count, SocketFlags.None);
    }

    public ValueTask<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        if (tlsHandler != null)
        {
            // The experimental handler has no async API; keep it off the caller's thread.
            return new ValueTask<int>(Task.Run(() => tlsHandler.Read(buffer, offset, count), cancellationToken));
        }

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
