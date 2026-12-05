// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using HSB.Routing;
using Xunit;

namespace HSB.Tests;

public sealed class OpenApiRequestBodyTests
{
    [Fact]
    public async Task ValuesReadFromTheBody_AreDescribed()
    {
        var server = TestServer.Start(config =>
        {
            config.DiscoverControllers = false;
            config.OpenApi.Mode = HSB.OpenApi.Mode.SwaggerOnly;
            config.Post("/login", ([NamedParameter("username", required: true, body: true)] string username,
                [NamedParameter("remember", body: true)] bool remember,
                [NamedParameter("tags", body: true)] string[]? tags, Response res) => res.Send(""));
            config.Get("/search", ([NamedParameter("q")] string q, Response res) => res.Send(q));
        });
        var reply = await server.SendRawAsync("GET /openapi.json HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n");
        using var document = JsonDocument.Parse(reply.Split("\r\n\r\n", 2)[1]);
        var paths = document.RootElement.GetProperty("paths");

        var post = paths.GetProperty("/login").GetProperty("post");
        var body = post.GetProperty("requestBody");
        var schema = body.GetProperty("content").GetProperty("application/json").GetProperty("schema");

        Assert.True(body.GetProperty("required").GetBoolean());
        Assert.Equal("string", schema.GetProperty("properties").GetProperty("username").GetProperty("type").GetString());
        Assert.Equal("boolean", schema.GetProperty("properties").GetProperty("remember").GetProperty("type").GetString());
        Assert.Equal("array", schema.GetProperty("properties").GetProperty("tags").GetProperty("type").GetString());
        Assert.Equal(["username"], schema.GetProperty("required").EnumerateArray().Select(e => e.GetString()!).ToArray());
        Assert.True(post.GetProperty("responses").TryGetProperty("400", out _));
        Assert.False(paths.GetProperty("/search").GetProperty("get").TryGetProperty("requestBody", out _));
    }
}
