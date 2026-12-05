// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Net;
using System.Net.Http;
using System.Net.Quic;
using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using HSB.Constants.TLS;
using HSB.Http.Http3;
using Xunit;

namespace HSB.Tests;

/// <summary>A fact that is skipped where .NET has no QUIC (macOS, Linux without libmsquic).</summary>
public sealed class Http3FactAttribute : FactAttribute
{
    public Http3FactAttribute()
    {
        if (!QuicListener.IsSupported)
        {
            Skip = "QUIC is not available on this platform";
        }
    }
}

public sealed class QpackTests
{
    [Fact]
    public void StaticIndexes_AndLiterals_Decode()
    {
        // required insert count 0, delta base 0, :method GET (17), :path / (1), then a literal name and value
        var block = new byte[] { 0, 0, 0xD1, 0xC1 }.Concat(RawLiteral("x-test", "yes")).ToArray();
        var decoded = Qpack.Decode(block, 4096, 4096);
        Assert.Equal([(":method", "GET"), (":path", "/"), ("x-test", "yes")], decoded);
    }

    private static byte[] RawLiteral(string name, string value) =>
        new byte[] { (byte) (0x20 | name.Length) }.Concat(Encoding.ASCII.GetBytes(name))
            .Concat([(byte) value.Length]).Concat(Encoding.ASCII.GetBytes(value)).ToArray();

    [Fact]
    public void Encoder_RoundTripsThroughTheDecoder()
    {
        var headers = new List<(string, string)>
        {
            (":status", "200"), ("content-type", "text/html; charset=utf-8"), ("x-custom", new string('a', 400)),
            ("set-cookie", "a=b"), ("cache-control", "max-age=0"), ("x-empty", "")
        };
        Assert.Equal(headers, Qpack.Decode(Qpack.Encode(headers), 8192, 8192));
    }

    [Theory]
    [InlineData("0100")]            // required insert count 1: needs a dynamic table
    [InlineData("0000 80")]         // index with T=0 (dynamic)
    [InlineData("0000 10")]         // post-base index
    [InlineData("0000 C7")]         // static index 7 is valid ... followed by truncated literal below
    public void DynamicTableReferences_AreRejected(string hex)
    {
        var bytes = Convert.FromHexString(hex.Replace(" ", ""));
        if (hex.EndsWith("C7"))
        {
            bytes = bytes.Concat(new byte[] { 0x51 }).ToArray(); // name reference, then the value is missing
        }

        Assert.Throws<QpackException>(() => Qpack.Decode(bytes, 4096, 4096));
    }
}

/// <summary>HTTP/3 over QUIC, driven by .NET's own HTTP/3 client (needs libmsquic on Linux).</summary>
public sealed class Http3Tests
{
    private static TestServer StartH3(Action<Configuration>? extra = null, bool http3 = true)
    {
        // The port is chosen inside the callback: TestServer calls it again when a bind fails.
        return TestServer.Start(config =>
        {
            var sslPort = TestServer.GetFreePort();
            config.HideBranding = true;
            config.Log.Enabled = Environment.GetEnvironmentVariable("HSB_TEST_DEBUG") == "1";
            config.Http.Versions = HttpVersions.Http11 | HttpVersions.Http2 | (http3 ? HttpVersions.Http3 : 0);
            config.Ssl = new SslConfiguration
            {
                UseDebugCertificate = true,
                CheckCertificateRevocation = false,
                PortMode = SslPortMode.DualPort,
                SslPort = (ushort) sslPort
            };
            config.Get("/hello", (Request req, Response res) => res.Send("hello over " + (req.Headers.GetValueOrDefault("Host", "?"))));
            config.Get("/big", (Request req, Response res) => res.Send(new string('x', 3 * 1024 * 1024)));
            config.Post("/echo", (Request req, Response res) => res.Send(req.Body));
            config.Get("/cookie", (Request req, Response res) => res.Send(req.Cookies.TryGetValue("a", out var a) ? a + "|" + req.Cookies["b"] : "none"));
            config.Get("/stream", async (Request req, Response res) =>
            {
                await res.InitStream();
                for (var i = 0; i < 5; i++)
                {
                    await res.AddStreamChunk("part" + i + ";");
                }

                await res.EndStream();
            });
            extra?.Invoke(config);
        });
    }

    private static int SslPortOf(TestServer server) => server.Config.Ssl.SslPort;

    private static HttpClient Client(Version version, HttpVersionPolicy policy = HttpVersionPolicy.RequestVersionExact) =>
        new(new SocketsHttpHandler
        {
            SslOptions = { RemoteCertificateValidationCallback = (_, _, _, _) => true },
            EnableMultipleHttp2Connections = false
        })
        {
            DefaultRequestVersion = version,
            DefaultVersionPolicy = policy,
            Timeout = TimeSpan.FromSeconds(30)
        };

    // A host name, not an address: on macOS QUIC refuses a handshake without SNI.
    private static string Url(TestServer server, string path) => $"https://localhost:{SslPortOf(server)}{path}";

    private static HttpRequestMessage Request(HttpMethod method, string url) =>
        new(method, url) { Version = HttpVersion.Version30, VersionPolicy = HttpVersionPolicy.RequestVersionExact };

    [Http3Fact]
    public async Task Get_IsServedOverHttp3()
    {
        var server = StartH3();
        using var client = Client(HttpVersion.Version30);
        var response = await client.GetAsync(Url(server, "/hello"));
        Assert.Equal(HttpVersion.Version30, response.Version);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.StartsWith("hello over localhost", await response.Content.ReadAsStringAsync());
        Assert.NotEqual(0, server.Server.Http3Port);
    }

    [Http3Fact]
    public async Task LargeResponses_FlowThroughQuic()
    {
        var server = StartH3();
        using var client = Client(HttpVersion.Version30);
        Assert.Equal(3 * 1024 * 1024, (await client.GetStringAsync(Url(server, "/big"))).Length);
    }

    [Http3Fact]
    public async Task LargeRequestBodies_FlowThroughQuic()
    {
        var server = StartH3();
        using var client = Client(HttpVersion.Version30);
        var payload = new string('p', 2 * 1024 * 1024);
        var echoed = await (await client.PostAsync(Url(server, "/echo"), new StringContent(payload))).Content.ReadAsStringAsync();
        Assert.Equal(payload.Length, echoed.Length);
    }

    [Http3Fact]
    public async Task ManyConcurrentRequests_AreServed()
    {
        var server = StartH3();
        using var client = Client(HttpVersion.Version30);
        var results = await Task.WhenAll(Enumerable.Range(0, 60).Select(_ => client.GetStringAsync(Url(server, "/hello"))));
        Assert.All(results, r => Assert.StartsWith("hello over", r));
    }

    [Http3Fact]
    public async Task Head_404_Streaming_AndCookies_Work()
    {
        var server = StartH3();
        using var client = Client(HttpVersion.Version30);

        var head = await client.SendAsync(Request(HttpMethod.Head, Url(server, "/hello")));
        Assert.Equal(HttpStatusCode.OK, head.StatusCode);
        Assert.Equal(HttpVersion.Version30, head.Version);
        Assert.Empty(await head.Content.ReadAsByteArrayAsync());

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Url(server, "/nothing-here"))).StatusCode);
        Assert.Equal("part0;part1;part2;part3;part4;", await client.GetStringAsync(Url(server, "/stream")));

        var request = Request(HttpMethod.Get, Url(server, "/cookie"));
        request.Headers.TryAddWithoutValidation("Cookie", "a=1; b=2");
        Assert.Equal("1|2", await (await client.SendAsync(request)).Content.ReadAsStringAsync());
    }

    [Http3Fact]
    public async Task OversizedBody_GetsA413()
    {
        var server = StartH3(config => config.Http.MaxBodySizeBytes = 100 * 1024);
        using var client = Client(HttpVersion.Version30);
        var response = await client.PostAsync(Url(server, "/echo"), new ByteArrayContent(new byte[1024 * 1024]));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Url(server, "/hello"))).StatusCode);
    }

    [Http3Fact]
    public async Task Http1AndHttp2Responses_AdvertiseHttp3WithAltSvc()
    {
        var server = StartH3();
        using var h2 = Client(HttpVersion.Version20);
        var response = await h2.GetAsync(Url(server, "/hello"));
        Assert.Equal(HttpVersion.Version20, response.Version);
        Assert.Contains($"h3=\":{SslPortOf(server)}\"", string.Join(",", response.Headers.GetValues("Alt-Svc")));

        using var h1 = Client(HttpVersion.Version11);
        Assert.True((await h1.GetAsync(Url(server, "/hello"))).Headers.Contains("Alt-Svc"));
    }

    [Fact]
    public async Task WhenHttp3IsOff_NoAltSvcIsSent_AndNothingListensOnUdp()
    {
        var server = StartH3(http3: false);
        using var h2 = Client(HttpVersion.Version20);
        var response = await h2.GetAsync(Url(server, "/hello"));
        Assert.False(response.Headers.Contains("Alt-Svc"));
        Assert.Equal(0, server.Server.Http3Port);
    }

    [Fact]
    public async Task Http3WithoutTls_IsSkippedWithoutBreakingTheServer()
    {
        var server = TestServer.Start(config =>
        {
            config.HideBranding = true;
            config.Http.Versions = HttpVersions.Http11 | HttpVersions.Http3;
            config.Get("/hello", (Request req, Response res) => res.Send("ok"));
        });
        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{server.Port}") };
        Assert.Equal("ok", await client.GetStringAsync("/hello"));
        Assert.Equal(0, server.Server.Http3Port);
    }
}

/// <summary>A hand-driven HTTP/3 client over QUIC: it can send what a well-behaved client never would.</summary>
internal sealed class RawH3Client : IAsyncDisposable
{
    private QuicConnection connection = null!;
    private readonly List<QuicStream> keepAlive = [];

    public static async Task<RawH3Client> ConnectAsync(int port, bool sendSettings = true)
    {
        var client = new RawH3Client();
        client.connection = await QuicConnection.ConnectAsync(new QuicClientConnectionOptions
        {
            RemoteEndPoint = new IPEndPoint(IPAddress.Loopback, port),
            DefaultStreamErrorCode = Http3Error.NoError,
            DefaultCloseErrorCode = Http3Error.NoError,
            MaxInboundUnidirectionalStreams = 10,
            MaxInboundBidirectionalStreams = 10,
            ClientAuthenticationOptions = new SslClientAuthenticationOptions
            {
                ApplicationProtocols = [new SslApplicationProtocol("h3")],
                TargetHost = "localhost",
                RemoteCertificateValidationCallback = (_, _, _, _) => true
            }
        });
        if (sendSettings)
        {
            await client.SendControlAsync(Varint.Frame(Http3FrameType.Settings, []));
        }

        return client;
    }

    /// <summary>Opens the control stream (once) and writes the given bytes after the stream type.</summary>
    public async Task SendControlAsync(byte[] frames, bool complete = false)
    {
        var stream = await connection.OpenOutboundStreamAsync(QuicStreamType.Unidirectional);
        keepAlive.Add(stream);
        await stream.WriteAsync(new byte[] { (byte) Http3StreamType.Control }.Concat(frames).ToArray(), complete);
    }

    public static byte[] Headers(params (string Name, string Value)[] headers)
    {
        // literal field lines with literal names, no Huffman: exactly what we are told, no validation
        using var section = new MemoryStream();
        section.WriteByte(0);
        section.WriteByte(0);
        foreach (var (name, value) in headers)
        {
            HSB.Http.Http2.HpackEncoder.WriteInteger(section, name.Length, 3, 0x20); // 001NH + a 3-bit prefix integer
            section.Write(Encoding.Latin1.GetBytes(name));
            HSB.Http.Http2.HpackEncoder.WriteInteger(section, value.Length, 7, 0);
            section.Write(Encoding.Latin1.GetBytes(value));
        }

        return Varint.Frame(Http3FrameType.Headers, section.ToArray());
    }

    public static byte[] GetRequest(string path = "/hello") =>
        Headers((":method", "GET"), (":scheme", "https"), (":path", path), (":authority", "localhost"));

    /// <summary>Opens a request stream and sends the bytes; with complete the request ends there.</summary>
    public async Task<QuicStream> RequestAsync(byte[] bytes, bool complete = true)
    {
        var stream = await connection.OpenOutboundStreamAsync(QuicStreamType.Bidirectional);
        await stream.WriteAsync(bytes, complete);
        return stream;
    }

    /// <summary>The error code the server used to abort the stream or the connection, or null if the read ended normally / timed out.</summary>
    public static async Task<long?> ErrorOfAsync(QuicStream stream, int timeoutMs = 5000)
    {
        using var cts = new CancellationTokenSource(timeoutMs);
        var buffer = new byte[4096];
        try
        {
            while (await stream.ReadAsync(buffer, cts.Token) > 0)
            {
            }

            return null;
        }
        catch (QuicException e)
        {
            return e.ApplicationErrorCode;
        }
        catch (SocketException)
        {
            return TransportClosed;
        }
        catch (OperationCanceledException)
        {
            return -1;
        }
    }

    /// <summary>
    /// Windows can report the closure of a connection to the client as a socket error (an ICMP "unreachable" that
    /// arrives after the server has closed) instead of the application error code. The server did close it; the
    /// code is not observable there.
    /// </summary>
    public const long TransportClosed = -2;

    /// <summary>Asserts the server closed with <paramref name="expected"/>, allowing for the Windows behaviour above.</summary>
    public static void AssertClosedWith(long expected, long? actual)
    {
        if (actual == TransportClosed && OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.Equal(expected, actual);
    }

    /// <summary>Waits for the server to close the connection and returns its error code.</summary>
    public async Task<long?> ConnectionErrorAsync(int timeoutMs = 5000)
    {
        using var cts = new CancellationTokenSource(timeoutMs);
        try
        {
            while (true)
            {
                var stream = await connection.AcceptInboundStreamAsync(cts.Token);
                keepAlive.Add(stream);
            }
        }
        catch (QuicException e)
        {
            return e.ApplicationErrorCode;
        }
        catch (SocketException)
        {
            return TransportClosed;
        }
        catch (OperationCanceledException)
        {
            return -1;
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var stream in keepAlive)
        {
            try { await stream.DisposeAsync(); } catch { /* closed */ }
        }

        try { await connection.DisposeAsync(); } catch { /* closed */ }
    }
}

public sealed class Http3SecurityTests
{
    private static TestServer Start(Action<Configuration>? extra = null)
    {
        // The port is chosen inside the callback: TestServer calls it again when a bind fails.
        return TestServer.Start(config =>
        {
            var sslPort = TestServer.GetFreePort();
            config.HideBranding = true;
            config.Http.Versions = HttpVersions.Http11 | HttpVersions.Http3;
            config.Ssl = new SslConfiguration
            {
                UseDebugCertificate = true,
                CheckCertificateRevocation = false,
                PortMode = SslPortMode.DualPort,
                SslPort = (ushort) sslPort
            };
            config.Get("/hello", (Request req, Response res) => res.Send("hello"));
            extra?.Invoke(config);
        });
    }

    private static int H3Port(TestServer server) => server.Config.Ssl.SslPort;

    [Http3Fact]
    public async Task ASimpleRequest_ReturnsAStatusAndABody()
    {
        var server = Start();
        await using var client = await RawH3Client.ConnectAsync(H3Port(server));
        var stream = await client.RequestAsync(RawH3Client.GetRequest());
        Assert.Null(await RawH3Client.ErrorOfAsync(stream)); // the stream ends normally
    }

    [Http3Fact]
    public async Task ControlStreamViolations_AreConnectionErrors()
    {
        var server = Start();

        await using (var client = await RawH3Client.ConnectAsync(H3Port(server), sendSettings: false))
        {
            // the first frame of the control stream is not SETTINGS
            await client.SendControlAsync(Varint.Frame(Http3FrameType.Data, [1]));
            RawH3Client.AssertClosedWith(Http3Error.MissingSettings, await client.ConnectionErrorAsync());
        }

        await using (var client = await RawH3Client.ConnectAsync(H3Port(server), sendSettings: false))
        {
            // closing the control stream
            await client.SendControlAsync(Varint.Frame(Http3FrameType.Settings, []), complete: true);
            RawH3Client.AssertClosedWith(Http3Error.ClosedCriticalStream, await client.ConnectionErrorAsync());
        }

        await using (var client = await RawH3Client.ConnectAsync(H3Port(server)))
        {
            // a second control stream
            await client.SendControlAsync(Varint.Frame(Http3FrameType.Settings, []));
            RawH3Client.AssertClosedWith(Http3Error.StreamCreationError, await client.ConnectionErrorAsync());
        }
    }

    [Http3Fact]
    public async Task FramesOutOfPlace_AreConnectionErrors()
    {
        var server = Start();
        await using var client = await RawH3Client.ConnectAsync(H3Port(server));
        await client.RequestAsync(Varint.Frame(Http3FrameType.Data, [1, 2, 3]), complete: false); // DATA before HEADERS
        RawH3Client.AssertClosedWith(Http3Error.FrameUnexpected, await client.ConnectionErrorAsync());
    }

    [Theory]
    [InlineData("uppercase")]
    [InlineData("crlf")]
    [InlineData("connection")]
    [InlineData("missing-path")]
    public async Task MalformedRequests_AreAbortedNotServed(string kind)
    {
        if (!QuicListener.IsSupported)
        {
            return;
        }

        var server = Start();
        await using var client = await RawH3Client.ConnectAsync(H3Port(server));
        var request = kind switch
        {
            "uppercase" => RawH3Client.Headers((":method", "GET"), (":scheme", "https"), (":path", "/hello"), ("X-Upper", "1")),
            "crlf" => RawH3Client.Headers((":method", "GET"), (":scheme", "https"), (":path", "/hello"), ("x-a", "1\r\nX-Admin: yes")),
            "connection" => RawH3Client.Headers((":method", "GET"), (":scheme", "https"), (":path", "/hello"), ("connection", "close")),
            _ => RawH3Client.Headers((":method", "GET"), (":scheme", "https"))
        };
        var stream = await client.RequestAsync(request);
        RawH3Client.AssertClosedWith(Http3Error.MessageError, await RawH3Client.ErrorOfAsync(stream));
    }

    [Http3Fact]
    public async Task ARequestThatEndsBeforeItsHeaders_IsIncomplete()
    {
        var server = Start();
        await using var client = await RawH3Client.ConnectAsync(H3Port(server));
        var stream = await client.RequestAsync([], complete: true);
        RawH3Client.AssertClosedWith(Http3Error.RequestIncomplete, await RawH3Client.ErrorOfAsync(stream));
    }

    [Http3Fact]
    public async Task AbortFlood_ClosesTheConnection()
    {
        var server = Start(config => config.Http.Http3.MaxStreamAbortsPer10Seconds = 20);
        await using var client = await RawH3Client.ConnectAsync(H3Port(server));
        for (var i = 0; i < 120; i++)
        {
            try
            {
                var stream = await client.RequestAsync(RawH3Client.GetRequest().Take(3).ToArray(), complete: false);
                stream.Abort(QuicAbortDirection.Both, Http3Error.RequestCancelled);
            }
            catch (Exception e) when (e is QuicException or SocketException)
            {
                break; // the server already closed the connection
            }
        }

        RawH3Client.AssertClosedWith(Http3Error.ExcessiveLoad, await client.ConnectionErrorAsync());
    }

    [Http3Fact]
    public async Task RandomBytesOnRequestStreams_NeverBreakTheServer()
    {
        var server = Start();
        var random = new Random(4242);
        for (var round = 0; round < 25; round++)
        {
            await using var client = await RawH3Client.ConnectAsync(H3Port(server));
            for (var i = 0; i < 10; i++)
            {
                var junk = new byte[random.Next(1, 80)];
                random.NextBytes(junk);
                try
                {
                    await client.RequestAsync(junk, complete: random.Next(2) == 0);
                }
                catch (Exception e) when (e is QuicException or SocketException)
                {
                    break;
                }
            }
        }

        using var http = new HttpClient(new SocketsHttpHandler { SslOptions = { RemoteCertificateValidationCallback = (_, _, _, _) => true } })
        {
            DefaultRequestVersion = HttpVersion.Version30,
            DefaultVersionPolicy = HttpVersionPolicy.RequestVersionExact
        };
        Assert.Equal("hello", await http.GetStringAsync($"https://localhost:{H3Port(server)}/hello"));
    }
}
