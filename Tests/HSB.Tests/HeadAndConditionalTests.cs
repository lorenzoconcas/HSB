// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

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

public sealed class ExpectContinueTests
{
    private static readonly TestServer Server = TestServer.Start(config =>
    {
        config.Http.MaxBodySizeBytes = 1024 * 1024;
        config.Post("/echo", (Request req, Response res) => res.Send(req.Body));
    });

    [Fact]
    public async Task Server_AnswersWith100Continue_BeforeTheBodyIsSent()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        await client.SendAsync("POST /echo HTTP/1.1\r\nHost: x\r\nContent-Type: text/plain\r\nContent-Length: 5\r\nExpect: 100-continue\r\n\r\n");
        var interim = await client.ReadReplyAsync(2000);
        Assert.Equal(100, interim!.Status);

        await client.SendAsync("hello");
        var final = await client.ReadReplyAsync();
        Assert.Equal(200, final!.Status);
        Assert.Equal("hello", final.Body);
    }

    [Fact]
    public async Task ChunkedBodies_GetTheInterimResponseToo()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        await client.SendAsync("POST /echo HTTP/1.1\r\nHost: x\r\nContent-Type: text/plain\r\nTransfer-Encoding: chunked\r\nExpect: 100-continue\r\n\r\n");
        Assert.Equal(100, (await client.ReadReplyAsync(2000))!.Status);

        await client.SendAsync("3\r\nabc\r\n0\r\n\r\n");
        Assert.Equal("abc", (await client.ReadReplyAsync())!.Body);
    }

    [Fact]
    public async Task OversizedBody_IsRefusedWithoutTheInterimResponse()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);

        await client.SendAsync("POST /echo HTTP/1.1\r\nHost: x\r\nContent-Length: 999999999\r\nExpect: 100-continue\r\n\r\n");
        var reply = await client.ReadReplyAsync();

        Assert.Equal(413, reply!.Status);
    }

    [Fact]
    public async Task UnknownExpectation_Is417()
    {
        var response = await Server.SendRawAsync("POST /echo HTTP/1.1\r\nHost: x\r\nContent-Length: 0\r\nExpect: something-else\r\n\r\n");
        Assert.Equal(417, TestServer.StatusOf(response));
    }

    [Fact]
    public async Task ClientThatSendsTheBodyImmediately_StillWorks()
    {
        using var client = await HttpTestClient.ConnectAsync(Server.Port);
        await client.SendAsync(
            "POST /echo HTTP/1.1\r\nHost: x\r\nContent-Type: text/plain\r\nContent-Length: 5\r\nExpect: 100-continue\r\n\r\nhello");

        var reply = await client.ReadReplyAsync();
        if (reply!.Status == 100) reply = await client.ReadReplyAsync(); // the interim answer is optional for the client

        Assert.Equal(200, reply!.Status);
        Assert.Equal("hello", reply.Body);
    }
}
