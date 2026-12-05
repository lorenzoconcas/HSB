// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace HSB.Http;

internal sealed class RequestBodyStream : Stream
{
    private readonly ITransportConnection transport;
    private readonly long contentLength;
    private ReadOnlyMemory<byte> bufferedPrefix;
    private readonly ReadOnlyMemory<byte> bytesBeyondTheBody;
    private long remainingBytes;
    private long position;
    private bool disposed;

    public RequestBodyStream(ITransportConnection transport, ReadOnlyMemory<byte> bufferedPrefix, long contentLength)
    {
        this.transport = transport;
        this.contentLength = Math.Max(0, contentLength);
        // Bytes that arrived together with the head but are past this body: the start of the next request.
        bytesBeyondTheBody = bufferedPrefix.Length > Math.Max(0, contentLength)
            ? bufferedPrefix[(int)Math.Max(0, contentLength)..]
            : ReadOnlyMemory<byte>.Empty;
        this.bufferedPrefix = bufferedPrefix.Length > contentLength
            ? bufferedPrefix[..(int)contentLength]
            : bufferedPrefix;
        remainingBytes = Math.Max(0, contentLength - this.bufferedPrefix.Length);
    }

    /// <summary>How long one read may wait for the client; zero means forever.</summary>
    public TimeSpan IdleTimeout { get; set; }

    /// <summary>True once the whole declared body has been consumed.</summary>
    public bool IsComplete => remainingBytes <= 0 && bufferedPrefix.IsEmpty;

    /// <summary>Bytes read from the transport that follow this body (pipelined next request).</summary>
    public ReadOnlyMemory<byte> Remaining => bytesBeyondTheBody;

    public override bool CanRead => !disposed;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => contentLength;
    public override long Position
    {
        get => position;
        set => throw new NotSupportedException();
    }

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        return ReadAsync(buffer.AsMemory(offset, count)).GetAwaiter().GetResult();
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        if (buffer.Length == 0)
        {
            return 0;
        }

        var totalRead = 0;
        if (!bufferedPrefix.IsEmpty)
        {
            var copyLength = Math.Min(bufferedPrefix.Length, buffer.Length);
            bufferedPrefix[..copyLength].CopyTo(buffer);
            bufferedPrefix = bufferedPrefix[copyLength..];
            position += copyLength;
            totalRead += copyLength;

            // Hand over what is already here: waiting for more would delay a reader that processes the body as it arrives.
            return totalRead;
        }

        if (remainingBytes <= 0)
        {
            return totalRead;
        }

        var requestedRead = (int)Math.Min(buffer.Length, remainingBytes);
        var read = await transport.ReadBodyAsync(buffer[..requestedRead], IdleTimeout, cancellationToken);
        if (read <= 0)
        {
            return totalRead;
        }

        remainingBytes -= read;
        position += read;
        return totalRead + read;
    }

    public override int ReadByte()
    {
        var buffer = new byte[1];
        var read = Read(buffer, 0, 1);
        return read == 0 ? -1 : buffer[0];
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
    }

    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }

    protected override void Dispose(bool disposing)
    {
        disposed = true;
        bufferedPrefix = ReadOnlyMemory<byte>.Empty;
        base.Dispose(disposing);
    }
}
