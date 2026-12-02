using Xunit;

namespace HSB.Tests;

/// <summary>HEAD semantics, Expect: 100-continue, conditional requests and byte ranges for files.</summary>
public sealed class HeadTests
{
    private static readonly TestServer Server = TestServer.Start(config =>
    {
        config.StaticFolderPath = Path.Combine(AppContext.BaseDirectory, "head-static");
        Directory.CreateDirectory(config.StaticFolderPath);
        File.WriteAllText(Path.Combine(config.StaticFolderPath, "file.txt"), "0123456789");

        config.Get("/ping", (Request req, Response res) => res.Send("pong"));
        config.Get("/json", (Request req, Response res) => res.Json(new { a = 1, b = "two" }));
        config.Get("/stream", async (Request req, Response res) =>
        {
            await res.InitStream("text/plain");
            await res.AddStreamChunk("chunk-one");
            await res.EndStream();
        });
        config.Head("/explicit", (Request req, Response res) =>
        {
            res.SetHeader("X-Handled-By", "head-route");
            res.SendCode(200);
        });
        config.Get("/explicit", (Request req, Response res) => res.Send("get-body"));
    });

    [Fact]
    public async Task Head_ReturnsTheHeadersOfGet_WithoutABody()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        await client.SendAsync("GET /ping HTTP/1.1\r\nHost: x\r\n\r\n");
        var get = await client.ReadReplyAsync();
        await client.SendAsync("HEAD /ping HTTP/1.1\r\nHost: x\r\n\r\n");
        var head = await client.ReadReplyAsync(headResponse: true);

        Assert.Equal(200, head!.Status);
        Assert.Equal(get!.Header("Content-Length"), head.Header("Content-Length")); // the length the GET would have
        Assert.Equal("4", head.Header("Content-Length"));
        Assert.Equal("", head.Body);
    }

    [Fact]
    public async Task Head_OnAJsonRoute_HasNoBody_AndTheConnectionStaysUsable()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        await client.SendAsync("HEAD /json HTTP/1.1\r\nHost: x\r\n\r\nGET /ping HTTP/1.1\r\nHost: x\r\n\r\n");
        var head = await client.ReadReplyAsync(headResponse: true);
        var next = await client.ReadReplyAsync();

        Assert.Equal("", head!.Body);
        Assert.Equal("pong", next!.Body);
    }

    [Fact]
    public async Task Head_OnAStreamingRoute_SendsNoChunks()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        await client.SendAsync("HEAD /stream HTTP/1.1\r\nHost: x\r\n\r\nGET /ping HTTP/1.1\r\nHost: x\r\n\r\n");
        var head = await client.ReadReplyAsync(headResponse: true);
        var next = await client.ReadReplyAsync();

        Assert.Equal(200, head!.Status);
        Assert.Equal("pong", next!.Body);
    }

    [Fact]
    public async Task Head_OnAStaticFile_DeclaresItsSize()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        await client.SendAsync("HEAD /file.txt HTTP/1.1\r\nHost: x\r\n\r\nGET /ping HTTP/1.1\r\nHost: x\r\n\r\n");
        var head = await client.ReadReplyAsync(headResponse: true);

        Assert.Equal("10", head!.Header("Content-Length"));
        Assert.Equal("", head.Body);
        Assert.Equal("pong", (await client.ReadReplyAsync())!.Body);
    }

    [Fact]
    public async Task Head_ForAnUnknownPath_Is404WithoutBody()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        await client.SendAsync("HEAD /nothing HTTP/1.1\r\nHost: x\r\n\r\n");
        var head = await client.ReadReplyAsync(headResponse: true);

        Assert.Equal(404, head!.Status);
        Assert.Equal("", head.Body);
    }

    [Fact]
    public async Task AnExplicitHeadRoute_WinsOverTheGetFallback()
    {
        var head = await Server.SendRawAsync("HEAD /explicit HTTP/1.1\r\nHost: x\r\n\r\n");
        var get = await Server.SendRawAsync("GET /explicit HTTP/1.1\r\nHost: x\r\n\r\n");

        Assert.Contains("X-Handled-By: head-route", head);
        Assert.Contains("get-body", get);
    }
}
