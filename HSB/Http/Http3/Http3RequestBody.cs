// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Net.Quic;
using HSB.Constants;
using HSB.Http.Http2;

namespace HSB.Http.Http3;

/// <summary>
/// The streamed body of an HTTP/3 request, parsed from the QUIC stream only as the handler reads: what is not read stays
/// in QUIC's receive window, so a slow handler slows the sender.
/// </summary>
internal sealed class Http3RequestBody(
    Http3StreamReader reader,
    HttpOptions http,
    long? declaredLength,
    long limit,
    Action<long, string> failConnection,
    Action peerAborted,
    CancellationToken lifetime) : LiveRequestBody(declaredLength)
{
    private long frameRemaining;
    private long received;
    private bool trailersSeen;
    private bool completed;
    private HttpRequestRejectedException? failure;

    public override bool IsComplete => completed;

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (failure != null)
        {
            throw failure;
        }

        if (completed || buffer.IsEmpty)
        {
            return 0;
        }

        // cancelling a QUIC read stops the receiving side of the stream only: the response can still be sent
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(lifetime, cancellationToken);
        idle.CancelAfter(TimeSpan.FromSeconds(http.BodyReadTimeoutSeconds));
        try
        {
            while (frameRemaining == 0)
            {
                if (!await NextFrameAsync(idle.Token))
                {
                    return 0;
                }
            }

            var read = await reader.ReadSomeAsync(buffer[..(int) Math.Min(buffer.Length, frameRemaining)], idle.Token);
            if (read <= 0)
            {
                throw new EndOfStreamException("The stream ended inside a frame");
            }

            frameRemaining -= read;
            return read;
        }
        catch (HttpRequestRejectedException e)
        {
            failure = e;
            throw;
        }
        catch (OperationCanceledException) when (idle.IsCancellationRequested && !lifetime.IsCancellationRequested &&
                                                 !cancellationToken.IsCancellationRequested)
        {
            throw failure = HttpRequestRejectedException.RequestTimeout("Body receive timeout");
        }
        catch (Http3ConnectionException e)
        {
            failConnection(e.Error, e.Message);
            throw failure = HttpRequestRejectedException.BadRequest("Invalid HTTP/3 request stream");
        }
        catch (QpackException)
        {
            failConnection(Http3Error.QpackDecompressionFailed, "field section cannot be decoded");
            throw failure = HttpRequestRejectedException.BadRequest("Invalid trailers");
        }
        catch (Exception e) when (e is OperationCanceledException or QuicException or ObjectDisposedException or IOException)
        {
            peerAborted();
            throw failure = HttpRequestRejectedException.BadRequest("The request body was cut short");
        }
    }

    /// <summary>Reads the next frame header; false when the request ended.</summary>
    private async ValueTask<bool> NextFrameAsync(CancellationToken cancellationToken)
    {
        var type = await reader.ReadVarintAsync(cancellationToken);
        if (type == null)
        {
            if (DeclaredLength is { } declared && received != declared)
            {
                throw HttpRequestRejectedException.BadRequest("Content-Length does not match the body");
            }

            completed = true;
            return false;
        }

        var length = await reader.ReadVarintAsync(cancellationToken) ?? throw new EndOfStreamException();
        switch (type.Value)
        {
            case Http3FrameType.Data:
                if (trailersSeen)
                {
                    throw new Http3ConnectionException(Http3Error.FrameUnexpected, "DATA after the trailers");
                }

                received += length;
                if (received > limit)
                {
                    throw HttpRequestRejectedException.FromStatus(HttpCodes.PAYLOAD_TOO_LARGE, "Request body too large");
                }

                if (DeclaredLength is { } declared && received > declared)
                {
                    throw HttpRequestRejectedException.BadRequest("Content-Length does not match the body");
                }

                frameRemaining = length;
                break;
            case Http3FrameType.Headers:
                if (trailersSeen)
                {
                    throw new Http3ConnectionException(Http3Error.FrameUnexpected, "too many HEADERS frames");
                }

                if (length > http.MaxHeaderSizeBytes)
                {
                    throw HttpRequestRejectedException.BadRequest("Trailers too large");
                }

                var payload = new byte[length];
                await reader.ReadExactAsync(payload, cancellationToken);
                if (Qpack.Decode(payload, http.MaxHeaderSizeBytes, http.MaxHeaderSizeBytes).Any(h => h.Name.StartsWith(':')))
                {
                    throw HttpRequestRejectedException.BadRequest("Pseudo-header in trailers");
                }

                trailersSeen = true;
                break;
            case Http3FrameType.CancelPush or Http3FrameType.Settings or Http3FrameType.PushPromise
                or Http3FrameType.GoAway or Http3FrameType.MaxPushId or 0x02 or 0x06 or 0x08 or 0x09:
                throw new Http3ConnectionException(Http3Error.FrameUnexpected, "frame not allowed on a request stream");
            default:
                await reader.SkipAsync(length, cancellationToken); // unknown frame types are ignored
                break;
        }

        return true;
    }
}
