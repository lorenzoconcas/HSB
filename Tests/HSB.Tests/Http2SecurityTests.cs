// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Buffers.Binary;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using HSB.Constants.TLS;
using HSB.Http;
using HSB.Http.Http2;
using Xunit;

namespace HSB.Tests;

/// <summary>A hand-driven HTTP/2 client: it can send what a well-behaved client never would.</summary>
internal sealed class RawH2Client : IDisposable
{
    private readonly TcpClient tcp = new();
    private NetworkStream stream = null!;

    public static async Task<RawH2Client> ConnectAsync(int port, bool settings = true)
    {
        var client = new RawH2Client();
        await client.tcp.ConnectAsync(IPAddress.Loopback, port);
        client.stream = client.tcp.GetStream();
        await client.stream.WriteAsync(Http2FrameIO.ClientPreface);
        if (settings)
        {
            await client.SendAsync(Http2FrameType.Settings, 0, 0, []);
        }

        return client;
    }

    /// <summary>Sends a frame; a server that already closed the connection (after a GOAWAY) is not an error for the test.</summary>
    public async Task SendAsync(byte type, byte flags, int streamId, byte[] payload)
    {
        try
        {
            await stream.WriteAsync(Http2FrameIO.Build(type, flags, streamId, payload));
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException)
        {
        }
    }

    /// <summary>A header block of literal fields without indexing and without Huffman, exactly as given (no validation).</summary>
    public static byte[] Block(params (string Name, string Value)[] headers)
    {
        using var output = new MemoryStream();
        foreach (var (name, value) in headers)
        {
            output.WriteByte(0x00);
            HpackEncoder.WriteInteger(output, name.Length, 7, 0);
            output.Write(Encoding.Latin1.GetBytes(name));
            HpackEncoder.WriteInteger(output, value.Length, 7, 0);
            output.Write(Encoding.Latin1.GetBytes(value));
        }

        return output.ToArray();
    }

    public static byte[] GetRequest(string path = "/hello") =>
        Block((":method", "GET"), (":scheme", "http"), (":path", path), (":authority", "localhost"));

    public Task SendHeadersAsync(int streamId, byte[] block, bool endStream = true) =>
        SendAsync(Http2FrameType.Headers, (byte) (Http2Flags.EndHeaders | (endStream ? Http2Flags.EndStream : 0)), streamId, block);

    public async Task<Http2Frame?> ReadAsync(int timeoutMs = 5000)
    {
        using var cts = new CancellationTokenSource(timeoutMs);
        try
        {
            return await Http2FrameIO.ReadFrameAsync(new NetworkTransport(tcp.Client), 1 << 24, cts.Token);
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or EndOfStreamException or SocketException)
        {
            return null; // timeout or reset
        }
    }

    /// <summary>Reads frames until one of the wanted type arrives (null on close or timeout).</summary>
    public async Task<Http2Frame?> ReadUntilAsync(byte type, int timeoutMs = 5000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < deadline)
        {
            var frame = await ReadAsync((int) Math.Max(100, deadline - Environment.TickCount64));
            if (frame == null) return null;
            if (frame.Value.Type == type) return frame;
        }

        return null;
    }

    public static Http2Error ErrorOf(Http2Frame goAway) => (Http2Error) BinaryPrimitives.ReadUInt32BigEndian(goAway.Payload.AsSpan(4));
    public static Http2Error ResetOf(Http2Frame rst) => (Http2Error) BinaryPrimitives.ReadUInt32BigEndian(rst.Payload);

    public void Dispose() => tcp.Dispose();

    private sealed class NetworkTransport(Socket socket) : ITransportConnection
    {
        public Socket Socket => socket;
        public EndPoint? RemoteEndPoint => socket.RemoteEndPoint;
        public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            socket.ReceiveAsync(buffer, SocketFlags.None, cancellationToken);
        public ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public void SetTimeouts(int receiveTimeoutMilliseconds, int sendTimeoutMilliseconds) { }
        public void Close() { }
        public void Dispose() { }
    }
}

public sealed class Http2SecurityTests
{
    private static TestServer Start(Action<Configuration>? extra = null) => TestServer.Start(config =>
    {
        config.HideBranding = true;
        config.Http.Versions = HttpVersions.Http11 | HttpVersions.Http2;
        config.Http.AllowCleartextHttp2 = true;
        config.Get("/hello", (Request req, Response res) => res.Send("hello"));
        config.Get("/slow", async (Request req, Response res) =>
        {
            await Task.Delay(300);
            res.Send("slow");
        });
        extra?.Invoke(config);
    });

    private static async Task ExpectGoAwayAsync(RawH2Client client, Http2Error expected)
    {
        var goAway = await client.ReadUntilAsync(Http2FrameType.GoAway);
        Assert.NotNull(goAway);
        Assert.Equal(expected, RawH2Client.ErrorOf(goAway!.Value));
    }

    private static async Task ExpectResetAsync(RawH2Client client, int streamId, Http2Error expected)
    {
        var rst = await client.ReadUntilAsync(Http2FrameType.RstStream);
        Assert.NotNull(rst);
        Assert.Equal(streamId, rst!.Value.StreamId);
        Assert.Equal(expected, RawH2Client.ResetOf(rst.Value));
    }

    [Fact]
    public async Task ASimpleRequest_ReturnsHeadersAndData()
    {
        var server = Start();
        using var client = await RawH2Client.ConnectAsync(server.Port);
        await client.SendHeadersAsync(1, RawH2Client.GetRequest());
        var headers = await client.ReadUntilAsync(Http2FrameType.Headers);
        Assert.NotNull(headers);
        var decoded = new HpackDecoder().Decode(headers!.Value.Payload);
        Assert.Contains((":status", "200"), decoded);
        var data = await client.ReadUntilAsync(Http2FrameType.Data);
        Assert.Equal("hello", Encoding.UTF8.GetString(data!.Value.Payload));
    }

    [Fact]
    public async Task Ping_IsAnsweredWithTheSamePayload()
    {
        var server = Start();
        using var client = await RawH2Client.ConnectAsync(server.Port);
        var payload = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        await client.SendAsync(Http2FrameType.Ping, 0, 0, payload);
        var pong = await client.ReadUntilAsync(Http2FrameType.Ping);
        Assert.NotNull(pong);
        Assert.Equal(Http2Flags.Ack, pong!.Value.Flags);
        Assert.Equal(payload, pong.Value.Payload);
    }

    [Fact]
    public async Task RapidReset_ClosesTheConnection()
    {
        var server = Start(config => config.Http.Http2.MaxStreamResetsPer10Seconds = 50);
        using var client = await RawH2Client.ConnectAsync(server.Port);
        for (var i = 0; i < 200; i++)
        {
            var id = 1 + 2 * i;
            await client.SendHeadersAsync(id, RawH2Client.GetRequest("/slow"));
            await client.SendAsync(Http2FrameType.RstStream, 0, id, [0, 0, 0, 8]);
        }

        await ExpectGoAwayAsync(client, Http2Error.EnhanceYourCalm);
    }

    [Fact]
    public async Task SettingsAndPingFloods_CloseTheConnection()
    {
        var server = Start(config => config.Http.Http2.MaxControlFramesPer10Seconds = 100);
        using var client = await RawH2Client.ConnectAsync(server.Port);
        for (var i = 0; i < 400; i++)
        {
            await client.SendAsync(Http2FrameType.Ping, 0, 0, new byte[8]);
        }

        await ExpectGoAwayAsync(client, Http2Error.EnhanceYourCalm);
    }

    [Fact]
    public async Task ContinuationFlood_IsCutOff()
    {
        var server = Start(config => config.Http.Http2.MaxHeaderBlockBytes = 4096);
        using var client = await RawH2Client.ConnectAsync(server.Port);
        await client.SendAsync(Http2FrameType.Headers, 0, 1, RawH2Client.Block((":method", "GET")));
        for (var i = 0; i < 100; i++)
        {
            await client.SendAsync(Http2FrameType.Continuation, 0, 1, new byte[1000]);
        }

        await ExpectGoAwayAsync(client, Http2Error.EnhanceYourCalm);
    }

    [Fact]
    public async Task ProtocolViolations_AreConnectionErrors()
    {
        var server = Start();

        using (var client = await RawH2Client.ConnectAsync(server.Port))
        {
            await client.SendHeadersAsync(2, RawH2Client.GetRequest()); // client streams must be odd
            await ExpectGoAwayAsync(client, Http2Error.ProtocolError);
        }

        using (var client = await RawH2Client.ConnectAsync(server.Port))
        {
            await client.SendAsync(Http2FrameType.WindowUpdate, 0, 0, [0, 0, 0, 0]); // zero increment
            await ExpectGoAwayAsync(client, Http2Error.ProtocolError);
        }

        using (var client = await RawH2Client.ConnectAsync(server.Port))
        {
            await client.SendAsync(Http2FrameType.Data, 0, 5, [1]); // DATA on an idle stream
            await ExpectGoAwayAsync(client, Http2Error.ProtocolError);
        }

        using (var client = await RawH2Client.ConnectAsync(server.Port, settings: false))
        {
            await client.SendAsync(Http2FrameType.Ping, 0, 0, new byte[8]); // first frame must be SETTINGS
            await ExpectGoAwayAsync(client, Http2Error.ProtocolError);
        }

        using (var client = await RawH2Client.ConnectAsync(server.Port))
        {
            await client.SendAsync(Http2FrameType.Data, 0, 1, new byte[20000]); // larger than the maximum frame size
            await ExpectGoAwayAsync(client, Http2Error.FrameSizeError);
        }
    }

    [Fact]
    public async Task BadPreface_ClosesTheConnection()
    {
        var server = Start();
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, server.Port);
        var stream = tcp.GetStream();
        // starts like the preface but is not one: handled as HTTP/1.1 (and rejected), never as HTTP/2
        await stream.WriteAsync("PRI * HTTP/1.1\r\n\r\n"u8.ToArray());
        var buffer = new byte[256];
        var read = await stream.ReadAsync(buffer);
        Assert.True(read == 0 || Encoding.ASCII.GetString(buffer, 0, read).StartsWith("HTTP/1.1 4"));
    }

    [Theory]
    [InlineData("uppercase")]
    [InlineData("crlf")]
    [InlineData("connection")]
    [InlineData("pseudo-after-regular")]
    [InlineData("missing-path")]
    [InlineData("content-length-mismatch")]
    public async Task MalformedRequests_AreResetNotServed(string kind)
    {
        var server = Start();
        using var client = await RawH2Client.ConnectAsync(server.Port);
        var block = kind switch
        {
            "uppercase" => RawH2Client.Block((":method", "GET"), (":scheme", "http"), (":path", "/hello"), ("X-Upper", "1")),
            "crlf" => RawH2Client.Block((":method", "GET"), (":scheme", "http"), (":path", "/hello"), ("x-a", "1\r\nX-Admin: yes")),
            "connection" => RawH2Client.Block((":method", "GET"), (":scheme", "http"), (":path", "/hello"), ("connection", "close")),
            "pseudo-after-regular" => RawH2Client.Block((":method", "GET"), ("x-a", "1"), (":scheme", "http"), (":path", "/hello")),
            "missing-path" => RawH2Client.Block((":method", "GET"), (":scheme", "http")),
            _ => RawH2Client.Block((":method", "POST"), (":scheme", "http"), (":path", "/hello"), ("content-length", "5"))
        };
        if (kind == "content-length-mismatch")
        {
            await client.SendHeadersAsync(1, block, endStream: false);
            await client.SendAsync(Http2FrameType.Data, Http2Flags.EndStream, 1, [1, 2]); // 2 bytes instead of 5
        }
        else
        {
            await client.SendHeadersAsync(1, block);
        }

        await ExpectResetAsync(client, 1, Http2Error.ProtocolError);
    }

    [Fact]
    public async Task StreamsBeyondTheConcurrencyLimit_AreRefused()
    {
        var server = Start(config => config.Http.Http2.MaxConcurrentStreams = 2);
        using var client = await RawH2Client.ConnectAsync(server.Port);
        for (var i = 0; i < 5; i++)
        {
            await client.SendHeadersAsync(1 + 2 * i, RawH2Client.GetRequest("/slow"));
        }

        var refused = 0;
        var finished = 0;
        var deadline = Environment.TickCount64 + 5000;
        while (Environment.TickCount64 < deadline && finished < 2)
        {
            var frame = await client.ReadAsync(1000);
            if (frame == null) break;
            if (frame.Value.Type == Http2FrameType.RstStream && RawH2Client.ResetOf(frame.Value) == Http2Error.RefusedStream) refused++;
            if (frame.Value.Type == Http2FrameType.Data && (frame.Value.Flags & Http2Flags.EndStream) != 0) finished++;
        }

        Assert.Equal(3, refused);
        Assert.Equal(2, finished);
    }

    [Fact]
    public async Task RandomFrames_NeverBreakTheServer()
    {
        var server = Start();
        var random = new Random(12345); // fixed seed: a failure must be reproducible
        for (var round = 0; round < 60; round++)
        {
            using var client = await RawH2Client.ConnectAsync(server.Port);
            for (var i = 0; i < 40; i++)
            {
                var payload = new byte[random.Next(0, 64)];
                random.NextBytes(payload);
                await client.SendAsync((byte) random.Next(0, 12), (byte) random.Next(0, 256), random.Next(0, 6), payload);
            }
        }

        // the server is alive and still speaks HTTP/2
        using var check = await RawH2Client.ConnectAsync(server.Port);
        await check.SendHeadersAsync(1, RawH2Client.GetRequest());
        var data = await check.ReadUntilAsync(Http2FrameType.Data);
        Assert.NotNull(data);
        Assert.Equal("hello", Encoding.UTF8.GetString(data!.Value.Payload));
    }

    [Fact]
    public async Task OverTls_AlpnNegotiatesHttp2()
    {
        var sslPort = TestServer.GetFreePort();
        var server = Start(config =>
        {
            config.Ssl = new SslConfiguration
            {
                UseDebugCertificate = true,
                CheckCertificateRevocation = false,
                PortMode = SslPortMode.DualPort,
                SslPort = (ushort) sslPort
            };
        });
        var handler = new SocketsHttpHandler
        {
            SslOptions = { RemoteCertificateValidationCallback = (_, _, _, _) => true }
        };
        using var client = new HttpClient(handler)
        {
            DefaultRequestVersion = HttpVersion.Version20,
            DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrHigher
        };
        var response = await client.GetAsync($"https://127.0.0.1:{sslPort}/hello");
        Assert.Equal(HttpVersion.Version20, response.Version);
        Assert.Equal("hello", await response.Content.ReadAsStringAsync());

        // a client that only speaks HTTP/1.1 still works on the same TLS port
        using var old = new HttpClient(new SocketsHttpHandler { SslOptions = { RemoteCertificateValidationCallback = (_, _, _, _) => true } })
        {
            DefaultRequestVersion = HttpVersion.Version11
        };
        var oldResponse = await old.GetAsync($"https://127.0.0.1:{sslPort}/hello");
        Assert.Equal(HttpVersion.Version11, oldResponse.Version);
    }
}
