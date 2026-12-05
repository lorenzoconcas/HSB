// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB.Routing;
using Xunit;

namespace HSB.Tests;

public sealed class MinimalRouteParameterTests
{
    private static async Task<(int Status, string Body)> Send(TestServer server, string method, string path)
    {
        var reply = await server.SendRawAsync($"{method} {path} HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n");
        return (TestServer.StatusOf(reply), reply[(reply.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)..]);
    }

    private static TestServer Start() => TestServer.Start(config =>
    {
        config.Get("/items/:id", (Request req, Response res) => res.Send($"id={req.Parameters["id"]} q={req.Parameters.GetValueOrDefault("q")}"));
        config.Get("/items/new", (Response res) => res.Send("NEW"));
        config.Get("/items/:id/tags/:tag/", (Request req, Response res) => res.Send($"{req.Parameters["id"]}+{req.Parameters["tag"]}"));
        config.Delete("/orders/:id", ([NamedParameter("id")] int id, Response res) => res.Send($"order {id + 1}"));
        // the same path under another name: the first registration stays
        config.Get("/items/:name", (Response res) => res.Send("SECOND"));
    });

    [Theory]
    [InlineData("GET", "/items/7", "id=7 q=")]
    [InlineData("GET", "/items/7/?q=x", "id=7 q=x")]
    [InlineData("GET", "/items/a%20b", "id=a b q=")]
    [InlineData("GET", "/items/a%2Fb", "id=a%2Fb q=")]
    [InlineData("GET", "/items/new", "NEW")]
    [InlineData("GET", "/items/7/tags/red", "7+red")]
    [InlineData("DELETE", "/orders/41", "order 42")]
    public async Task ASegmentWithAName_IsFilledIn(string method, string path, string body)
    {
        var reply = await Send(Start(), method, path);

        Assert.Equal((200, body), reply);
    }

    [Theory]
    [InlineData("GET", "/items", 404)]
    [InlineData("GET", "/items/7/tags", 404)]
    [InlineData("DELETE", "/orders/abc", 400)]
    public async Task WhatDoesNotFit_IsRefused(string method, string path, int status)
    {
        Assert.Equal(status, (await Send(Start(), method, path)).Status);
    }

    [Fact]
    public async Task TheOpenApiDocument_DeclaresThem()
    {
        var server = TestServer.Start(config =>
        {
            config.OpenApi.Mode = HSB.OpenApi.Mode.SwaggerOnly;
            config.Get("/items/:id", (Response res) => res.Send(""));
        });

        var (status, document) = await Send(server, "GET", "/openapi.json");

        Assert.Equal(200, status);
        using var json = System.Text.Json.JsonDocument.Parse(document.Trim());
        var parameter = json.RootElement.GetProperty("paths").GetProperty("/items/{id}").GetProperty("get").GetProperty("parameters")[0];
        Assert.Equal("id", parameter.GetProperty("name").GetString());
        Assert.Equal("path", parameter.GetProperty("in").GetString());
    }

    [Fact]
    public async Task ARouteAddedWhileRunning_TakesParametersToo()
    {
        var server = Start();
        server.Config.Get("/late/:id", (Request req, Response res) => res.Send(req.Parameters["id"]));

        Assert.Equal((200, "5"), await Send(server, "GET", "/late/5"));
    }
}
