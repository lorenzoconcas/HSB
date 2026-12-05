// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.IO;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using HSB.Constants;
using HSB.Constants.WebSocket;

namespace HSB.Components.WebSockets;

internal sealed class WebSocket(
    Request req,
    Response res,
    Configuration c,
    WebSocketConnection connection)
{
    private const ushort CloseNormalClosure = 1000;
    private const ushort CloseProtocolError = 1002;
    private const ushort CloseInvalidPayload = 1007;
    private const ushort ClosePolicyViolation = 1008;

    /// <summary>After sending a Close frame the peer gets this long to answer before the TCP connection is dropped.</summary>
    private const int CloseGraceMilliseconds = 1000;
    private const ushort CloseMessageTooBig = 1009;
    private const ushort CloseInternalServerError = 1011;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly Socket socket = req.GetSocket();
    private readonly SemaphoreSlim writeLock = new(1, 1);
    private readonly WebSocketOptions options = c.WebSockets;
    private int state = (int)WebSocketState.CLOSED;
    private int closeDispatched;
    private Task<int>? pendingRead;
    private int errorDispatched;

    private static string DigestKey(string key)
    {
        return Convert.ToBase64String(
            SHA1.HashData(
                Encoding.UTF8.GetBytes(key + WebSocketsContants.WS_GUID)
            ));
    }

    internal async Task ProcessAsync(Func<Task> configureConnectionAsync)
    {
        if (!Accept())
        {
            return;
        }

        try
        {
            await configureConnectionAsync();
            await connection.DispatchOpenAsync();
            await MessageLoopAsync();
        }
        catch (Exception e)
        {
            await HandleFailureAsync(e, CloseInternalServerError);
        }
        finally
        {
            MarkClosed();
            CloseSocket();
            // The abandoned read fails once the socket is closed; make sure that failure is observed.
            pendingRead?.ContinueWith(static t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            await DispatchCloseOnceAsync();
        }
    }

    internal Task SendFrameAsync(byte[] payload, Opcode opcode)
    {
        var frame = new Frame(opcode: opcode);
        frame.SetPayload(payload);
        return SendFrameAsync(frame);
    }

    internal Task CloseAsync()
    {
        return CloseAsync(CloseNormalClosure);
    }

    internal async Task FailAsync(Exception exception)
    {
        await HandleFailureAsync(exception, CloseInternalServerError);
    }

    private bool Accept()
    {
        if (!req.IsWebSocket())
        {
            c.Log.Warning("Not a websocket request, this code should never be reached");
            res.SendCode(HttpCodes.BAD_REQUEST);
            return false;
        }

        if (req.Method != HSB.Constants.HttpMethod.Get)
        {
            c.Log.Warning("WebSocket upgrade attempted with a method other than GET");
            res.SendCode(HttpCodes.METHOD_NOT_ALLOWED);
            return false;
        }

        var headers = req.Headers;
        if (!headers.ContainsKey("Sec-WebSocket-Key") || !headers.ContainsKey("Sec-WebSocket-Version"))
        {
            c.Log.Warning("Missing Sec-WebSocket-Key or Sec-WebSocket-Version, malformed request");
            res.SendCode(HttpCodes.BAD_REQUEST);
            return false;
        }

        if (!headers["Sec-WebSocket-Version"].Equals("13", StringComparison.Ordinal))
        {
            c.Log.Warning("Unsupported websocket version");
            res.SendCode(HttpCodes.UPGRADE_REQUIRED);
            return false;
        }

        if (!TryValidateKey(headers["Sec-WebSocket-Key"]))
        {
            c.Log.Warning("Malformed Sec-WebSocket-Key");
            res.SendCode(HttpCodes.BAD_REQUEST);
            return false;
        }

        if (options.RequireOriginHeader && !headers.ContainsKey("Origin"))
        {
            c.Log.Warning("Rejected websocket connection without Origin header");
            res.SendCode(HttpCodes.FORBIDDEN);
            return false;
        }

        if (headers.TryGetValue("Origin", out var origin))
        {
            if (options.AllowedOrigins.Length > 0 && !IsOriginAllowed(origin))
            {
                c.Log.Warning($"Rejected websocket origin '{origin}'");
                res.SendCode(HttpCodes.FORBIDDEN);
                return false;
            }

            if (options.ValidateOriginWithCors &&
                c.Cors != null &&
                !c.Cors.IsOriginAllowed(origin))
            {
                c.Log.Warning($"Rejected websocket origin '{origin}'");
                res.SendCode(HttpCodes.FORBIDDEN);
                return false;
            }

            // Secure default: with no allow list and no CORS policy, only same-origin browsers may connect.
            var originPolicyConfigured = options.AllowedOrigins.Length > 0 ||
                                         (options.ValidateOriginWithCors && c.Cors != null);
            if (!originPolicyConfigured && !options.AllowAnyOrigin && !IsSameOrigin(origin, headers))
            {
                c.Log.Warning($"Rejected cross-origin websocket handshake from '{origin}' (no origin policy configured)");
                res.SendCode(HttpCodes.FORBIDDEN);
                return false;
            }
        }

        res.SetReadTimeout(options.ReceivePollTimeoutMilliseconds);
        res.SetWriteTimeout(options.IdleTimeoutMilliseconds);

        SetState(WebSocketState.CONNECTING);

        var key = DigestKey(headers["Sec-WebSocket-Key"]);
        List<string> response =
        [
            "HTTP/1.1 101 Switching Protocols\r\n",
            "Upgrade: websocket\r\n",
            "Connection: Upgrade\r\n",
            "Sec-WebSocket-Accept: " + key + "\r\n",
        ];

        var selectedProtocol = string.Empty;
        if (headers.TryGetValue("Sec-WebSocket-Protocol", out var protocolHeader))
        {
            if (!TrySelectSubProtocol(protocolHeader, out selectedProtocol))
            {
                c.Log.Warning("Rejected websocket subprotocol negotiation");
                res.SendCode(HttpCodes.BAD_REQUEST);
                return false;
            }
        }

        if (!string.IsNullOrWhiteSpace(selectedProtocol))
        {
            response.Add("Sec-WebSocket-Protocol: " + selectedProtocol + "\r\n");
        }

        response.Add("\r\n");

        res.SendOrThrow(Encoding.UTF8.GetBytes(string.Join("", response)), false);

        SetState(WebSocketState.OPEN);
        connection.MarkOpen();
        return true;
    }

    private async Task MessageLoopAsync()
    {
        var buffer = new byte[options.ReceiveChunkSize];
        var pending = new byte[options.ReceiveChunkSize * 2];
        var pendingCount = 0;
        var fragmentedPayload = new List<byte>(options.ReceiveChunkSize * 2);
        Opcode? fragmentedOpcode = null;
        var lastReceiveAt = DateTime.UtcNow;
        var lastPingAt = DateTime.MinValue;
        var awaitingPong = false;
        var rateWindowStart = Environment.TickCount64;
        var dataFramesInWindow = 0;
        var controlFramesInWindow = 0;

        while (GetState() == WebSocketState.OPEN)
        {
            // The read stays pending across poll ticks (cancelling a TLS read would corrupt the stream);
            // the poll delay only decides when the idle/heartbeat checks run. No thread is parked while waiting.
            pendingRead ??= res.ReadAsync(buffer, 0, buffer.Length).AsTask();

            using (var pollDelay = new CancellationTokenSource())
            {
                var finished = await Task.WhenAny(
                    pendingRead,
                    Task.Delay(options.ReceivePollTimeoutMilliseconds, pollDelay.Token));
                pollDelay.Cancel();

                if (finished != pendingRead)
                {
                    var idleFor = DateTime.UtcNow - lastReceiveAt;
                    if (idleFor >= TimeSpan.FromMilliseconds(options.IdleTimeoutMilliseconds))
                    {
                        await CloseAsync(CloseNormalClosure);
                        return;
                    }

                    if (!awaitingPong &&
                        idleFor >= TimeSpan.FromMilliseconds(options.HeartbeatIntervalMilliseconds) &&
                        DateTime.UtcNow - lastPingAt >= TimeSpan.FromMilliseconds(options.HeartbeatIntervalMilliseconds))
                    {
                        await SendControlFrameAsync(Opcode.PING, []);
                        awaitingPong = true;
                        lastPingAt = DateTime.UtcNow;
                    }

                    continue;
                }
            }

            int received;
            try
            {
                received = await pendingRead;
            }
            catch (Exception ex) when (IsExpectedDisconnect(ex))
            {
                pendingRead = null;
                await HandleFailureAsync(ex, CloseNormalClosure, dispatchError: false);
                return;
            }

            pendingRead = null;

            if (received <= 0)
            {
                await CloseAsync(CloseNormalClosure, sendCloseFrame: false);
                return;
            }

            lastReceiveAt = DateTime.UtcNow;
            awaitingPong = false;
            pending = EnsurePendingCapacity(pending, pendingCount + received);
            Buffer.BlockCopy(buffer, 0, pending, pendingCount, received);
            pendingCount += received;

            if (pendingCount > options.MaxMessagePayloadBytes + 14)
            {
                await CloseAsync(CloseMessageTooBig);
                return;
            }

            while (pendingCount > 0)
            {
                if (!Frame.TryRead(pending.AsSpan(0, pendingCount), options.MaxFramePayloadBytes, out var frame, out var consumed, out var error))
                {
                    if (error != null)
                    {
                        await CloseAsync(
                            error.Contains("limit", StringComparison.OrdinalIgnoreCase)
                                ? CloseMessageTooBig
                                : CloseProtocolError);
                        return;
                    }

                    break;
                }

                pendingCount = CompactPendingBuffer(pending, pendingCount, consumed);

                if (frame == null)
                {
                    continue;
                }

                if (!frame.GetMask())
                {
                    await CloseAsync(CloseProtocolError);
                    return;
                }

                // Per-connection flood protection: a peer cannot make the server do unbounded work
                // (dispatching handlers, answering pings) with a stream of tiny frames.
                var now = Environment.TickCount64;
                if (now - rateWindowStart >= 1000)
                {
                    rateWindowStart = now;
                    dataFramesInWindow = 0;
                    controlFramesInWindow = 0;
                }

                var isControlFrame = frame.GetOpcode() is Opcode.CLOSE or Opcode.PING or Opcode.PONG;
                var overLimit = isControlFrame
                    ? options.MaxControlFramesPerSecond > 0 && ++controlFramesInWindow > options.MaxControlFramesPerSecond
                    : options.MaxMessagesPerSecond > 0 && ++dataFramesInWindow > options.MaxMessagesPerSecond;
                if (overLimit)
                {
                    c.Log.Warning($"[WS][RATE] id={connection.Id} ip={connection.RemoteIp} reason=\"frame rate limit exceeded\"");
                    await CloseAsync(ClosePolicyViolation);
                    return;
                }

                switch (frame.GetOpcode())
                {
                    case Opcode.CLOSE:
                        await CloseAsync(CloseNormalClosure);
                        return;
                    case Opcode.PING:
                        await SendControlFrameAsync(Opcode.PONG, frame.GetPayload());
                        break;
                    case Opcode.PONG:
                        awaitingPong = false;
                        break;
                    case Opcode.TEXT:
                    case Opcode.BINARY:
                    {
                        if (fragmentedOpcode != null)
                        {
                            await CloseAsync(CloseProtocolError);
                            return;
                        }

                        if (frame.GetFIN())
                        {
                            if (!await DispatchMessageAsync(frame.GetOpcode(), frame.GetPayload()))
                            {
                                return;
                            }

                            break;
                        }

                        fragmentedOpcode = frame.GetOpcode();
                        fragmentedPayload.Clear();
                        fragmentedPayload.AddRange(frame.GetPayload());
                        if (fragmentedPayload.Count > options.MaxMessagePayloadBytes)
                        {
                            await CloseAsync(CloseMessageTooBig);
                            return;
                        }

                        break;
                    }
                    case Opcode.CONTINUATION:
                    {
                        if (fragmentedOpcode == null)
                        {
                            await CloseAsync(CloseProtocolError);
                            return;
                        }

                        fragmentedPayload.AddRange(frame.GetPayload());
                        if (fragmentedPayload.Count > options.MaxMessagePayloadBytes)
                        {
                            await CloseAsync(CloseMessageTooBig);
                            return;
                        }

                        if (!frame.GetFIN())
                        {
                            break;
                        }

                        var completedOpcode = fragmentedOpcode.Value;
                        var payload = fragmentedPayload.ToArray();
                        fragmentedOpcode = null;
                        fragmentedPayload.Clear();

                        if (!await DispatchMessageAsync(completedOpcode, payload))
                        {
                            return;
                        }

                        break;
                    }
                    default:
                        await CloseAsync(CloseProtocolError);
                        return;
                }

                frame.Dispose();
            }
        }
    }

    private static bool IsValidUtf8(byte[] payload)
    {
        try
        {
            StrictUtf8.GetCharCount(payload);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }

    private static byte[] EnsurePendingCapacity(byte[] pending, int requiredCapacity)
    {
        if (pending.Length >= requiredCapacity)
        {
            return pending;
        }

        var newCapacity = pending.Length;
        while (newCapacity < requiredCapacity)
        {
            newCapacity *= 2;
        }

        Array.Resize(ref pending, newCapacity);
        return pending;
    }

    private static int CompactPendingBuffer(byte[] pending, int pendingCount, int consumed)
    {
        if (consumed <= 0)
        {
            return pendingCount;
        }

        var remaining = pendingCount - consumed;
        if (remaining > 0)
        {
            Buffer.BlockCopy(pending, consumed, pending, 0, remaining);
        }

        return remaining;
    }

    private async Task<bool> DispatchMessageAsync(Opcode opcode, byte[] payload)
    {
        // RFC 6455 8.1: a text message that is not valid UTF-8 must fail the connection (1007).
        if (opcode == Opcode.TEXT && !IsValidUtf8(payload))
        {
            await CloseAsync(CloseInvalidPayload);
            return false;
        }

        try
        {
            await connection.DispatchMessageAsync(new WebSocketMessage(payload, opcode == Opcode.TEXT));
            return true;
        }
        catch (Exception e)
        {
            await HandleFailureAsync(e, CloseInternalServerError);
            return false;
        }
    }

    private async Task SendFrameAsync(Frame frame)
    {
        await writeLock.WaitAsync();
        try
        {
            if (GetState() is WebSocketState.CLOSED or WebSocketState.CLOSING)
            {
                throw new InvalidOperationException("WebSocket is not connected");
            }

            res.SendOrThrow(frame.Build(), false);
        }
        catch (Exception ex) when (IsExpectedDisconnect(ex))
        {
            await HandleFailureAsync(ex, CloseNormalClosure, dispatchError: false);
            throw;
        }
        finally
        {
            writeLock.Release();
            frame.Dispose();
        }
    }

    private Task SendControlFrameAsync(Opcode opcode, byte[] payload)
    {
        var frame = new Frame(opcode: opcode);
        frame.SetPayload(payload);
        return SendFrameAsync(frame);
    }

    private async Task CloseAsync(ushort closeCode, bool sendCloseFrame = true)
    {
        var previousState = TransitionToClosing();
        if (previousState == WebSocketState.CLOSED)
        {
            return;
        }

        connection.MarkClosed();

        if (sendCloseFrame && previousState == WebSocketState.OPEN)
        {
            var frame = new Frame(opcode: Opcode.CLOSE);
            frame.SetPayload(BuildClosePayload(closeCode));

            try
            {
                await writeLock.WaitAsync();
                try
                {
                    if (previousState == WebSocketState.OPEN)
                    {
                        res.SendOrThrow(frame.Build(), false);
                    }
                }
                finally
                {
                    writeLock.Release();
                }
            }
            catch (Exception ex) when (IsExpectedDisconnect(ex))
            {
                if (!options.SuppressExpectedDisconnectErrors)
                {
                    c.Log.Debug($"WebSocket close write failed: {ex.Message}");
                }
            }
            finally
            {
                frame.Dispose();
            }
        }

        if (sendCloseFrame && previousState == WebSocketState.OPEN)
        {
            // The message loop may be waiting for data for a long time: dropping the socket after the grace period
            // makes it return even if the peer never answers the Close frame.
            _ = Task.Delay(CloseGraceMilliseconds).ContinueWith(_ => CloseSocket(), TaskScheduler.Default);
        }

        MarkClosed();
    }

    private static byte[] BuildClosePayload(ushort closeCode)
    {
        var payload = new byte[2];
        payload[0] = (byte)(closeCode >> 8);
        payload[1] = (byte)(closeCode & 0xFF);
        return payload;
    }

    private async Task HandleFailureAsync(Exception exception, ushort closeCode, bool dispatchError = true)
    {
        if (!(options.SuppressExpectedDisconnectErrors && IsExpectedDisconnect(exception)))
        {
            c.Log.Warning($"[WS][ERROR] id={connection.Id} ip={connection.RemoteIp} reason=\"{exception.Message}\"");
        }

        if (dispatchError &&
            !(options.SuppressExpectedDisconnectErrors && IsExpectedDisconnect(exception)) &&
            Interlocked.Exchange(ref errorDispatched, 1) == 0)
        {
            await DispatchErrorAsync(exception);
        }

        await CloseAsync(closeCode, sendCloseFrame: closeCode != CloseNormalClosure || !IsExpectedDisconnect(exception));
    }

    private void CloseSocket()
    {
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

    private async Task DispatchErrorAsync(Exception exception)
    {
        try
        {
            await connection.DispatchErrorAsync(exception);
        }
        catch (Exception e)
        {
            c.Log.Error($"WebSocket error handler failed: {e}");
        }
    }

    private async Task DispatchCloseOnceAsync()
    {
        if (Interlocked.Exchange(ref closeDispatched, 1) == 1)
        {
            return;
        }

        try
        {
            await connection.DispatchCloseAsync();
        }
        catch (Exception e)
        {
            await DispatchErrorAsync(e);
        }
    }

    private WebSocketState GetState()
    {
        return (WebSocketState)Volatile.Read(ref state);
    }

    private void SetState(WebSocketState newState)
    {
        Volatile.Write(ref state, (int)newState);
    }

    private WebSocketState TransitionToClosing()
    {
        while (true)
        {
            var current = GetState();
            if (current is WebSocketState.CLOSED or WebSocketState.CLOSING)
            {
                return current;
            }

            if (Interlocked.CompareExchange(ref state, (int)WebSocketState.CLOSING, (int)current) == (int)current)
            {
                return current;
            }
        }
    }

    private void MarkClosed()
    {
        SetState(WebSocketState.CLOSED);
        connection.MarkClosed();
    }

    private static bool TryValidateKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return false;
        }

        try
        {
            return Convert.FromBase64String(key).Length == 16;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsSameOrigin(string origin, IReadOnlyDictionary<string, string> headers)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var originUri) ||
            !headers.TryGetValue("Host", out var hostHeader) ||
            !Uri.TryCreate(originUri.Scheme + "://" + hostHeader, UriKind.Absolute, out var hostUri))
        {
            return false;
        }

        return string.Equals(originUri.Host, hostUri.Host, StringComparison.OrdinalIgnoreCase) &&
               originUri.Port == hostUri.Port;
    }

    private bool IsOriginAllowed(string origin)
    {
        if (options.AllowedOrigins.Contains("*"))
        {
            return true;
        }

        return options.AllowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase);
    }

    private bool TrySelectSubProtocol(string headerValue, out string selectedProtocol)
    {
        selectedProtocol = string.Empty;
        var requestedProtocols = headerValue
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (requestedProtocols.Length == 0)
        {
            return !options.RequireKnownSubProtocol;
        }

        if (options.AllowedSubProtocols.Length == 0)
        {
            selectedProtocol = requestedProtocols[0];
            return true;
        }

        selectedProtocol = requestedProtocols.FirstOrDefault(protocol =>
            options.AllowedSubProtocols.Contains(protocol, StringComparer.OrdinalIgnoreCase)) ?? string.Empty;

        return !string.IsNullOrWhiteSpace(selectedProtocol) || !options.RequireKnownSubProtocol;
    }

    private static bool IsExpectedDisconnect(Exception exception)
    {
        return exception switch
        {
            ObjectDisposedException => true,
            OperationCanceledException => true,
            IOException { InnerException: SocketException inner } => IsExpectedSocketError(inner.SocketErrorCode),
            SocketException socketException => IsExpectedSocketError(socketException.SocketErrorCode),
            _ => false
        };
    }

    private static bool IsExpectedSocketError(SocketError socketError)
    {
        return socketError is
            SocketError.ConnectionAborted or
            SocketError.ConnectionReset or
            SocketError.Shutdown or
            SocketError.NotConnected or
            SocketError.TimedOut or
            SocketError.OperationAborted;
    }
}
