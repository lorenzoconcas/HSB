using System.Text.Json;
using HSB.Components.Controller;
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
