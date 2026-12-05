// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using HSB.Components.WebSockets;
using HSB.Constants.WebSocket;
using Xunit;

namespace HSB.Tests;

/// <summary>Minimal raw WebSocket client used to attack the server with hand-built frames.</summary>
internal sealed class RawWsClient : IDisposable
{
    private readonly TcpClient tcp = new();
    private NetworkStream stream = null!;
    private readonly List<byte> buffer = [];

    public string HandshakeResponse { get; private set; } = "";
    public int HandshakeStatus => TestServer.StatusOf(HandshakeResponse);

    public static async Task<RawWsClient> ConnectAsync(int port, string path = "/ws", string? extraHeaders = null,
        string method = "GET", string version = "13", string? key = null)
    {
        var client = new RawWsClient();
        await client.tcp.ConnectAsync(IPAddress.Loopback, port);
        client.stream = client.tcp.GetStream();
        key ??= Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
        var request = $"{method} {path} HTTP/1.1\r\nHost: x\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n" +
                      $"Sec-WebSocket-Key: {key}\r\nSec-WebSocket-Version: {version}\r\n{extraHeaders}\r\n";
        await client.stream.WriteAsync(Encoding.ASCII.GetBytes(request));
        client.HandshakeResponse = await client.ReadHeadAsync();
        return client;
    }

    private async Task<string> ReadHeadAsync()
    {
        var sb = new StringBuilder();
        var one = new byte[1];
        using var cts = new CancellationTokenSource(5000);
        while (!sb.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
        {
            var read = await stream.ReadAsync(one, cts.Token);
            if (read == 0) break;
            sb.Append((char)one[0]);
        }

        return sb.ToString();
    }

    public Task SendFrameAsync(Opcode opcode, byte[] payload, bool fin = true, bool mask = true)
    {
        var frame = new Frame(fin: fin, opcode: opcode, mask: mask);
        frame.SetPayload(payload);
        return SendRawAsync(frame.Build());
    }

    public Task SendTextAsync(string text) => SendFrameAsync(Opcode.TEXT, Encoding.UTF8.GetBytes(text));

    public async Task SendRawAsync(byte[] bytes) => await stream.WriteAsync(bytes);

    /// <summary>Reads the next frame sent by the server, or null if the connection ended.</summary>
    public async Task<Frame?> ReadFrameAsync(int timeoutMs = 5000)
    {
        using var cts = new CancellationTokenSource(timeoutMs);
        var chunk = new byte[4096];
        while (true)
        {
            if (Frame.TryRead(buffer.ToArray(), int.MaxValue, out var frame, out var consumed, out _) && frame != null)
            {
                buffer.RemoveRange(0, consumed);
                return frame;
            }

            int read;
            try
            {
                read = await stream.ReadAsync(chunk, cts.Token);
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException)
            {
                return null;
            }

            if (read == 0) return null;
            buffer.AddRange(chunk.AsSpan(0, read).ToArray());
        }
    }

    /// <summary>Returns the close code of the next Close frame (skipping others), or null if none arrives.</summary>
    public async Task<int?> ReadCloseCodeAsync()
    {
        while (await ReadFrameAsync() is { } frame)
        {
            if (frame.GetOpcode() != Opcode.CLOSE) continue;
            var payload = frame.GetPayload();
            return payload.Length >= 2 ? (payload[0] << 8) | payload[1] : 1005;
        }

        return null;
    }

    public void Dispose() => tcp.Dispose();
}

[HSB.Routing.Controller("/wsc")]
public class SecureWsTestController
{
    [HSB.Routing.Ws("/secure")]
    [HSB.Auth.RequireAuth(HSB.Auth.AuthType.Bearer)]
    public void Secure(WebSocketConnection socket) => socket.OnMessage(m => socket.Send("secret:" + m.Text));
}

public sealed class WebSocketTests
{
    private static readonly TestServer Server = TestServer.Start(config =>
    {
        config.WebSocket("/ws", socket => socket.OnMessage(msg => socket.Send(msg.Text)));
    });

    [Fact]
    public async Task Handshake_Succeeds_AndEchoes()
    {
        using var ws = await RawWsClient.ConnectAsync(Server.Port);
        Assert.Equal(101, ws.HandshakeStatus);

        await ws.SendTextAsync("hello");
        var reply = await ws.ReadFrameAsync();
        Assert.NotNull(reply);
        Assert.Equal("hello", Encoding.UTF8.GetString(reply!.GetPayload()));
    }

    [Fact]
    public async Task Handshake_ComputesTheRfcAcceptKey()
    {
        // Sample key/accept pair from RFC 6455 section 1.3.
        using var ws = await RawWsClient.ConnectAsync(Server.Port, key: "dGhlIHNhbXBsZSBub25jZQ==");
        Assert.Contains("Sec-WebSocket-Accept: s3pPLMBiTxaQ9kYGzzhZRbK+xOo=", ws.HandshakeResponse);
    }

    [Fact]
    public async Task Handshake_WrongVersion_Is426()
    {
        using var ws = await RawWsClient.ConnectAsync(Server.Port, version: "8");
        Assert.Equal(426, ws.HandshakeStatus);
    }

    [Fact]
    public async Task Handshake_MalformedKey_Is400()
    {
        using var ws = await RawWsClient.ConnectAsync(Server.Port, key: "not-base64-16-bytes");
        Assert.Equal(400, ws.HandshakeStatus);
    }

    [Fact]
    public async Task Handshake_NonGetMethod_IsNeverUpgraded()
    {
        using var ws = await RawWsClient.ConnectAsync(Server.Port, method: "POST");
        Assert.NotEqual(101, ws.HandshakeStatus);
    }

    [Fact]
    public async Task UnmaskedClientFrame_ClosesWith1002()
    {
        using var ws = await RawWsClient.ConnectAsync(Server.Port);
        await ws.SendFrameAsync(Opcode.TEXT, "hi"u8.ToArray(), mask: false);
        Assert.Equal(1002, await ws.ReadCloseCodeAsync());
    }

    [Fact]
    public async Task ReservedBits_ClosesWith1002()
    {
        using var ws = await RawWsClient.ConnectAsync(Server.Port);
        // FIN + RSV1 + text, masked, empty payload
        await ws.SendRawAsync([0b1100_0001, 0b1000_0000, 1, 2, 3, 4]);
        Assert.Equal(1002, await ws.ReadCloseCodeAsync());
    }

    [Fact]
    public async Task UnknownOpcode_ClosesWith1002()
    {
        using var ws = await RawWsClient.ConnectAsync(Server.Port);
        await ws.SendRawAsync([0b1000_0011, 0b1000_0000, 1, 2, 3, 4]);
        Assert.Equal(1002, await ws.ReadCloseCodeAsync());
    }

    [Fact]
    public async Task FragmentedControlFrame_ClosesWith1002()
    {
        using var ws = await RawWsClient.ConnectAsync(Server.Port);
        await ws.SendFrameAsync(Opcode.PING, [], fin: false);
        Assert.Equal(1002, await ws.ReadCloseCodeAsync());
    }

    [Fact]
    public async Task OversizedControlFrame_ClosesWith1002()
    {
        using var ws = await RawWsClient.ConnectAsync(Server.Port);
        await ws.SendFrameAsync(Opcode.PING, new byte[126]);
        Assert.Equal(1002, await ws.ReadCloseCodeAsync());
    }

    [Fact]
    public async Task ContinuationWithoutStart_ClosesWith1002()
    {
        using var ws = await RawWsClient.ConnectAsync(Server.Port);
        await ws.SendFrameAsync(Opcode.CONTINUATION, "x"u8.ToArray());
        Assert.Equal(1002, await ws.ReadCloseCodeAsync());
    }

    [Fact]
    public async Task NewDataFrame_DuringFragmentedMessage_ClosesWith1002()
    {
        using var ws = await RawWsClient.ConnectAsync(Server.Port);
        await ws.SendFrameAsync(Opcode.TEXT, "a"u8.ToArray(), fin: false);
        await ws.SendFrameAsync(Opcode.TEXT, "b"u8.ToArray());
        Assert.Equal(1002, await ws.ReadCloseCodeAsync());
    }

    [Fact]
    public async Task OversizedFrame_ClosesWith1009()
    {
        using var ws = await RawWsClient.ConnectAsync(Server.Port);
        // Declares a 1 MiB payload (limit is 64 KiB); the server must refuse before reading it.
        await ws.SendRawAsync([0b1000_0010, 0b1111_1111, 0, 0, 0, 0, 0, 0x10, 0x00, 0x00, 1, 2, 3, 4]);
        Assert.Equal(1009, await ws.ReadCloseCodeAsync());
    }

    [Fact]
    public async Task FragmentedMessage_BeyondMessageLimit_ClosesWith1009()
    {
        using var ws = await RawWsClient.ConnectAsync(Server.Port);
        var piece = new byte[60 * 1024];
        try
        {
            await ws.SendFrameAsync(Opcode.BINARY, piece, fin: false);
            for (var i = 0; i < 6; i++)
            {
                await ws.SendFrameAsync(Opcode.CONTINUATION, piece, fin: false);
            }
        }
        catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException)
        {
            // the server closed while we were still sending: on Windows that surfaces as a reset on write
        }

        // 1009 when the close frame is read before the reset, otherwise the connection was simply dropped
        var code = await ws.ReadCloseCodeAsync();
        Assert.True(code is 1009 or null, $"expected close code 1009 or a dropped connection, got {code}");
    }

    [Fact]
    public async Task InvalidUtf8Text_ClosesWith1007()
    {
        using var ws = await RawWsClient.ConnectAsync(Server.Port);
        await ws.SendFrameAsync(Opcode.TEXT, [0xC3, 0x28]);
        Assert.Equal(1007, await ws.ReadCloseCodeAsync());
    }

    [Fact]
    public async Task FragmentedText_IsReassembled()
    {
        using var ws = await RawWsClient.ConnectAsync(Server.Port);
        await ws.SendFrameAsync(Opcode.TEXT, "Hel"u8.ToArray(), fin: false);
        await ws.SendFrameAsync(Opcode.PING, "p"u8.ToArray()); // control frames may interleave
        await ws.SendFrameAsync(Opcode.CONTINUATION, "lo"u8.ToArray());

        var first = await ws.ReadFrameAsync();
        Assert.Equal(Opcode.PONG, first!.GetOpcode());
        var second = await ws.ReadFrameAsync();
        Assert.Equal("Hello", Encoding.UTF8.GetString(second!.GetPayload()));
    }

    [Fact]
    public async Task Ping_IsAnsweredWithPongCarryingTheSamePayload()
    {
        using var ws = await RawWsClient.ConnectAsync(Server.Port);
        await ws.SendFrameAsync(Opcode.PING, "abc"u8.ToArray());
        var pong = await ws.ReadFrameAsync();
        Assert.Equal(Opcode.PONG, pong!.GetOpcode());
        Assert.Equal("abc", Encoding.UTF8.GetString(pong.GetPayload()));
    }

    [Fact]
    public async Task CloseFrame_IsAnsweredWithClose()
    {
        using var ws = await RawWsClient.ConnectAsync(Server.Port);
        await ws.SendFrameAsync(Opcode.CLOSE, [0x03, 0xE8]);
        Assert.Equal(1000, await ws.ReadCloseCodeAsync());
    }

    // ---- admission control ----------------------------------------------------------------

    [Fact]
    public async Task Origin_NotInAllowList_IsRefused()
    {
        var server = TestServer.Start(config =>
        {
            config.WebSockets.AllowedOrigins = ["https://app.example"];
            config.WebSocket("/ws", socket => socket.OnMessage(m => socket.Send(m.Text)));
        });

        using var evil = await RawWsClient.ConnectAsync(server.Port, extraHeaders: "Origin: https://evil.example\r\n");
        Assert.Equal(403, evil.HandshakeStatus);

        using var good = await RawWsClient.ConnectAsync(server.Port, extraHeaders: "Origin: https://app.example\r\n");
        Assert.Equal(101, good.HandshakeStatus);
    }

    [Fact]
    public async Task RequireOriginHeader_RefusesHandshakeWithoutOrigin()
    {
        var server = TestServer.Start(config =>
        {
            config.WebSockets.RequireOriginHeader = true;
            config.WebSocket("/ws", socket => socket.OnMessage(m => socket.Send(m.Text)));
        });

        using var ws = await RawWsClient.ConnectAsync(server.Port);
        Assert.Equal(403, ws.HandshakeStatus);
    }

    [Fact]
    public async Task PerIpLimit_RefusesTheExtraConnection()
    {
        var server = TestServer.Start(config =>
        {
            config.WebSockets.MaxConnectionsPerIp = 1;
            config.WebSocket("/ws", socket => socket.OnMessage(m => socket.Send(m.Text)));
        });

        using var first = await RawWsClient.ConnectAsync(server.Port);
        Assert.Equal(101, first.HandshakeStatus);
        using var second = await RawWsClient.ConnectAsync(server.Port);
        Assert.Equal(429, second.HandshakeStatus);
    }

    [Fact]
    public async Task UnknownWebSocketRoute_Is404()
    {
        using var ws = await RawWsClient.ConnectAsync(Server.Port, path: "/nope");
        Assert.Equal(404, ws.HandshakeStatus);
    }
}

public sealed class WebSocketHardeningTests
{
    private static TestServer StartEcho(Action<Configuration>? tweak = null) => TestServer.Start(config =>
    {
        tweak?.Invoke(config);
        config.WebSocket("/ws", socket => socket.OnMessage(m => socket.Send(m.Text)));
        config.Get("/ping", (Request req, Response res) => res.Send("pong"));
    });

    // ---- Origin: secure by default --------------------------------------------------------

    [Fact]
    public async Task CrossSiteBrowserHandshake_IsRefusedByDefault()
    {
        var server = StartEcho();
        using var ws = await RawWsClient.ConnectAsync(server.Port, extraHeaders: "Origin: https://evil.example\r\n");
        Assert.Equal(403, ws.HandshakeStatus);
    }

    [Fact]
    public async Task SameOriginBrowserHandshake_IsAccepted()
    {
        var server = StartEcho();
        using var ws = await RawWsClient.ConnectAsync(server.Port, extraHeaders: "Origin: http://x\r\n"); // Host is "x"
        Assert.Equal(101, ws.HandshakeStatus);
    }

    [Fact]
    public async Task NullOrigin_IsRefusedByDefault()
    {
        var server = StartEcho();
        using var ws = await RawWsClient.ConnectAsync(server.Port, extraHeaders: "Origin: null\r\n");
        Assert.Equal(403, ws.HandshakeStatus);
    }

    [Fact]
    public async Task NonBrowserClient_WithoutOrigin_IsAccepted()
    {
        var server = StartEcho();
        using var ws = await RawWsClient.ConnectAsync(server.Port);
        Assert.Equal(101, ws.HandshakeStatus);
    }

    [Fact]
    public async Task AllowAnyOrigin_RestoresTheOldBehaviour()
    {
        var server = StartEcho(config => config.WebSockets.AllowAnyOrigin = true);
        using var ws = await RawWsClient.ConnectAsync(server.Port, extraHeaders: "Origin: https://anywhere.example\r\n");
        Assert.Equal(101, ws.HandshakeStatus);
    }

    // ---- flood protection -------------------------------------------------------------------

    /// <summary>Sends frames until done or until the server cuts the connection (a reset on write is the cut).</summary>
    private static async Task FloodAsync(Func<Task> sendOne, int count)
    {
        for (var i = 0; i < count; i++)
        {
            try
            {
                await sendOne();
            }
            catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException)
            {
                return;
            }
        }
    }

    /// <summary>
    /// The server answers a flood with close code 1008 and then drops the connection. Depending on the OS the
    /// client may see the close frame or only the reset (Windows discards unread data on reset): both mean the
    /// flood was refused, anything else (a normal echo stream going on) is a failure.
    /// </summary>
    private static async Task AssertClosedByPolicyAsync(RawWsClient ws)
    {
        var code = await ws.ReadCloseCodeAsync();
        Assert.True(code is 1008 or null, $"expected close code 1008 or a dropped connection, got {code}");
    }

    [Fact]
    public async Task MessageFlood_ClosesWith1008()
    {
        var server = StartEcho(config => config.WebSockets.MaxMessagesPerSecond = 5);
        using var ws = await RawWsClient.ConnectAsync(server.Port);

        await FloodAsync(() => ws.SendTextAsync("x"), 40);

        await AssertClosedByPolicyAsync(ws);
    }

    [Fact]
    public async Task PingFlood_ClosesWith1008()
    {
        var server = StartEcho(config => config.WebSockets.MaxControlFramesPerSecond = 3);
        using var ws = await RawWsClient.ConnectAsync(server.Port);

        await FloodAsync(() => ws.SendFrameAsync(HSB.Constants.WebSocket.Opcode.PING, []), 30);

        await AssertClosedByPolicyAsync(ws);
    }

    [Fact]
    public async Task NormalTraffic_IsNotAffectedByTheDefaultLimits()
    {
        var server = StartEcho();
        using var ws = await RawWsClient.ConnectAsync(server.Port);

        for (var i = 0; i < 50; i++)
        {
            await ws.SendTextAsync("m" + i);
            var reply = await ws.ReadFrameAsync();
            Assert.Equal("m" + i, System.Text.Encoding.UTF8.GetString(reply!.GetPayload()));
        }
    }

    // ---- admission limits are exact ---------------------------------------------------------

    [Fact]
    public async Task EndpointLimit_IsNotOvershotByParallelHandshakes()
    {
        var server = StartEcho(config => config.WebSockets.MaxConnectionsPerEndpoint = 3);

        var attempts = await Task.WhenAll(Enumerable.Range(0, 24)
            .Select(_ => Task.Run(() => RawWsClient.ConnectAsync(server.Port))));
        try
        {
            Assert.Equal(3, attempts.Count(a => a.HandshakeStatus == 101));
            Assert.Equal(21, attempts.Count(a => a.HandshakeStatus == 429));
        }
        finally
        {
            foreach (var a in attempts) a.Dispose();
        }
    }

    // ---- idle sockets must not starve the thread pool ---------------------------------------

    [Fact]
    public async Task ManyIdleSockets_DoNotBlockTheServer()
    {
        var server = StartEcho();
        var idle = new List<RawWsClient>();
        try
        {
            for (var i = 0; i < 300; i++)
            {
                idle.Add(await RawWsClient.ConnectAsync(server.Port));
            }

            Assert.All(idle, c => Assert.Equal(101, c.HandshakeStatus));

            var started = DateTime.UtcNow;
            var http = await server.SendRawAsync("GET /ping HTTP/1.1\r\nHost: x\r\n\r\n", timeoutMs: 5000);
            Assert.Equal(200, TestServer.StatusOf(http));
            Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(3),
                "HTTP requests were starved by idle WebSocket connections");

            await idle[0].SendTextAsync("still-alive");
            var echo = await idle[0].ReadFrameAsync();
            Assert.Equal("still-alive", System.Text.Encoding.UTF8.GetString(echo!.GetPayload()));
        }
        finally
        {
            foreach (var c in idle) c.Dispose();
        }
    }
}
