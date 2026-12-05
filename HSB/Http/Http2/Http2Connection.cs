// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using HSB.Constants;

namespace HSB.Http.Http2;

/// <summary>
/// A request as received on an HTTP/2 or HTTP/3 stream, already validated. The body is either complete in
/// <paramref name="Body"/> or, for routes that stream it, still arriving through <paramref name="LiveBody"/>.
/// </summary>
internal sealed record Http2Request(
    string Method,
    string Scheme,
    string Authority,
    string Path,
    IReadOnlyList<(string Name, string Value)> Headers,
    byte[] Body,
    LiveRequestBody? LiveBody = null);

internal sealed class Http2Stream(int id, long sendWindow, long receiveWindow)
{
    public int Id { get; } = id;

    // guarded by Http2Connection.flowLock
    public long SendWindow = sendWindow;

    public long ReceiveWindow = receiveWindow;

    public List<(string Name, string Value)>? RequestHeaders;
    public MemoryStream Body { get; } = new();

    /// <summary>Set when the route streams its body: the data goes here instead of <see cref="Body"/>.</summary>
    public StreamedBodyPipe? Pipe;

    public long PipeLimit;
    public long ReceivedBytes;
    public long? DeclaredLength;
    public bool EndStreamReceived;
    public bool Dispatched;
    public bool Rejected;
    public bool ResponseHeadersSent;
    public bool ResponseEnded;
    public volatile bool Reset;
    public int Released;
    public CancellationTokenSource Cancellation { get; } = new();
}

/// <summary>
/// One HTTP/2 connection (RFC 9113): frame parsing, the stream state machine, flow control and the protections
/// against the known attacks (Rapid Reset, CONTINUATION flood, SETTINGS/PING/PRIORITY floods). Requests are handed to
/// the supplied handler once complete (at once, for routes that stream their body); responses are written through <see cref="StreamResponseTransport"/>.
/// </summary>
internal sealed class Http2Connection
{
    private const long MaxWindow = int.MaxValue;

    private readonly ITransportConnection transport;
    private readonly Http2Options options;
    private readonly HttpOptions http;
    private readonly Func<Http2Request, StreamResponseTransport, Task> handler;
    private readonly CancellationToken shutdown;
    private readonly bool prefaceConsumed;

    private readonly SemaphoreSlim writeLock = new(1, 1);
    private readonly object flowLock = new();
    private readonly Dictionary<int, Http2Stream> streams = new();
    private readonly HpackDecoder decoder;
    private readonly HpackEncoder encoder = new();

    private CancellationTokenSource lifetime = new();
    private CancellationTokenSource? currentRead;
    private TaskCompletionSource windowSignal = NewSignal();

    private long connectionSendWindow = 65535;
    private long connectionReceiveWindow; // guarded by flowLock, like the two stream windows
    private long heldBodyBytes;           // streamed bytes received and not yet read by a handler; guarded by flowLock
    private readonly Func<string, string, long?>? streamedBodyLimit;
    private int peerMaxFrameSize = 16384;
    private int peerInitialWindow = 65535;
    private int lastClientStream;
    private int inFlight;
    private long bufferedBodyBytes;
    private bool peerGoAway;
    private bool goAwaySent;

    private long windowStart = Environment.TickCount64;
    private int controlFrames;
    private int resets;

    // header block being assembled (HEADERS followed by CONTINUATION frames)
    private int pendingStream;
    private MemoryStream? pendingBlock;
    private bool pendingEndStream;
    private bool pendingRefused;
    private bool pendingDiscard;

    // streams we reset while the client could still be sending on them; guarded by streams
    private readonly HashSet<int> resetByUs = [];
    private readonly Queue<int> resetOrder = new();

    public Http2Connection(ITransportConnection transport, HttpOptions http, Func<Http2Request, StreamResponseTransport, Task> handler,
        CancellationToken shutdown, bool prefaceConsumed = false, Func<string, string, long?>? streamedBodyLimit = null)
    {
        this.streamedBodyLimit = streamedBodyLimit;
        this.transport = transport;
        this.http = http;
        options = http.Http2;
        this.handler = handler;
        this.shutdown = shutdown;
        this.prefaceConsumed = prefaceConsumed;
        decoder = new HpackDecoder(4096, http.MaxHeaderSizeBytes, http.MaxHeaderSizeBytes);
        connectionReceiveWindow = Math.Max(options.ConnectionWindowSizeBytes, 65535);
    }

    private CancellationToken Lifetime => lifetime.Token;

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task RunAsync()
    {
        lifetime = CancellationTokenSource.CreateLinkedTokenSource(shutdown);
        try
        {
            if (!prefaceConsumed)
            {
                await ReadPrefaceAsync();
            }

            await SendInitialSettingsAsync();
            await ReadLoopAsync();
        }
        catch (Http2ConnectionException e)
        {
            await TrySendGoAwayAsync(e.Error, e.Message);
            await LingerAsync();
        }
        catch (HpackException e)
        {
            await TrySendGoAwayAsync(Http2Error.CompressionError, e.Message);
            await LingerAsync();
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or SocketException or ObjectDisposedException
                                      or EndOfStreamException)
        {
            if (shutdown.IsCancellationRequested)
            {
                await TrySendGoAwayAsync(Http2Error.NoError, "server shutting down");
            }
        }
        finally
        {
            lifetime.Cancel();
            List<Http2Stream> remaining;
            lock (streams)
            {
                remaining = streams.Values.ToList();
                streams.Clear();
            }

            foreach (var stream in remaining)
            {
                stream.Reset = true;
                DropBody(stream, "the connection was closed");
                try { stream.Cancellation.Cancel(); } catch (ObjectDisposedException) { }
            }

            SignalWindow();
        }
    }

    private async Task ReadPrefaceAsync()
    {
        var preface = new byte[Http2FrameIO.ClientPreface.Length];
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Lifetime);
        timeout.CancelAfter(TimeSpan.FromSeconds(http.HeaderReadTimeoutSeconds));
        if (!await Http2FrameIO.ReadExactAsync(transport, preface, timeout.Token) ||
            !preface.AsSpan().SequenceEqual(Http2FrameIO.ClientPreface))
        {
            throw new Http2ConnectionException(Http2Error.ProtocolError, "invalid connection preface");
        }
    }

    private async Task SendInitialSettingsAsync()
    {
        var settings = new List<(ushort, uint)>
        {
            (Http2Setting.MaxConcurrentStreams, (uint) options.MaxConcurrentStreams),
            (Http2Setting.InitialWindowSize, (uint) options.InitialStreamWindowSizeBytes),
            (Http2Setting.MaxFrameSize, (uint) options.MaxFrameSizeBytes),
            (Http2Setting.MaxHeaderListSize, (uint) http.MaxHeaderSizeBytes),
            (Http2Setting.EnablePush, 0)
        };
        var payload = new byte[settings.Count * 6];
        for (var i = 0; i < settings.Count; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(payload.AsSpan(i * 6), settings[i].Item1);
            BinaryPrimitives.WriteUInt32BigEndian(payload.AsSpan(i * 6 + 2), settings[i].Item2);
        }

        await WriteFrameAsync(Http2FrameType.Settings, 0, 0, payload);
        if (connectionReceiveWindow > 65535)
        {
            await SendWindowUpdateAsync(0, (int) (connectionReceiveWindow - 65535));
        }
    }

    private async Task ReadLoopAsync()
    {
        var first = true;
        while (!Lifetime.IsCancellationRequested)
        {
            int count;
            bool pending;
            lock (streams)
            {
                count = streams.Count;
                pending = streams.Values.Any(s => !s.Dispatched);
            }

            using var read = CancellationTokenSource.CreateLinkedTokenSource(Lifetime);
            currentRead = read;
            if (first)
            {
                read.CancelAfter(TimeSpan.FromSeconds(http.HeaderReadTimeoutSeconds));
            }
            else if (count == 0)
            {
                read.CancelAfter(TimeSpan.FromSeconds(http.KeepAliveTimeoutSeconds));
            }
            else if (pending)
            {
                read.CancelAfter(TimeSpan.FromSeconds(http.BodyReadTimeoutSeconds));
            }

            Http2Frame? frame;
            try
            {
                frame = await Http2FrameIO.ReadFrameAsync(transport, options.MaxFrameSizeBytes, read.Token);
            }
            catch (OperationCanceledException) when (!Lifetime.IsCancellationRequested)
            {
                if (count == 0 || first)
                {
                    await TrySendGoAwayAsync(Http2Error.NoError, "idle");
                    return;
                }

                await ResetUndispatchedStreamsAsync();
                continue;
            }
            finally
            {
                currentRead = null;
            }

            if (frame == null)
            {
                return;
            }

            if (first && frame.Value.Type != Http2FrameType.Settings)
            {
                throw new Http2ConnectionException(Http2Error.ProtocolError, "the first frame must be SETTINGS");
            }

            first = false;
            await HandleFrameAsync(frame.Value);

            if (peerGoAway)
            {
                lock (streams)
                {
                    if (streams.Count == 0)
                    {
                        return;
                    }
                }
            }
        }
    }

    /// <summary>
    /// After a GOAWAY caused by an error: stop sending and discard what the peer is still sending for a moment. Closing
    /// with unread data makes TCP answer with a reset, and the peer could lose the GOAWAY that explains the closure.
    /// </summary>
    private async Task LingerAsync()
    {
        try
        {
            transport.Socket?.Shutdown(SocketShutdown.Send);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            var buffer = new byte[16 * 1024];
            long total = 0;
            while (total < 1024 * 1024)
            {
                var n = await transport.ReadAsync(buffer, timeout.Token);
                if (n <= 0)
                {
                    break;
                }

                total += n;
            }
        }
        catch
        {
            // the peer is gone or too slow: close anyway
        }
    }

    private async Task ResetUndispatchedStreamsAsync()
    {
        List<Http2Stream> stale;
        lock (streams)
        {
            stale = streams.Values.Where(s => !s.Dispatched).ToList();
        }

        foreach (var stream in stale)
        {
            await AbortStreamAsync(stream, Http2Error.Cancel);
        }
    }

    // ---------------------------------------------------------------- frame handling

    private void CountControlFrame()
    {
        Roll();
        if (++controlFrames > options.MaxControlFramesPer10Seconds)
        {
            throw new Http2ConnectionException(Http2Error.EnhanceYourCalm, "too many control frames");
        }
    }

    private void Roll()
    {
        var now = Environment.TickCount64;
        if (now - windowStart > 10_000)
        {
            windowStart = now;
            controlFrames = 0;
            resets = 0;
        }
    }

    private async Task HandleFrameAsync(Http2Frame frame)
    {
        if (pendingBlock != null && (frame.Type != Http2FrameType.Continuation || frame.StreamId != pendingStream))
        {
            throw new Http2ConnectionException(Http2Error.ProtocolError, "a header block must be followed by CONTINUATION frames");
        }

        switch (frame.Type)
        {
            case Http2FrameType.Data: await HandleDataAsync(frame); break;
            case Http2FrameType.Headers: await HandleHeadersAsync(frame); break;
            case Http2FrameType.Priority:
                if (frame.StreamId == 0) throw new Http2ConnectionException(Http2Error.ProtocolError, "PRIORITY on stream 0");
                if (frame.Payload.Length != 5) throw new Http2ConnectionException(Http2Error.FrameSizeError, "PRIORITY must be 5 bytes");
                CountControlFrame();
                break;
            case Http2FrameType.RstStream: await HandleRstStreamAsync(frame); break;
            case Http2FrameType.Settings: await HandleSettingsAsync(frame); break;
            case Http2FrameType.PushPromise: throw new Http2ConnectionException(Http2Error.ProtocolError, "clients cannot push");
            case Http2FrameType.Ping: await HandlePingAsync(frame); break;
            case Http2FrameType.GoAway:
                if (frame.StreamId != 0) throw new Http2ConnectionException(Http2Error.ProtocolError, "GOAWAY on a stream");
                if (frame.Payload.Length < 8) throw new Http2ConnectionException(Http2Error.FrameSizeError, "GOAWAY too short");
                peerGoAway = true;
                break;
            case Http2FrameType.WindowUpdate: await HandleWindowUpdateAsync(frame); break;
            case Http2FrameType.Continuation: await HandleContinuationAsync(frame); break;
            // unknown frame types are ignored (RFC 9113 section 4.1)
        }
    }

    private async Task HandleSettingsAsync(Http2Frame frame)
    {
        if (frame.StreamId != 0)
        {
            throw new Http2ConnectionException(Http2Error.ProtocolError, "SETTINGS on a stream");
        }

        CountControlFrame();
        if ((frame.Flags & Http2Flags.Ack) != 0)
        {
            if (frame.Payload.Length != 0)
            {
                throw new Http2ConnectionException(Http2Error.FrameSizeError, "SETTINGS ack with a payload");
            }

            return;
        }

        if (frame.Payload.Length % 6 != 0)
        {
            throw new Http2ConnectionException(Http2Error.FrameSizeError, "SETTINGS length is not a multiple of 6");
        }

        for (var i = 0; i < frame.Payload.Length; i += 6)
        {
            var id = BinaryPrimitives.ReadUInt16BigEndian(frame.Payload.AsSpan(i));
            var value = BinaryPrimitives.ReadUInt32BigEndian(frame.Payload.AsSpan(i + 2));
            switch (id)
            {
                case Http2Setting.EnablePush when value > 1:
                    throw new Http2ConnectionException(Http2Error.ProtocolError, "invalid ENABLE_PUSH");
                case Http2Setting.InitialWindowSize:
                    if (value > MaxWindow)
                    {
                        throw new Http2ConnectionException(Http2Error.FlowControlError, "INITIAL_WINDOW_SIZE too large");
                    }

                    lock (flowLock)
                    {
                        var delta = (long) value - peerInitialWindow;
                        peerInitialWindow = (int) value;
                        List<Http2Stream> open;
                        lock (streams)
                        {
                            open = streams.Values.ToList();
                        }

                        foreach (var stream in open)
                        {
                            stream.SendWindow += delta;
                            if (stream.SendWindow > MaxWindow)
                            {
                                throw new Http2ConnectionException(Http2Error.FlowControlError, "stream window overflow");
                            }
                        }
                    }

                    SignalWindow();
                    break;
                case Http2Setting.MaxFrameSize:
                    if (value is < 16384 or > 16777215)
                    {
                        throw new Http2ConnectionException(Http2Error.ProtocolError, "invalid MAX_FRAME_SIZE");
                    }

                    peerMaxFrameSize = (int) value;
                    break;
            }
        }

        await WriteFrameAsync(Http2FrameType.Settings, Http2Flags.Ack, 0, []);
    }

    private async Task HandlePingAsync(Http2Frame frame)
    {
        if (frame.StreamId != 0)
        {
            throw new Http2ConnectionException(Http2Error.ProtocolError, "PING on a stream");
        }

        if (frame.Payload.Length != 8)
        {
            throw new Http2ConnectionException(Http2Error.FrameSizeError, "PING must be 8 bytes");
        }

        CountControlFrame();
        if ((frame.Flags & Http2Flags.Ack) == 0)
        {
            await WriteFrameAsync(Http2FrameType.Ping, Http2Flags.Ack, 0, frame.Payload);
        }
    }

    private async Task HandleWindowUpdateAsync(Http2Frame frame)
    {
        if (frame.Payload.Length != 4)
        {
            throw new Http2ConnectionException(Http2Error.FrameSizeError, "WINDOW_UPDATE must be 4 bytes");
        }

        // Not counted as a control frame: a fast transfer legitimately produces one per few DATA frames. The abuse this
        // frame enables (tiny windows to force tiny DATA frames) is handled when sending, see SendDataAsync.
        var increment = BinaryPrimitives.ReadUInt32BigEndian(frame.Payload) & 0x7FFFFFFF;
        if (frame.StreamId == 0)
        {
            if (increment == 0)
            {
                throw new Http2ConnectionException(Http2Error.ProtocolError, "zero WINDOW_UPDATE");
            }

            lock (flowLock)
            {
                connectionSendWindow += increment;
                if (connectionSendWindow > MaxWindow)
                {
                    throw new Http2ConnectionException(Http2Error.FlowControlError, "connection window overflow");
                }
            }

            SignalWindow();
            return;
        }

        Http2Stream? stream;
        lock (streams)
        {
            streams.TryGetValue(frame.StreamId, out stream);
        }

        if (stream == null)
        {
            if (IsIdle(frame.StreamId))
            {
                throw new Http2ConnectionException(Http2Error.ProtocolError, "WINDOW_UPDATE on an idle stream");
            }

            return; // closed stream
        }

        if (increment == 0)
        {
            await AbortStreamAsync(stream, Http2Error.ProtocolError);
            return;
        }

        var overflow = false;
        lock (flowLock)
        {
            stream.SendWindow += increment;
            overflow = stream.SendWindow > MaxWindow;
        }

        if (overflow)
        {
            await AbortStreamAsync(stream, Http2Error.FlowControlError);
            return;
        }

        SignalWindow();
    }

    private void RememberReset(int streamId)
    {
        lock (streams)
        {
            if (!resetByUs.Add(streamId))
            {
                return;
            }

            resetOrder.Enqueue(streamId);
            if (resetOrder.Count > Math.Max(100, options.MaxConcurrentStreams * 2))
            {
                resetByUs.Remove(resetOrder.Dequeue());
            }
        }
    }

    private bool WasResetByUs(int streamId)
    {
        lock (streams)
        {
            return resetByUs.Contains(streamId);
        }
    }

    private bool IsIdle(int streamId) => streamId > lastClientStream;

    private async Task HandleRstStreamAsync(Http2Frame frame)
    {
        if (frame.StreamId == 0)
        {
            throw new Http2ConnectionException(Http2Error.ProtocolError, "RST_STREAM on stream 0");
        }

        if (frame.Payload.Length != 4)
        {
            throw new Http2ConnectionException(Http2Error.FrameSizeError, "RST_STREAM must be 4 bytes");
        }

        if (IsIdle(frame.StreamId))
        {
            throw new Http2ConnectionException(Http2Error.ProtocolError, "RST_STREAM on an idle stream");
        }

        Roll();
        if (++resets > options.MaxStreamResetsPer10Seconds)
        {
            throw new Http2ConnectionException(Http2Error.EnhanceYourCalm, "too many stream resets");
        }

        Http2Stream? stream;
        lock (streams)
        {
            streams.Remove(frame.StreamId, out stream);
        }

        if (stream != null)
        {
            stream.Reset = true;
            DropBody(stream, "the client reset the stream");
            try { stream.Cancellation.Cancel(); } catch (ObjectDisposedException) { }
            await ReplenishConnectionAsync();
            if (!stream.Dispatched)
            {
                ReleaseStream(stream);
            }

            SignalWindow();
            OnStreamRemoved();
        }
    }

    private async Task HandleHeadersAsync(Http2Frame frame)
    {
        if (frame.StreamId == 0)
        {
            throw new Http2ConnectionException(Http2Error.ProtocolError, "HEADERS on stream 0");
        }

        var payload = frame.Payload.AsSpan();
        var padding = 0;
        if ((frame.Flags & Http2Flags.Padded) != 0)
        {
            if (payload.Length < 1)
            {
                throw new Http2ConnectionException(Http2Error.FrameSizeError, "HEADERS padding");
            }

            padding = payload[0];
            payload = payload[1..];
        }

        if ((frame.Flags & Http2Flags.Priority) != 0)
        {
            if (payload.Length < 5)
            {
                throw new Http2ConnectionException(Http2Error.FrameSizeError, "HEADERS priority");
            }

            var dependency = (int) (BinaryPrimitives.ReadUInt32BigEndian(payload) & 0x7FFFFFFF);
            if (dependency == frame.StreamId)
            {
                throw new Http2ConnectionException(Http2Error.ProtocolError, "a stream cannot depend on itself");
            }

            payload = payload[5..];
        }

        if (padding > payload.Length)
        {
            throw new Http2ConnectionException(Http2Error.ProtocolError, "padding longer than the frame");
        }

        var fragment = payload[..(payload.Length - padding)];
        var endStream = (frame.Flags & Http2Flags.EndStream) != 0;

        Http2Stream? existing;
        lock (streams)
        {
            streams.TryGetValue(frame.StreamId, out existing);
        }

        var refused = false;
        var discard = existing?.Reset ?? WasResetByUs(frame.StreamId);
        if (discard)
        {
            // sent before our RST_STREAM arrived (trailers, typically): decoded for the shared HPACK table, then ignored
        }
        else if (existing == null)
        {
            if (frame.StreamId % 2 == 0 || frame.StreamId <= lastClientStream)
            {
                throw new Http2ConnectionException(Http2Error.ProtocolError,
                    frame.StreamId <= lastClientStream ? "HEADERS on a closed stream" : "client streams use odd ids");
            }

            lastClientStream = frame.StreamId;
            lock (streams)
            {
                refused = inFlight >= options.MaxConcurrentStreams || peerGoAway || goAwaySent;
            }
        }
        else if (!existing.EndStreamReceived && existing.RequestHeaders != null)
        {
            // trailers: they must end the stream
            if (!endStream)
            {
                throw new Http2ConnectionException(Http2Error.ProtocolError, "trailers must end the stream");
            }
        }
        else
        {
            await AbortStreamAsync(existing, Http2Error.StreamClosed);
            return;
        }

        pendingStream = frame.StreamId;
        pendingEndStream = endStream;
        pendingRefused = refused;
        pendingDiscard = discard;
        pendingBlock = new MemoryStream();
        AppendBlock(fragment);
        if ((frame.Flags & Http2Flags.EndHeaders) != 0)
        {
            await CompleteHeaderBlockAsync();
        }
    }

    private async Task HandleContinuationAsync(Http2Frame frame)
    {
        if (pendingBlock == null)
        {
            throw new Http2ConnectionException(Http2Error.ProtocolError, "unexpected CONTINUATION");
        }

        AppendBlock(frame.Payload);
        if ((frame.Flags & Http2Flags.EndHeaders) != 0)
        {
            await CompleteHeaderBlockAsync();
        }
    }

    private void AppendBlock(ReadOnlySpan<byte> fragment)
    {
        if (pendingBlock!.Length + fragment.Length > options.MaxHeaderBlockBytes)
        {
            throw new Http2ConnectionException(Http2Error.EnhanceYourCalm, "header block too large");
        }

        pendingBlock.Write(fragment);
    }

    private async Task CompleteHeaderBlockAsync()
    {
        var streamId = pendingStream;
        var block = pendingBlock!.ToArray();
        var endStream = pendingEndStream;
        var refused = pendingRefused;
        var discard = pendingDiscard;
        pendingBlock = null;

        // always decode: the HPACK table is shared by every stream of the connection
        var headers = decoder.Decode(block);
        if (discard)
        {
            return;
        }

        Http2Stream? existing;
        lock (streams)
        {
            streams.TryGetValue(streamId, out existing);
        }

        if (existing != null)
        {
            // trailers: validated and dropped
            if (headers.Any(h => h.Name.StartsWith(':')))
            {
                await AbortStreamAsync(existing, Http2Error.ProtocolError);
                return;
            }

            await EndRequestAsync(existing);
            return;
        }

        if (refused)
        {
            await WriteFrameAsync(Http2FrameType.RstStream, 0, streamId, RstPayload(Http2Error.RefusedStream));
            return;
        }

        var stream = new Http2Stream(streamId, peerInitialWindow, options.InitialStreamWindowSizeBytes);
        Interlocked.Increment(ref inFlight);
        lock (streams)
        {
            streams[streamId] = stream;
        }

        try
        {
            stream.RequestHeaders = headers;
            stream.DeclaredLength = Http2RequestValidator.Validate(headers, streamId, out _);
        }
        catch (Http2StreamException e)
        {
            await AbortStreamAsync(stream, e.Error);
            return;
        }

        if (endStream)
        {
            await EndRequestAsync(stream);
        }
        else
        {
            await TryStartStreamedRequestAsync(stream);
        }
    }

    /// <summary>A route that streams its body starts as soon as the headers are in.</summary>
    private async Task TryStartStreamedRequestAsync(Http2Stream stream)
    {
        var head = Http2RequestValidator.Build(stream.RequestHeaders!, []);
        if (streamedBodyLimit?.Invoke(head.Method, head.Path) is not { } limit)
        {
            return;
        }

        if (stream.DeclaredLength > limit)
        {
            stream.Rejected = true;
            await RejectTooLargeAsync(stream);
            return;
        }

        stream.PipeLimit = limit;
        stream.Pipe = new StreamedBodyPipe(stream.DeclaredLength, TimeSpan.FromSeconds(http.BodyReadTimeoutSeconds),
            count => BodyConsumedAsync(stream, count));
        stream.Dispatched = true;
        var request = head with {LiveBody = stream.Pipe};
        _ = Task.Run(() => RunHandlerAsync(stream, request));
    }

    /// <summary>A handler took bytes of a streamed body: the peer may now send as many again.</summary>
    private async ValueTask BodyConsumedAsync(Http2Stream stream, int count)
    {
        lock (flowLock)
        {
            heldBodyBytes -= count;
        }

        try
        {
            await ReplenishConnectionAsync();
            await ReplenishStreamAsync(stream);
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException or SocketException)
        {
            // the connection is going away: the next read reports it
        }
    }

    /// <summary>Makes pending and future reads of a streamed body fail, and forgets what was buffered.</summary>
    private void DropBody(Http2Stream stream, string reason, HttpRequestRejectedException? failure = null)
    {
        if (stream.Pipe == null)
        {
            return;
        }

        var dropped = stream.Pipe.Fail(failure ?? HttpRequestRejectedException.BadRequest($"The request body was cut short: {reason}"));
        lock (flowLock)
        {
            heldBodyBytes -= dropped;
        }
    }

    private async Task HandleDataAsync(Http2Frame frame)
    {
        if (frame.StreamId == 0)
        {
            throw new Http2ConnectionException(Http2Error.ProtocolError, "DATA on stream 0");
        }

        if (IsIdle(frame.StreamId))
        {
            throw new Http2ConnectionException(Http2Error.ProtocolError, "DATA on an idle stream");
        }

        var payload = frame.Payload.AsSpan();
        var padding = 0;
        if ((frame.Flags & Http2Flags.Padded) != 0)
        {
            if (payload.Length < 1)
            {
                throw new Http2ConnectionException(Http2Error.FrameSizeError, "DATA padding");
            }

            padding = payload[0];
            payload = payload[1..];
        }

        if (padding > payload.Length)
        {
            throw new Http2ConnectionException(Http2Error.ProtocolError, "padding longer than the frame");
        }

        var data = payload[..(payload.Length - padding)];
        var flowLength = frame.Payload.Length;

        if (flowLength == 0 && (frame.Flags & Http2Flags.EndStream) == 0)
        {
            CountControlFrame(); // empty DATA frames are a flood vector
        }

        lock (flowLock)
        {
            connectionReceiveWindow -= flowLength;
            if (connectionReceiveWindow < 0)
            {
                throw new Http2ConnectionException(Http2Error.FlowControlError, "connection receive window exceeded");
            }
        }

        Http2Stream? stream;
        lock (streams)
        {
            streams.TryGetValue(frame.StreamId, out stream);
        }

        // data for a closed stream is dropped, but still counts against the connection window
        if (stream == null)
        {
            await ReplenishConnectionAsync();
            return;
        }

        if (stream.EndStreamReceived || stream.RequestHeaders == null)
        {
            await ReplenishConnectionAsync();
            await AbortStreamAsync(stream, Http2Error.StreamClosed);
            return;
        }

        bool streamOverrun;
        lock (flowLock)
        {
            stream.ReceiveWindow -= flowLength;
            streamOverrun = stream.ReceiveWindow < 0;
        }

        if (streamOverrun)
        {
            await ReplenishConnectionAsync();
            await AbortStreamAsync(stream, Http2Error.FlowControlError);
            return;
        }

        if (stream.Pipe != null)
        {
            await HandleStreamedDataAsync(stream, frame, data.ToArray());
            return;
        }

        if (!stream.Rejected)
        {
            if (stream.Body.Length + data.Length > http.MaxBodySizeBytes ||
                Interlocked.Add(ref bufferedBodyBytes, data.Length) > http.MaxBodySizeBytes)
            {
                if (stream.Body.Length + data.Length <= http.MaxBodySizeBytes)
                {
                    Interlocked.Add(ref bufferedBodyBytes, -data.Length);
                }

                stream.Rejected = true;
                await RejectTooLargeAsync(stream);
            }
            else
            {
                stream.Body.Write(data);
                if (stream.DeclaredLength is { } declared && stream.Body.Length > declared)
                {
                    await ReplenishConnectionAsync();
                    await AbortStreamAsync(stream, Http2Error.ProtocolError);
                    return;
                }
            }
        }

        await ReplenishConnectionAsync();
        if ((frame.Flags & Http2Flags.EndStream) == 0)
        {
            await ReplenishStreamAsync(stream);
        }

        if ((frame.Flags & Http2Flags.EndStream) != 0 && !stream.Rejected)
        {
            await EndRequestAsync(stream);
        }
    }

    private async Task HandleStreamedDataAsync(Http2Stream stream, Http2Frame frame, byte[] data)
    {
        stream.ReceivedBytes += data.Length;
        if (stream.DeclaredLength is { } declared && stream.ReceivedBytes > declared)
        {
            await AbortStreamAsync(stream, Http2Error.ProtocolError);
            await ReplenishConnectionAsync();
            return;
        }

        if (stream.ReceivedBytes > stream.PipeLimit)
        {
            // the handler's next read fails with 413; what keeps arriving is discarded until it has answered
            DropBody(stream, "too large", HttpRequestRejectedException.FromStatus(HttpCodes.PAYLOAD_TOO_LARGE, "Request body too large"));
        }
        else
        {
            lock (flowLock)
            {
                if (stream.Pipe!.Push(data))
                {
                    heldBodyBytes += data.Length;
                }
            }
        }

        // padding and discarded bytes are free again at once; held ones only when the handler reads them
        await ReplenishConnectionAsync();
        if ((frame.Flags & Http2Flags.EndStream) != 0)
        {
            await EndRequestAsync(stream);
        }
        else
        {
            await ReplenishStreamAsync(stream);
        }
    }

    /// <summary>Tops up the connection window, leaving out the bytes that handlers have not read yet.</summary>
    private async Task ReplenishConnectionAsync()
    {
        var target = Math.Max(options.ConnectionWindowSizeBytes, 65535);
        long increment;
        lock (flowLock)
        {
            increment = target - connectionReceiveWindow - heldBodyBytes;
            if (increment < target / 2)
            {
                return;
            }

            connectionReceiveWindow += increment;
        }

        await SendWindowUpdateAsync(0, (int) increment);
    }

    private async Task ReplenishStreamAsync(Http2Stream stream)
    {
        if (stream.Reset || stream.EndStreamReceived)
        {
            return;
        }

        var target = options.InitialStreamWindowSizeBytes;
        long increment;
        lock (flowLock)
        {
            increment = target - stream.ReceiveWindow - (stream.Pipe?.Buffered ?? 0);
            if (increment < target / 2)
            {
                return;
            }

            stream.ReceiveWindow += increment;
        }

        await SendWindowUpdateAsync(stream.Id, (int) increment);
    }

    private async Task RejectTooLargeAsync(Http2Stream stream)
    {
        // a complete response may precede the end of the request (RFC 9113 section 8.1): answer 413, then stop the upload
        stream.Dispatched = true;
        try
        {
            await SendHeadersAsync(stream, [(":status", "413"), ("content-length", "0")], endStream: true);
            RememberReset(stream.Id);
            await WriteFrameAsync(Http2FrameType.RstStream, 0, stream.Id, RstPayload(Http2Error.NoError));
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException or SocketException)
        {
            // the connection is going away anyway
        }

        lock (streams)
        {
            streams.Remove(stream.Id);
        }

        stream.Reset = true;
        ReleaseStream(stream);
        OnStreamRemoved();
    }

    private async Task EndRequestAsync(Http2Stream stream)
    {
        stream.EndStreamReceived = true;
        var received = stream.Pipe != null ? stream.ReceivedBytes : stream.Body.Length;
        if (stream.DeclaredLength is { } declared && received != declared)
        {
            await AbortStreamAsync(stream, Http2Error.ProtocolError);
            return;
        }

        stream.Pipe?.Complete();
        if (stream.Dispatched)
        {
            return;
        }

        stream.Dispatched = true;
        var request = Http2RequestValidator.Build(stream.RequestHeaders!, stream.Body.ToArray());
        _ = Task.Run(() => RunHandlerAsync(stream, request));
        await Task.CompletedTask;
    }

    private async Task RunHandlerAsync(Http2Stream stream, Http2Request request)
    {
        var responseTransport = new StreamResponseTransport(new Http2StreamSink(this, stream), string.Equals(request.Method, "HEAD", StringComparison.Ordinal));
        try
        {
            await handler(request, responseTransport);
            await responseTransport.CompleteAsync();
        }
        catch (Exception)
        {
            // the handler (or the stream) failed: whatever was not sent is answered with an error below
            try { await responseTransport.AbortAsync(); } catch { /* connection gone */ }
        }
        finally
        {
            lock (streams)
            {
                streams.Remove(stream.Id);
            }

            // whatever the handler left unread gives its share of the connection window back
            DropBody(stream, "the request is over");
            ReleaseStream(stream);
            OnStreamRemoved();
            try { await ReplenishConnectionAsync(); } catch { /* connection gone */ }
        }
    }

    /// <summary>Frees what a stream holds (buffered body, in-flight slot) exactly once.</summary>
    private void ReleaseStream(Http2Stream stream)
    {
        if (Interlocked.Exchange(ref stream.Released, 1) == 1)
        {
            return;
        }

        Interlocked.Add(ref bufferedBodyBytes, -stream.Body.Length);
        Interlocked.Decrement(ref inFlight);
        stream.Cancellation.Dispose();
    }

    private void OnStreamRemoved()
    {
        bool idle;
        lock (streams)
        {
            idle = streams.Count == 0;
        }

        if (idle)
        {
            try
            {
                currentRead?.CancelAfter(TimeSpan.FromSeconds(http.KeepAliveTimeoutSeconds));
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    // ---------------------------------------------------------------- sending

    private static byte[] RstPayload(Http2Error error)
    {
        var payload = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(payload, (uint) error);
        return payload;
    }

    private async Task AbortStreamAsync(Http2Stream stream, Http2Error error)
    {
        stream.Reset = true;
        RememberReset(stream.Id);
        lock (streams)
        {
            streams.Remove(stream.Id);
        }

        DropBody(stream, "the stream was aborted");
        try { stream.Cancellation.Cancel(); } catch (ObjectDisposedException) { }
        if (!stream.Dispatched)
        {
            ReleaseStream(stream);
        }

        SignalWindow();
        OnStreamRemoved();
        await WriteFrameAsync(Http2FrameType.RstStream, 0, stream.Id, RstPayload(error));
    }

    private async Task SendWindowUpdateAsync(int streamId, int increment)
    {
        var payload = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(payload, (uint) increment);
        await WriteFrameAsync(Http2FrameType.WindowUpdate, 0, streamId, payload);
    }

    private async Task TrySendGoAwayAsync(Http2Error error, string reason)
    {
        if (goAwaySent)
        {
            return;
        }

        goAwaySent = true;
        try
        {
            var debug = Encoding.ASCII.GetBytes(reason.Length > 200 ? reason[..200] : reason);
            var payload = new byte[8 + debug.Length];
            BinaryPrimitives.WriteUInt32BigEndian(payload, (uint) lastClientStream);
            BinaryPrimitives.WriteUInt32BigEndian(payload.AsSpan(4), (uint) error);
            debug.CopyTo(payload, 8);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await WriteFrameCoreAsync(Http2FrameType.GoAway, 0, 0, payload, timeout.Token);
        }
        catch
        {
            // the peer is gone
        }
    }

    private Task WriteFrameAsync(byte type, byte flags, int streamId, byte[] payload) =>
        WriteFrameCoreAsync(type, flags, streamId, payload, Lifetime);

    private async Task WriteFrameCoreAsync(byte type, byte flags, int streamId, byte[] payload, CancellationToken cancellationToken)
    {
        await writeLock.WaitAsync(cancellationToken);
        try
        {
            await transport.WriteAsync(Http2FrameIO.Build(type, flags, streamId, payload), cancellationToken);
        }
        finally
        {
            writeLock.Release();
        }
    }

    private void SignalWindow()
    {
        TaskCompletionSource previous;
        lock (flowLock)
        {
            previous = windowSignal;
            windowSignal = NewSignal();
        }

        previous.TrySetResult();
    }

    internal void ThrowIfStreamClosed(Http2Stream stream)
    {
        if (stream.Reset || Lifetime.IsCancellationRequested)
        {
            throw new IOException("The HTTP/2 stream or connection was closed");
        }
    }

    /// <summary>Sends a header block (HEADERS plus CONTINUATION frames, contiguous on the wire).</summary>
    internal async Task SendHeadersAsync(Http2Stream stream, IReadOnlyList<(string Name, string Value)> headers, bool endStream)
    {
        ThrowIfStreamClosed(stream);
        var block = encoder.Encode(headers);
        await writeLock.WaitAsync(Lifetime);
        try
        {
            ThrowIfStreamClosed(stream);
            var offset = 0;
            var firstFrame = true;
            do
            {
                var size = Math.Min(peerMaxFrameSize, block.Length - offset);
                var last = offset + size >= block.Length;
                byte flags = 0;
                if (last) flags |= Http2Flags.EndHeaders;
                if (firstFrame && endStream) flags |= Http2Flags.EndStream;
                var frame = Http2FrameIO.Build(firstFrame ? Http2FrameType.Headers : Http2FrameType.Continuation, flags,
                    stream.Id, block.AsSpan(offset, size));
                await transport.WriteAsync(frame, Lifetime);
                offset += size;
                firstFrame = false;
            } while (offset < block.Length);
        }
        finally
        {
            writeLock.Release();
        }

        stream.ResponseHeadersSent = true;
        if (endStream)
        {
            stream.ResponseEnded = true;
        }
    }

    /// <summary>Sends "100 Continue": an interim header block, which does not start the response.</summary>
    internal async Task SendContinueAsync(Http2Stream stream)
    {
        var block = encoder.Encode([(":status", "100")]);
        await writeLock.WaitAsync(Lifetime);
        try
        {
            ThrowIfStreamClosed(stream);
            await transport.WriteAsync(Http2FrameIO.Build(Http2FrameType.Headers, Http2Flags.EndHeaders, stream.Id, block), Lifetime);
        }
        finally
        {
            writeLock.Release();
        }
    }

    /// <summary>Sends body bytes, waiting for the peer's flow-control windows; optionally ends the stream.</summary>
    internal async Task SendDataAsync(Http2Stream stream, ReadOnlyMemory<byte> data, bool endStream)
    {
        long? blockedSince = null;
        while (true)
        {
            ThrowIfStreamClosed(stream);
            int chunk;
            Task wait;
            lock (flowLock)
            {
                var allowed = (int) Math.Min(Math.Min(data.Length, peerMaxFrameSize), Math.Min(stream.SendWindow, connectionSendWindow));
                if (allowed < 0)
                {
                    allowed = 0;
                }

                // Do not dribble: a peer that keeps its windows tiny would otherwise make us emit a frame per few bytes
                // (the "data dribble" attack). Wait until a reasonable piece fits, unless that is all that is left.
                var smallest = (int) Math.Min(Math.Min(data.Length, 1024), peerInitialWindow);
                if (allowed < smallest)
                {
                    allowed = 0;
                }

                if (allowed > 0 || data.Length == 0)
                {
                    stream.SendWindow -= allowed;
                    connectionSendWindow -= allowed;
                    chunk = allowed;
                    wait = Task.CompletedTask;
                }
                else
                {
                    chunk = -1;
                    wait = windowSignal.Task;
                }
            }

            if (chunk < 0)
            {
                // The deadline runs from the first refusal: window updates for other streams do not extend it.
                blockedSince ??= Environment.TickCount64;
                var left = http.WriteTimeoutSeconds * 1000L - (Environment.TickCount64 - blockedSince.Value);
                try
                {
                    await wait.WaitAsync(TimeSpan.FromMilliseconds(Math.Max(0, left)), Lifetime);
                }
                catch (TimeoutException)
                {
                    await AbortStreamAsync(stream, Http2Error.Cancel);
                    throw new IOException($"The client granted no flow-control window for {http.WriteTimeoutSeconds} seconds: the stream was reset");
                }

                continue;
            }

            blockedSince = null;

            var last = chunk == data.Length;
            await writeLock.WaitAsync(Lifetime);
            try
            {
                ThrowIfStreamClosed(stream);
                var flags = last && endStream ? Http2Flags.EndStream : (byte) 0;
                await transport.WriteAsync(Http2FrameIO.Build(Http2FrameType.Data, flags, stream.Id, data.Span[..chunk]), Lifetime);
            }
            finally
            {
                writeLock.Release();
            }

            data = data[chunk..];
            if (last)
            {
                if (endStream)
                {
                    stream.ResponseEnded = true;
                }

                return;
            }
        }
    }

    internal Task ResetStreamAsync(Http2Stream stream, Http2Error error)
    {
        stream.Reset = true;
        RememberReset(stream.Id);
        return WriteFrameAsync(Http2FrameType.RstStream, 0, stream.Id, RstPayload(error));
    }
}

/// <summary>The response side of one HTTP/2 stream.</summary>
internal sealed class Http2StreamSink(Http2Connection connection, Http2Stream stream) : IStreamResponseSink
{
    public bool IsReset => stream.Reset;
    public bool ResponseEnded => stream.ResponseEnded;
    public bool ResponseHeadersSent => stream.ResponseHeadersSent;
    public bool RequestEnded => stream.EndStreamReceived;

    public Task SendHeadersAsync(IReadOnlyList<(string Name, string Value)> headers, bool endStream) =>
        connection.SendHeadersAsync(stream, headers, endStream);

    public Task SendDataAsync(ReadOnlyMemory<byte> data, bool endStream) =>
        connection.SendDataAsync(stream, data, endStream);

    public Task SendContinueAsync() => connection.SendContinueAsync(stream);

    public Task ResetAsync() => connection.ResetStreamAsync(stream, Http2Error.InternalError);

    public Task StopRequestAsync() => connection.ResetStreamAsync(stream, Http2Error.NoError);
}
