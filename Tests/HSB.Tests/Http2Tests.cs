// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Net;
using System.Net.Http;
using System.Text;
using HSB.Constants;
using Xunit;

namespace HSB.Tests;

/// <summary>HTTP/2 over cleartext (h2c, prior knowledge), driven by .NET's own HTTP/2 client as an independent implementation.</summary>
public sealed class Http2Tests
{
    private static TestServer StartH2(Action<Configuration>? extra = null) => TestServer.Start(config =>
    {
        config.HideBranding = true;
        config.Http.Versions = HttpVersions.Http11 | HttpVersions.Http2;
        config.Http.AllowCleartextHttp2 = true;
        config.Get("/hello", (Request req, Response res) => res.Send("hello over " + req.Headers.GetValueOrDefault("Host", "?")));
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

    private static HttpClient Client(int port, bool http2 = true)
    {
        var handler = new SocketsHttpHandler { EnableMultipleHttp2Connections = false };
        return new HttpClient(handler)
        {
            BaseAddress = new Uri($"http://127.0.0.1:{port}"),
            DefaultRequestVersion = http2 ? HttpVersion.Version20 : HttpVersion.Version11,
            DefaultVersionPolicy = http2 ? HttpVersionPolicy.RequestVersionExact : HttpVersionPolicy.RequestVersionOrLower,
            Timeout = TimeSpan.FromSeconds(20)
        };
    }

    [Fact]
    public async Task Get_IsServedOverHttp2()
    {
        var server = StartH2();
        using var client = Client(server.Port);
        var response = await client.GetAsync("/hello");
        Assert.Equal(HttpVersion.Version20, response.Version);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.StartsWith("hello over 127.0.0.1", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Http11_StillWorksOnTheSamePort()
    {
        var server = StartH2();
        using var client = Client(server.Port, http2: false);
        var response = await client.GetAsync("/hello");
        Assert.Equal(HttpVersion.Version11, response.Version);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Post_BodyReachesTheHandler_AndFlowControlHandlesLargeUploads()
    {
        var server = StartH2();
        using var client = Client(server.Port);
        var payload = new string('p', 2 * 1024 * 1024);
        var response = await client.PostAsync("/echo", new StringContent(payload, Encoding.UTF8, "text/plain"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(payload.Length, (await response.Content.ReadAsStringAsync()).Length);
    }

    [Fact]
    public async Task LargeResponse_IsDeliveredWithinTheFlowControlWindow()
    {
        var server = StartH2();
        using var client = Client(server.Port);
        var body = await client.GetStringAsync("/big");
        Assert.Equal(3 * 1024 * 1024, body.Length);
    }

    [Fact]
    public async Task ManyConcurrentRequests_ShareOneConnection()
    {
        var server = StartH2();
        using var client = Client(server.Port);
        var results = await Task.WhenAll(Enumerable.Range(0, 60).Select(_ => client.GetStringAsync("/hello")));
        Assert.All(results, r => Assert.StartsWith("hello over", r));
        Assert.Equal(1, server.Server.OpenConnections);
    }

    [Fact]
    public async Task Head_And404_AndStreamedResponses_Work()
    {
        var server = StartH2();
        using var client = Client(server.Port);

        var head = await client.SendAsync(new HttpRequestMessage(System.Net.Http.HttpMethod.Head, "/hello")
        {
            Version = HttpVersion.Version20, VersionPolicy = HttpVersionPolicy.RequestVersionExact
        });
        Assert.Equal(HttpStatusCode.OK, head.StatusCode);
        Assert.Equal(HttpVersion.Version20, head.Version);
        Assert.Empty(await head.Content.ReadAsByteArrayAsync());

        var missing = await client.GetAsync("/nothing-here");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        Assert.Equal("part0;part1;part2;part3;part4;", await client.GetStringAsync("/stream"));
    }

    [Fact]
    public async Task SplitCookieFields_AreJoinedForTheHandler()
    {
        var server = StartH2();
        using var client = Client(server.Port);
        var request = new HttpRequestMessage(System.Net.Http.HttpMethod.Get, "/cookie")
        {
            Version = HttpVersion.Version20, VersionPolicy = HttpVersionPolicy.RequestVersionExact
        };
        request.Headers.TryAddWithoutValidation("Cookie", "a=1; b=2");
        Assert.Equal("1|2", await (await client.SendAsync(request)).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task OversizedBody_GetsA413_WithoutBufferingIt()
    {
        var server = StartH2(config => config.Http.MaxBodySizeBytes = 100 * 1024);
        using var client = Client(server.Port);
        var response = await client.PostAsync("/echo", new ByteArrayContent(new byte[1024 * 1024]));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        // the connection is still usable
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/hello")).StatusCode);
    }

    [Fact]
    public async Task HeavyConcurrentTraffic_CompletesWithoutStalling()
    {
        var server = StartH2();
        using var client = Client(server.Port);
        var downloads = Enumerable.Range(0, 100).Select(async _ => (await client.GetStringAsync("/big")).Length);
        var uploads = Enumerable.Range(0, 40).Select(async _ =>
        {
            var response = await client.PostAsync("/echo", new StringContent(new string('u', 300 * 1024)));
            return (await response.Content.ReadAsStringAsync()).Length;
        });
        var sizes = await Task.WhenAll(downloads.Concat(uploads));
        Assert.Equal(100, sizes.Count(s => s == 3 * 1024 * 1024));
        Assert.Equal(40, sizes.Count(s => s == 300 * 1024));
    }

    [Fact]
    public async Task Http2Disabled_RefusesThePreface()
    {
        var server = TestServer.Start(config =>
        {
            config.HideBranding = true;
            config.Http.AllowCleartextHttp2 = true; // has no effect while the version is off
            config.Get("/hello", (Request req, Response res) => res.Send("x"));
        });
        using var client = Client(server.Port);
        await Assert.ThrowsAnyAsync<HttpRequestException>(() => client.GetAsync("/hello"));
    }
}
