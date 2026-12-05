// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using HSB.Routing;
using HSB.OpenApi.Attributes;
using Xunit;

namespace HSB.Tests;

[Controller("/oa")]
[ApiTag("OpenApi test")]
public class OpenApiTestController
{
    [Get("/items")]
    [ApiSummary("List items")]
    public void List(Request req, Response res) => res.Send("[]");

    [Post("/items")]
    [ApiSummary("Create item")]
    public void Create(Request req, Response res) => res.Send("{}");
}

public sealed class OpenApiTests
{
    private static readonly TestServer Server = TestServer.Start(config =>
    {
        config.OpenApi.Mode = HSB.OpenApi.Mode.SwaggerOnly;
        config.Get("/plain", (Request req, Response res) => res.Send("ok"));
        config.Query("/search", (Request req, Response res) => res.Send("found"));
    });

    private static async Task<JsonDocument> FetchAsync()
    {
        var response = await Server.SendRawAsync("GET /openapi.json HTTP/1.1\r\nHost: x\r\n\r\n");
        Assert.Equal(200, TestServer.StatusOf(response));
        var body = response.Split("\r\n\r\n", 2)[1];
        return JsonDocument.Parse(body);
    }

    [Fact]
    public async Task Document_IsValidJson_OpenApi32()
    {
        using var doc = await FetchAsync();

        Assert.Equal("3.2.0", doc.RootElement.GetProperty("openapi").GetString());
        Assert.True(doc.RootElement.TryGetProperty("info", out _));
        Assert.True(doc.RootElement.TryGetProperty("paths", out _));
    }

    [Fact]
    public async Task Document_ListsMinimalRoutes_AndQueryOperations()
    {
        using var doc = await FetchAsync();
        var paths = doc.RootElement.GetProperty("paths");

        Assert.True(paths.GetProperty("/plain").TryGetProperty("get", out _));
        Assert.True(paths.GetProperty("/search").TryGetProperty("query", out _),
            "QUERY must be a native operation in OpenAPI 3.2");
    }

    [Fact]
    public async Task Document_ListsControllerRoutes_WithMetadata()
    {
        using var doc = await FetchAsync();
        var items = doc.RootElement.GetProperty("paths").GetProperty("/oa/items");

        Assert.Equal("List items", items.GetProperty("get").GetProperty("summary").GetString());
        Assert.True(items.TryGetProperty("post", out _));
    }

    [Fact]
    public async Task SwaggerUi_IsServed()
    {
        var response = await Server.SendRawAsync("GET /api HTTP/1.1\r\nHost: x\r\n\r\n");
        Assert.Equal(200, TestServer.StatusOf(response));
        Assert.Contains("swagger", response, StringComparison.OrdinalIgnoreCase);
    }
}

public sealed class SamePathDifferentMethodsTests
{
    [Fact]
    public async Task GetAndPostOnTheSamePath_StartAndAreBothDocumented()
    {
        // A very common REST layout; registering it used to throw "An item with the same key has already been added".
        var server = TestServer.Start(config =>
        {
            config.OpenApi.Mode = HSB.OpenApi.Mode.SwaggerOnly;
            config.Get("/things", (Request req, Response res) => res.Send("list"));
            config.Post("/things", (Request req, Response res) => res.Send("created"));
            config.Head("/things", (Request req, Response res) => res.SendCode(200));
        });

        Assert.Contains("list", await server.SendRawAsync("GET /things HTTP/1.1\r\nHost: x\r\n\r\n"));
        Assert.Contains("created", await server.SendRawAsync("POST /things HTTP/1.1\r\nHost: x\r\nContent-Length: 0\r\n\r\n"));

        var openapi = await server.SendRawAsync("GET /openapi.json HTTP/1.1\r\nHost: x\r\n\r\n");
        using var doc = System.Text.Json.JsonDocument.Parse(openapi.Split("\r\n\r\n", 2)[1]);
        var item = doc.RootElement.GetProperty("paths").GetProperty("/things");
        Assert.True(item.TryGetProperty("get", out _));
        Assert.True(item.TryGetProperty("post", out _));
        Assert.True(item.TryGetProperty("head", out _));
    }
}

public sealed class OpenApiDefaultTests
{
    [Fact]
    public async Task NothingIsPublished_UnlessAskedFor()
    {
        var file = Path.Combine(Path.GetTempPath(), $"hsb-openapi-{Guid.NewGuid():N}.json");
        var server = TestServer.Start(config =>
        {
            config.OpenApi.FilePath = file;
            config.Get("/secret", (Response res) => res.Send(""));
        });

        Assert.Equal(HSB.OpenApi.Mode.Disabled, server.Config.OpenApi.Mode);
        Assert.Equal(404, TestServer.StatusOf(await server.SendRawAsync("GET /openapi.json HTTP/1.1\r\nHost: x\r\n\r\n")));
        Assert.Equal(404, TestServer.StatusOf(await server.SendRawAsync("GET /api HTTP/1.1\r\nHost: x\r\n\r\n")));
        Assert.False(File.Exists(file));
    }

    [Theory]
    [InlineData("""{"OpenApi":{"Mode":"swaggerOnly","Path":"/docs"}}""")]
    [InlineData("""{"openApi":{"mode":1,"path":"/docs"}}""")]
    public void ItCanBeTurnedOn_FromAJsonConfiguration(string json)
    {
        var config = new Configuration(json);

        Assert.Equal(HSB.OpenApi.Mode.SwaggerOnly, config.OpenApi.Mode);
        Assert.Equal("/docs", config.OpenApi.Path);
    }

    [Fact]
    public void AnUnknownMode_IsAnError()
    {
        Assert.Throws<InvalidDataException>(() => new Configuration("""{"OpenApi":{"Mode":"sometimes"}}"""));
    }
}
