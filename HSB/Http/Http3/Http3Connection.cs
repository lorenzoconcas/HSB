// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Net.Quic;
using System.Net.Sockets;
using HSB.Http.Http2;

namespace HSB.Http.Http3;

/// <summary>
/// One HTTP/3 connection (RFC 9114) on top of a QUIC connection: the control stream and the (idle) QPACK streams, one
/// task per request stream, and the same request validation and response bridge as HTTP/2.
/// </summary>
internal sealed class Http3Connection
{
    private readonly QuicConnection connection;
    private readonly HttpOptions http;
    private readonly Http3Options options;
    private readonly Func<Http2Request, StreamResponseTransport, Task> handler;
    private readonly CancellationToken shutdown;
    private readonly Func<string, string, long?>? streamedBodyLimit;
    private readonly SemaphoreSlim concurrency;
    private readonly CancellationTokenSource lifetime;

    // the unidirectional streams we opened must stay referenced: a collected QuicStream is aborted, and the peer treats
    // the closure of a control or QPACK stream as a connection error
    private readonly List<QuicStream> ownStreams = [];

    // set once per connection; the streams are handled in parallel, so claiming one must be atomic
    private int controlSeen;
    private int encoderSeen;
    private int decoderSeen;
    private long bufferedBodyBytes;
    private long windowStart = Environment.TickCount64;
    private int aborts;

    private TimeSpan WriteTimeout => TimeSpan.FromSeconds(http.WriteTimeoutSeconds);

    public Http3Connection(QuicConnection connection, HttpOptions http, Func<Http2Request, StreamResponseTransport, Task> handler,
        CancellationToken shutdown, Func<string, string, long?>? streamedBodyLimit = null)
    {
        this.streamedBodyLimit = streamedBodyLimit;
        this.connection = connection;
        this.http = http;
        options = http.Http3;
        this.handler = handler;
        this.shutdown = shutdown;
        concurrency = new SemaphoreSlim(options.MaxConcurrentStreams);
        lifetime = CancellationTokenSource.CreateLinkedTokenSource(shutdown);
    }

    private CancellationToken Lifetime => lifetime.Token;

    public async Task RunAsync()
    {
        var closeCode = Http3Error.NoError;
        QuicStream? controlOut = null;
        try
        {
            // Opened in the background: a peer that grants no unidirectional stream credit must not stop us from accepting requests
            var opening = OpenControlStreamsAsync();
            _ = opening.ContinueWith(t => controlOut = t.Result, TaskContinuationOptions.OnlyOnRanToCompletion);
            _ = opening.ContinueWith(_ => Fail(Http3Error.InternalError, "cannot open the control streams"),
                TaskContinuationOptions.OnlyOnFaulted);
            while (!Lifetime.IsCancellationRequested)
            {
                var stream = await connection.AcceptInboundStreamAsync(Lifetime);
                if (stream.Type == QuicStreamType.Bidirectional)
                {
                    _ = Task.Run(() => HandleRequestStreamAsync(stream));
                }
                else
                {
                    _ = Task.Run(() => HandleUnidirectionalStreamAsync(stream));
                }
            }
        }
        catch (Http3ConnectionException e)
        {
            closeCode = e.Error;
        }
        catch (Exception e) when (e is OperationCanceledException or QuicException or ObjectDisposedException or IOException)
        {
            // the peer closed or the connection idled out, or the server is stopping
        }
        finally
        {
            lifetime.Cancel();
            try
            {
                if (shutdown.IsCancellationRequested && controlOut != null)
                {
                    // tell the client no new requests will be accepted
                    await controlOut.WriteAsync(Varint.Frame(Http3FrameType.GoAway, [0x00]).AsMemory());
                }
            }
            catch
            {
                // best effort
            }

            try
            {
                await connection.CloseAsync(closeCode);
            }
            catch
            {
                // already closed
            }

            await connection.DisposeAsync();
            foreach (var own in ownStreams)
            {
                try { await own.DisposeAsync(); } catch { /* already closed */ }
            }
        }
    }

    private async Task<QuicStream> OpenControlStreamsAsync()
    {
        var control = await connection.OpenOutboundStreamAsync(QuicStreamType.Unidirectional, Lifetime);
        ownStreams.Add(control);
        using var settings = new MemoryStream();
        Varint.Write(settings, Http3Setting.QpackMaxTableCapacity);
        Varint.Write(settings, 0);
        Varint.Write(settings, Http3Setting.MaxFieldSectionSize);
        Varint.Write(settings, http.MaxHeaderSizeBytes);
        Varint.Write(settings, Http3Setting.QpackBlockedStreams);
        Varint.Write(settings, 0);
        using var first = new MemoryStream();
        Varint.Write(first, Http3StreamType.Control);
        first.Write(Varint.Frame(Http3FrameType.Settings, settings.ToArray()));
        await control.WriteAsync(first.ToArray().AsMemory(), Lifetime);

        // the QPACK streams stay silent (no dynamic table) but are opened so a peer that expects them is satisfied
        var encoder = await connection.OpenOutboundStreamAsync(QuicStreamType.Unidirectional, Lifetime);
        ownStreams.Add(encoder);
        await encoder.WriteAsync(new byte[] { (byte) Http3StreamType.QpackEncoder }, Lifetime);
        var decoder = await connection.OpenOutboundStreamAsync(QuicStreamType.Unidirectional, Lifetime);
        ownStreams.Add(decoder);
        await decoder.WriteAsync(new byte[] { (byte) Http3StreamType.QpackDecoder }, Lifetime);
        return control;
    }

    private void Fail(long error, string message)
    {
        try
        {
            connection.CloseAsync(error).AsTask().ContinueWith(_ => { }, TaskScheduler.Default);
        }
        catch
        {
            // already closing
        }

        lifetime.Cancel();
        _ = message;
    }

    // ---------------------------------------------------------------- unidirectional streams

    private async Task HandleUnidirectionalStreamAsync(QuicStream stream)
    {
        try
        {
            var reader = new Http3StreamReader(stream);
            var type = await reader.ReadVarintAsync(Lifetime);
            if (type == null)
            {
                return;
            }

            switch (type.Value)
            {
                case Http3StreamType.Control:
                    if (Interlocked.Exchange(ref controlSeen, 1) == 1)
                    {
                        throw new Http3ConnectionException(Http3Error.StreamCreationError, "second control stream");
                    }

                    await ReadControlStreamAsync(reader);
                    throw new Http3ConnectionException(Http3Error.ClosedCriticalStream, "the control stream was closed");
                case Http3StreamType.QpackEncoder:
                    if (Interlocked.Exchange(ref encoderSeen, 1) == 1)
                    {
                        throw new Http3ConnectionException(Http3Error.StreamCreationError, "second QPACK encoder stream");
                    }

                    await DrainQpackStreamAsync(reader, Http3Error.QpackEncoderStreamError);
                    break;
                case Http3StreamType.QpackDecoder:
                    if (Interlocked.Exchange(ref decoderSeen, 1) == 1)
                    {
                        throw new Http3ConnectionException(Http3Error.StreamCreationError, "second QPACK decoder stream");
                    }

                    await DrainQpackStreamAsync(reader, Http3Error.QpackDecoderStreamError);
                    break;
                case Http3StreamType.Push:
                    throw new Http3ConnectionException(Http3Error.StreamCreationError, "clients cannot push");
                default:
                    stream.Abort(QuicAbortDirection.Read, Http3Error.StreamCreationError); // unknown types are ignored
                    break;
            }
        }
        catch (Http3ConnectionException e)
        {
            Fail(e.Error, e.Message);
        }
        catch (EndOfStreamException)
        {
        }
        catch (Exception e) when (e is OperationCanceledException or QuicException or ObjectDisposedException or IOException)
        {
        }
    }

    private async Task ReadControlStreamAsync(Http3StreamReader reader)
    {
        var settingsSeen = false;
        while (true)
        {
            var type = await reader.ReadVarintAsync(Lifetime);
            if (type == null)
            {
                return;
            }

            var length = await reader.ReadVarintAsync(Lifetime) ?? throw new EndOfStreamException();
            if (!settingsSeen && type != Http3FrameType.Settings)
            {
                throw new Http3ConnectionException(Http3Error.MissingSettings, "the first control frame must be SETTINGS");
            }

            switch (type.Value)
            {
                case Http3FrameType.Settings:
                    if (settingsSeen)
                    {
                        throw new Http3ConnectionException(Http3Error.FrameUnexpected, "second SETTINGS frame");
                    }

                    if (length > 4096)
                    {
                        throw new Http3ConnectionException(Http3Error.ExcessiveLoad, "SETTINGS too large");
                    }

                    var payload = new byte[length];
                    await reader.ReadExactAsync(payload, Lifetime);
                    ValidateSettings(payload);
                    settingsSeen = true;
                    break;
                case Http3FrameType.Data:
                case Http3FrameType.Headers:
                case Http3FrameType.PushPromise:
                case 0x02 or 0x06 or 0x08 or 0x09: // frame types reserved from HTTP/2
                    throw new Http3ConnectionException(Http3Error.FrameUnexpected, "frame not allowed on the control stream");
                default:
                    // GOAWAY, CANCEL_PUSH, MAX_PUSH_ID and unknown frames carry nothing we act on
                    await reader.SkipAsync(length, Lifetime);
                    break;
            }
        }
    }

    private static void ValidateSettings(byte[] payload)
    {
        var position = 0;
        while (position < payload.Length)
        {
            if (!Varint.TryRead(payload, ref position, out var id) || !Varint.TryRead(payload, ref position, out _))
            {
                throw new Http3ConnectionException(Http3Error.FrameError, "malformed SETTINGS");
            }

            if (id is 0x00 or 0x02 or 0x03 or 0x04 or 0x05)
            {
                throw new Http3ConnectionException(Http3Error.SettingsError, "a setting reserved from HTTP/2");
            }
        }
    }

    private async Task DrainQpackStreamAsync(Http3StreamReader reader, long errorCode)
    {
        // Without a dynamic table nothing meaningful arrives here; tolerate a little, refuse a flood.
        long total = 0;
        var scratch = new byte[256];
        while (true)
        {
            var b = await reader.ReadByteAsync(Lifetime);
            if (b < 0)
            {
                throw new Http3ConnectionException(Http3Error.ClosedCriticalStream, "a QPACK stream was closed");
            }

            if (++total > 64 * 1024)
            {
                throw new Http3ConnectionException(errorCode, "unexpected QPACK stream traffic");
            }

            _ = scratch;
        }
    }

    // ---------------------------------------------------------------- request streams

    private async Task HandleRequestStreamAsync(QuicStream stream)
    {
        var acquired = false;
        long bodyCounted = 0;
        try
        {
            await concurrency.WaitAsync(Lifetime);
            acquired = true;
            var (request, counted) = await ReadRequestAsync(stream);
            bodyCounted = counted;
            if (request == null)
            {
                return;
            }

            var live = request.LiveBody;
            var sink = new Http3StreamSink(stream, WriteTimeout, () => live?.IsComplete ?? true);
            var transport = new StreamResponseTransport(sink, string.Equals(request.Method, "HEAD", StringComparison.Ordinal));
            try
            {
                await handler(request, transport);
                await transport.CompleteAsync();
            }
            catch (Exception)
            {
                try { await transport.AbortAsync(); } catch { /* the stream is gone */ }
            }
        }
        catch (Http3ConnectionException e)
        {
            Fail(e.Error, e.Message);
        }
        catch (Http3StreamException e)
        {
            AbortStream(stream, e.Error);
        }
        catch (QpackException)
        {
            Fail(Http3Error.QpackDecompressionFailed, "field section cannot be decoded");
        }
        catch (Exception e) when (e is OperationCanceledException or QuicException or ObjectDisposedException or IOException or EndOfStreamException)
        {
            CountAbort();
        }
        finally
        {
            Interlocked.Add(ref bufferedBodyBytes, -bodyCounted);
            if (acquired)
            {
                concurrency.Release();
            }
            try { await stream.DisposeAsync(); } catch { /* already disposed */ }
        }
    }

    private void AbortStream(QuicStream stream, long error)
    {
        try
        {
            stream.Abort(QuicAbortDirection.Both, error);
        }
        catch
        {
            // already closed
        }

        CountAbort();
    }

    private void CountAbort()
    {
        var now = Environment.TickCount64;
        if (now - windowStart > 10_000)
        {
            windowStart = now;
            aborts = 0;
        }

        if (Interlocked.Increment(ref aborts) > options.MaxStreamAbortsPer10Seconds)
        {
            Fail(Http3Error.ExcessiveLoad, "too many aborted requests");
        }
    }

    /// <summary>
    /// Reads one request from its stream: all of it, or only the headers when the route streams its body. Null when it was
    /// answered or dropped on the way.
    /// </summary>
    private async Task<(Http2Request? Request, long Counted)> ReadRequestAsync(QuicStream stream)
    {
        var reader = new Http3StreamReader(stream);
        List<(string Name, string Value)>? headers = null;
        long? declaredLength = null;
        var body = new MemoryStream();
        var trailersSeen = false;
        var counted = 0L;

        try
        {
            while (true)
            {
                var type = await reader.ReadVarintAsync(Lifetime);
                if (type == null)
                {
                    break; // FIN
                }

                var length = await reader.ReadVarintAsync(Lifetime) ?? throw new EndOfStreamException();
                switch (type.Value)
                {
                    case Http3FrameType.Headers:
                    {
                        if (length > http.MaxHeaderSizeBytes)
                        {
                            throw new Http3StreamException(Http3Error.MessageError, "field section too large");
                        }

                        var payload = new byte[length];
                        await reader.ReadExactAsync(payload, Lifetime);
                        var decoded = Qpack.Decode(payload, http.MaxHeaderSizeBytes, http.MaxHeaderSizeBytes);
                        if (headers == null)
                        {
                            try
                            {
                                declaredLength = Http2RequestValidator.Validate(decoded, 0, out _);
                            }
                            catch (Http2StreamException e)
                            {
                                throw new Http3StreamException(Http3Error.MessageError, e.Message);
                            }

                            headers = decoded;

                            // a route that streams its body starts now; the rest of the stream is read by the handler
                            var head = Http2RequestValidator.Build(headers, []);
                            if (declaredLength != 0 && streamedBodyLimit?.Invoke(head.Method, head.Path) is { } limit)
                            {
                                if (declaredLength > limit)
                                {
                                    await RejectTooLargeAsync(stream);
                                    return (null, 0);
                                }

                                var live = new Http3RequestBody(reader, http, declaredLength, limit, Fail, CountAbort, Lifetime);
                                return (head with {LiveBody = live}, 0);
                            }
                        }
                        else if (!trailersSeen)
                        {
                            if (decoded.Any(h => h.Name.StartsWith(':')))
                            {
                                throw new Http3StreamException(Http3Error.MessageError, "pseudo-header in trailers");
                            }

                            trailersSeen = true;
                        }
                        else
                        {
                            throw new Http3ConnectionException(Http3Error.FrameUnexpected, "too many HEADERS frames");
                        }

                        break;
                    }
                    case Http3FrameType.Data:
                    {
                        if (headers == null || trailersSeen)
                        {
                            throw new Http3ConnectionException(Http3Error.FrameUnexpected, "DATA outside the message body");
                        }

                        if (body.Length + length > http.MaxBodySizeBytes ||
                            Interlocked.Add(ref bufferedBodyBytes, length) > http.MaxBodySizeBytes)
                        {
                            if (body.Length + length <= http.MaxBodySizeBytes)
                            {
                                Interlocked.Add(ref bufferedBodyBytes, -length);
                            }

                            await RejectTooLargeAsync(stream);
                            return (null, counted);
                        }

                        counted += length;
                        var chunk = new byte[Math.Min(length, 64 * 1024)];
                        var remaining = length;
                        while (remaining > 0)
                        {
                            var n = (int) Math.Min(remaining, chunk.Length);
                            await reader.ReadExactAsync(chunk.AsMemory(0, n), Lifetime);
                            body.Write(chunk, 0, n);
                            remaining -= n;
                        }

                        break;
                    }
                    case Http3FrameType.CancelPush or Http3FrameType.Settings or Http3FrameType.PushPromise
                        or Http3FrameType.GoAway or Http3FrameType.MaxPushId or 0x02 or 0x06 or 0x08 or 0x09:
                        throw new Http3ConnectionException(Http3Error.FrameUnexpected, "frame not allowed on a request stream");
                    default:
                        await reader.SkipAsync(length, Lifetime); // unknown frame types are ignored
                        break;
                }
            }

            if (headers == null)
            {
                throw new Http3StreamException(Http3Error.RequestIncomplete, "the stream ended before the request headers");
            }

            if (declaredLength is { } declared && body.Length != declared)
            {
                throw new Http3StreamException(Http3Error.MessageError, "content-length does not match the body");
            }

            return (Http2RequestValidator.Build(headers, body.ToArray()), counted);
        }
        catch
        {
            Interlocked.Add(ref bufferedBodyBytes, -counted);
            throw;
        }
    }

    private async Task RejectTooLargeAsync(QuicStream stream)
    {
        var sink = new Http3StreamSink(stream, WriteTimeout);
        await sink.SendHeadersAsync([(":status", "413"), ("content-length", "0")], endStream: true);
        stream.Abort(QuicAbortDirection.Read, Http3Error.NoError); // ask the client to stop sending the body
    }
}

/// <summary>The response side of one HTTP/3 request stream.</summary>
internal sealed class Http3StreamSink(QuicStream stream, TimeSpan writeTimeout, Func<bool>? requestEnded = null) : IStreamResponseSink
{
    private const int MaxDataFrame = 16 * 1024;

    public bool IsReset { get; private set; }
    public bool ResponseEnded { get; private set; }
    public bool ResponseHeadersSent { get; private set; }

    // unless the route streams its body, the request is read to its end before the handler runs
    public bool RequestEnded => requestEnded?.Invoke() ?? true;

    public Task SendContinueAsync()
    {
        ThrowIfClosed();
        return WriteAsync(Varint.Frame(Http3FrameType.Headers, Qpack.Encode([(":status", "100")])), completeWrites: false);
    }

    public async Task SendHeadersAsync(IReadOnlyList<(string Name, string Value)> headers, bool endStream)
    {
        ThrowIfClosed();
        var frame = Varint.Frame(Http3FrameType.Headers, Qpack.Encode(headers));
        await WriteAsync(frame, endStream);
        ResponseHeadersSent = true;
        ResponseEnded |= endStream;
    }

    public async Task SendDataAsync(ReadOnlyMemory<byte> data, bool endStream)
    {
        ThrowIfClosed();
        if (data.IsEmpty)
        {
            if (endStream)
            {
                await WriteAsync(ReadOnlyMemory<byte>.Empty, completeWrites: true);
                ResponseEnded = true;
            }

            return;
        }

        while (!data.IsEmpty)
        {
            var take = Math.Min(data.Length, MaxDataFrame);
            var last = take == data.Length;
            using var frame = new MemoryStream(take + 16);
            Varint.Write(frame, Http3FrameType.Data);
            Varint.Write(frame, take);
            frame.Write(data.Span[..take]);
            await WriteAsync(frame.ToArray(), last && endStream);
            data = data[take..];
        }

        ResponseEnded |= endStream;
    }

    public Task ResetAsync()
    {
        IsReset = true;
        try
        {
            stream.Abort(QuicAbortDirection.Both, Http3Error.InternalError);
        }
        catch
        {
            // already closed
        }

        return Task.CompletedTask;
    }

    public Task StopRequestAsync()
    {
        try
        {
            stream.Abort(QuicAbortDirection.Read, Http3Error.NoError); // ask the client to stop sending the body
        }
        catch (Exception e) when (e is QuicException or ObjectDisposedException)
        {
            // already closed
        }

        return Task.CompletedTask;
    }

    private void ThrowIfClosed()
    {
        if (IsReset)
        {
            throw new IOException("The HTTP/3 stream was closed");
        }
    }

    private async Task WriteAsync(ReadOnlyMemory<byte> data, bool completeWrites)
    {
        try
        {
            var write = stream.WriteAsync(data, completeWrites);
            if (write.IsCompleted)
            {
                await write;
                return;
            }

            var pending = write.AsTask();
            try
            {
                await pending.WaitAsync(writeTimeout);
            }
            catch (TimeoutException)
            {
                IsReset = true;
                stream.Abort(QuicAbortDirection.Write, Http3Error.RequestCancelled);
                _ = pending.ContinueWith(static t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                throw new IOException($"The client accepted no data for {writeTimeout.TotalSeconds:0} seconds: the stream was reset");
            }
        }
        catch (Exception e) when (e is QuicException or ObjectDisposedException)
        {
            IsReset = true;
            throw new IOException("The HTTP/3 stream was closed by the peer", e);
        }
    }
}
