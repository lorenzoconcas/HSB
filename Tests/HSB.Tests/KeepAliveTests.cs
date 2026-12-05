// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text;
using Xunit;

namespace HSB.Tests;

/// <summary>HTTP/1.1 persistent connections: several requests per connection, pipelining and clean closes.</summary>
public sealed class KeepAliveTests
{
    private static readonly TestServer Server = TestServer.Start(config =>
    {
        config.StaticFolderPath = Path.Combine(AppContext.BaseDirectory, "ka-static");
        Directory.CreateDirectory(config.StaticFolderPath);
        File.WriteAllText(Path.Combine(config.StaticFolderPath, "file.txt"), "static-content");

        config.Get("/ping", (Request req, Response res) => res.Send("pong"));
        config.Post("/echo", (Request req, Response res) => res.Send(req.Body));
        config.Get("/redir", (Request req, Response res) => res.Redirect("/ping"));
        config.Get("/nocontent", (Request req, Response res) => res.SendCode(204));
        config.Get("/stream", async (Request req, Response res) =>
        {
            await res.InitStream("text/plain");
            await res.AddStreamChunk("one,");
            await res.AddStreamChunk("two");
            await res.EndStream();
        });
        config.Upload.TempPath = Path.Combine(Path.GetTempPath(), "hsb-ka-" + Guid.NewGuid().ToString("N"));
    });

    private const string Get = "GET /ping HTTP/1.1\r\nHost: x\r\n\r\n";

    private static string Post(string body) =>
        $"POST /echo HTTP/1.1\r\nHost: x\r\nContent-Type: text/plain\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\n\r\n{body}";

    private static string Chunked(params string[] chunks) =>
        "POST /echo HTTP/1.1\r\nHost: x\r\nContent-Type: text/plain\r\nTransfer-Encoding: chunked\r\n\r\n" +
        string.Concat(chunks.Select(c => $"{Encoding.UTF8.GetByteCount(c):X}\r\n{c}\r\n")) + "0\r\n\r\n";

    [Fact]
    public async Task TwoRequests_ShareOneConnection()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        await client.SendAsync(Get);
        var first = await client.ReadReplyAsync();
        await client.SendAsync(Get);
        var second = await client.ReadReplyAsync();

        Assert.Equal(200, first!.Status);
        Assert.Equal(200, second!.Status);
        Assert.Equal("pong", second.Body);
        Assert.False(await client.ServerClosesWithinAsync(300), "server closed a persistent connection");
    }

    [Fact]
    public async Task ManyRequests_OnOneConnection()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        for (var i = 0; i < 50; i++)
        {
            await client.SendAsync(Get);
            var reply = await client.ReadReplyAsync();
            Assert.Equal(200, reply!.Status);
        }
    }

    [Fact]
    public async Task PipelinedRequests_AreAnsweredInOrder()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        await client.SendAsync(Post("first") + Post("second") + Get);

        Assert.Equal("first", (await client.ReadReplyAsync())!.Body);
        Assert.Equal("second", (await client.ReadReplyAsync())!.Body);
        Assert.Equal("pong", (await client.ReadReplyAsync())!.Body);
    }

    [Fact]
    public async Task FixedLengthBody_FollowedByAnotherRequest()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        await client.SendAsync(Post("hello body"));
        Assert.Equal("hello body", (await client.ReadReplyAsync())!.Body);
        await client.SendAsync(Get);
        Assert.Equal("pong", (await client.ReadReplyAsync())!.Body);
    }

    [Fact]
    public async Task ChunkedBody_FollowedByAPipelinedRequest()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        await client.SendAsync(Chunked("ab", "cde") + Get);

        Assert.Equal("abcde", (await client.ReadReplyAsync())!.Body);
        Assert.Equal("pong", (await client.ReadReplyAsync())!.Body);
    }

    [Fact]
    public async Task MultipartUpload_FollowedByAPipelinedRequest()
    {
        const string boundary = "BND";
        var body = $"--{boundary}\r\nContent-Disposition: form-data; name=\"a\"\r\n\r\nvalue\r\n--{boundary}--\r\n";
        var upload = $"POST /echo HTTP/1.1\r\nHost: x\r\nContent-Type: multipart/form-data; boundary={boundary}\r\n" +
                     $"Content-Length: {Encoding.UTF8.GetByteCount(body)}\r\n\r\n{body}";
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        await client.SendAsync(upload + Get);

        Assert.Equal(200, (await client.ReadReplyAsync())!.Status);
        Assert.Equal("pong", (await client.ReadReplyAsync())!.Body);
    }

    [Fact]
    public async Task RequestSplitAcrossPackets_IsStillParsed()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        await client.SendAsync(Get);
        Assert.Equal(200, (await client.ReadReplyAsync())!.Status);

        var second = Post("split-body");
        await client.SendAsync(second[..20]);
        await Task.Delay(100);
        await client.SendAsync(second[20..]);
        Assert.Equal("split-body", (await client.ReadReplyAsync())!.Body);
    }

    // ---- closing ------------------------------------------------------------------------------

    [Fact]
    public async Task ConnectionClose_IsHonored()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        await client.SendAsync("GET /ping HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n");
        var reply = await client.ReadReplyAsync();

        Assert.Equal("Close", reply!.Header("Connection"), ignoreCase: true);
        Assert.True(await client.ServerClosesWithinAsync(2000));
    }

    [Fact]
    public async Task Http10_ClosesByDefault()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        await client.SendAsync("GET /ping HTTP/1.0\r\n\r\n");
        var reply = await client.ReadReplyAsync();

        Assert.Equal(200, reply!.Status);
        Assert.True(await client.ServerClosesWithinAsync(2000));
    }

    [Fact]
    public async Task Http10_WithKeepAliveHeader_StaysOpen()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        await client.SendAsync("GET /ping HTTP/1.0\r\nConnection: keep-alive\r\n\r\n");
        var reply = await client.ReadReplyAsync();
        Assert.Equal("keep-alive", reply!.Header("Connection"), ignoreCase: true);

        await client.SendAsync("GET /ping HTTP/1.0\r\nConnection: keep-alive\r\n\r\n");
        Assert.Equal(200, (await client.ReadReplyAsync())!.Status);
    }

    [Fact]
    public async Task HeadRequests_KeepTheConnectionOpen()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        await client.SendAsync("HEAD /ping HTTP/1.1\r\nHost: x\r\n\r\n");
        var head = await client.ReadReplyAsync(headResponse: true);
        Assert.Equal(200, head!.Status);

        await client.SendAsync(Get);
        Assert.Equal("pong", (await client.ReadReplyAsync())!.Body);
    }

    [Fact]
    public async Task MalformedRequest_ClosesTheConnection()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        await client.SendAsync(Get);
        await client.ReadReplyAsync();
        await client.SendAsync("GARBAGE\r\n\r\n");
        var reply = await client.ReadReplyAsync();

        Assert.Equal(400, reply!.Status);
        Assert.True(await client.ServerClosesWithinAsync(2000));
    }

    [Fact]
    public async Task OversizedBody_ClosesTheConnection()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        await client.SendAsync("POST /echo HTTP/1.1\r\nHost: x\r\nContent-Length: 999999999999\r\n\r\n");
        var reply = await client.ReadReplyAsync();

        Assert.Equal(413, reply!.Status);
        Assert.True(await client.ServerClosesWithinAsync(2000));
    }

    [Fact]
    public async Task MaxRequestsPerConnection_IsEnforced()
    {
        var limited = TestServer.Start(config =>
        {
            config.Http.MaxRequestsPerConnection = 3;
            config.Get("/ping", (Request req, Response res) => res.Send("pong"));
        });
        using var client = await HttpTestClient.ConnectAsync(limited.Port);

        for (var i = 1; i <= 3; i++)
        {
            await client.SendAsync(Get);
            var reply = await client.ReadReplyAsync();
            Assert.Equal(200, reply!.Status);
            if (i < 3) Assert.NotEqual("close", reply.Header("Connection")?.ToLowerInvariant());
            else Assert.Equal("close", reply.Header("Connection")?.ToLowerInvariant());
        }

        Assert.True(await client.ServerClosesWithinAsync(2000));
    }

    [Fact]
    public async Task KeepAliveCanBeDisabled()
    {
        var off = TestServer.Start(config =>
        {
            config.Http.EnableKeepAlive = false;
            config.Get("/ping", (Request req, Response res) => res.Send("pong"));
        });
        using var client = await HttpTestClient.ConnectAsync(off.Port);

        await client.SendAsync(Get);
        var reply = await client.ReadReplyAsync();

        Assert.Equal("close", reply!.Header("Connection")?.ToLowerInvariant());
        Assert.True(await client.ServerClosesWithinAsync(2000));
    }

    [Fact]
    public async Task IdleConnection_IsClosedAfterTheKeepAliveTimeout()
    {
        var idle = TestServer.Start(config =>
        {
            config.Http.KeepAliveTimeoutSeconds = 5; // the lowest value the configuration accepts
            config.Get("/ping", (Request req, Response res) => res.Send("pong"));
        });
        using var client = await HttpTestClient.ConnectAsync(idle.Port);

        await client.SendAsync(Get);
        Assert.Equal(200, (await client.ReadReplyAsync())!.Status);

        Assert.True(await client.ServerClosesWithinAsync(8000), "idle persistent connection was never closed");
    }

    // ---- framing of the different response kinds -----------------------------------------------

    [Fact]
    public async Task Redirect_DeclaresItsLength_AndTheConnectionContinues()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        await client.SendAsync("GET /redir HTTP/1.1\r\nHost: x\r\n\r\n");
        var redirect = await client.ReadReplyAsync();
        Assert.Equal(302, redirect!.Status);
        Assert.Equal("0", redirect.Header("Content-Length"));

        await client.SendAsync(Get);
        Assert.Equal("pong", (await client.ReadReplyAsync())!.Body);
    }

    [Fact]
    public async Task NoContent_HasNoContentLength_AndTheConnectionContinues()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        await client.SendAsync("GET /nocontent HTTP/1.1\r\nHost: x\r\n\r\n");
        var reply = await client.ReadReplyAsync();
        Assert.Equal(204, reply!.Status);
        Assert.Null(reply.Header("Content-Length"));

        await client.SendAsync(Get);
        Assert.Equal("pong", (await client.ReadReplyAsync())!.Body);
    }

    [Fact]
    public async Task ChunkedStreamingResponse_IsFollowedByAnotherRequest()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        await client.SendAsync("GET /stream HTTP/1.1\r\nHost: x\r\n\r\n");
        var stream = await client.ReadReplyAsync();
        Assert.Equal("one,two", stream!.Body);

        await client.SendAsync(Get);
        Assert.Equal("pong", (await client.ReadReplyAsync())!.Body);
    }

    [Fact]
    public async Task StaticFiles_AndErrorPages_KeepTheConnectionOpen()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        await client.SendAsync("GET /file.txt HTTP/1.1\r\nHost: x\r\n\r\n");
        Assert.Equal("static-content", (await client.ReadReplyAsync())!.Body);

        await client.SendAsync("GET /missing HTTP/1.1\r\nHost: x\r\n\r\n");
        Assert.Equal(404, (await client.ReadReplyAsync())!.Status);

        await client.SendAsync("GET /file.txt HTTP/1.1\r\nHost: x\r\n\r\n");
        Assert.Equal("static-content", (await client.ReadReplyAsync())!.Body);
    }

    [Fact]
    public async Task ManyParallelPersistentConnections_AllGetTheirAnswers()
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 40).Select(async _ =>
        {
            using var client = await HttpTestClient.ConnectAsync(Server.Port);
            var ok = 0;
            for (var i = 0; i < 20; i++)
            {
                await client.SendAsync(Get);
                if ((await client.ReadReplyAsync())?.Status == 200) ok++;
            }

            return ok;
        }));

        Assert.All(results, ok => Assert.Equal(20, ok));
    }
}
