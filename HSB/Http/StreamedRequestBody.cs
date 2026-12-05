// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Net.Sockets;
using HSB.Constants;

namespace HSB.Http;

/// <summary>
/// The body of a <c>[StreamBody]</c> request as the handler sees it. Over the framing streams it adds the delayed
/// "100 Continue", turns every failure into an <see cref="IOException"/> (remembering which status the client should
/// get) and refuses to report a truncated body as complete.
/// </summary>
internal sealed class StreamedRequestBody(Stream framed, ITransportConnection transport, bool expectContinue, bool ownsConnection) : Stream
{
    private bool continuePending = expectContinue;
    private bool closed;
    private long position;

    /// <summary>Why reading failed, when it did.</summary>
    public HttpRequestRejectedException? Failure { get; private set; }

    /// <summary>The framing stream underneath, which knows where the next request starts.</summary>
    public Stream Framed => framed;

    public bool IsComplete => framed switch
    {
        RequestBodyStream fixedLength => fixedLength.IsComplete,
        ChunkedRequestBodyStream chunked => chunked.IsComplete,
        LiveRequestBody live => live.IsComplete,
        _ => true
    };

    /// <summary>
    /// True while unread body bytes still travel on a connection of this request's own: it cannot carry another request.
    /// </summary>
    public bool BlocksConnection => ownsConnection && !IsComplete;

    /// <summary>Once the response has started an interim "100 Continue" would corrupt it.</summary>
    public void ResponseStarted() => continuePending = false;

    public override bool CanRead => !closed;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => framed is RequestBodyStream or LiveRequestBody {DeclaredLength: not null} ? framed.Length : throw new NotSupportedException("The length of a chunked body is not known in advance");

    public override long Position
    {
        get => position;
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(closed, this);
        if (Failure != null)
        {
            throw new IOException(Failure.Message, Failure);
        }

        if (buffer.IsEmpty || IsComplete)
        {
            return 0;
        }

        try
        {
            if (continuePending)
            {
                continuePending = false;
                await transport.WriteAsync("HTTP/1.1 100 Continue\r\n\r\n"u8.ToArray(), cancellationToken);
            }

            var read = await framed.ReadAsync(buffer, cancellationToken);
            if (read <= 0 && !IsComplete)
            {
                throw HttpRequestRejectedException.BadRequest("The connection closed before the whole body arrived");
            }

            position += read;
            return read;
        }
        catch (HttpRequestRejectedException e)
        {
            Failure = e;
            throw new IOException(e.Message, e);
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException or IOException)
        {
            Failure = HttpRequestRejectedException.FromStatus(HttpCodes.BAD_REQUEST, "The request body could not be read");
            throw new IOException(Failure.Message, e);
        }
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        // A handler that disposes the stream (a "using" is natural) must not hide how much of the body was consumed.
        base.Dispose(disposing);
    }

    /// <summary>Ends the life of the body: called by the server when the request is over.</summary>
    public void Release()
    {
        if (!closed)
        {
            closed = true;
            framed.Dispose();
        }
    }
}
