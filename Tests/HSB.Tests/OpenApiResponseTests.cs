// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using HSB.OpenApi.Attributes;
using Xunit;

namespace HSB.Tests;

public sealed class OpenApiResponseTests
{
    public class Order
    {
        public int Id { get; set; }
        public List<Line> Lines { get; set; } = [];
        public Order? Replaces { get; set; }
    }

    public class Line
    {
        public string Product { get; set; } = "";
    }

    public static class Other
    {
        public class Line
        {
            public bool Done { get; set; }
        }
    }

    private static async Task<JsonDocument> Document()
    {
        var server = TestServer.Start(config =>
        {
            config.OpenApi.Mode = HSB.OpenApi.Mode.SwaggerOnly;
            config.Get("/orders/:id",
                [ApiParameter("id", "The order", true, "int")]
                [ApiResponse(200, "The order", typeof(Order))]
                [ApiResponse(404, "No such order")]
                (Response res) => res.Send(""));
            config.Get("/lines", [ApiResponse(200, "Lines", typeof(Line[]))] (Response res) => res.Send(""));
            config.Get("/other", [ApiResponse(200, "Other", typeof(Other.Line))] (Response res) => res.Send(""));
            config.Get("/count", [ApiResponse(200, "How many", typeof(int))] (Response res) => res.Send(""));
        });

        var reply = await server.SendRawAsync("GET /openapi.json HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n");
        return JsonDocument.Parse(reply.Split("\r\n\r\n", 2)[1]);
    }

    private static JsonElement Response(JsonDocument document, string path, string status) =>
        document.RootElement.GetProperty("paths").GetProperty(path).GetProperty("get").GetProperty("responses").GetProperty(status);

    private static JsonElement Body(JsonDocument document, string path) =>
        Response(document, path, "200").GetProperty("content").GetProperty("application/json").GetProperty("schema");

    private static IEnumerable<string> References(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().SelectMany(property =>
            property.Name == "$ref" ? [property.Value.GetString()!] : References(property.Value)),
        JsonValueKind.Array => element.EnumerateArray().SelectMany(References),
        _ => []
    };

    [Fact]
    public async Task EveryReference_PointsToSomething()
    {
        using var document = await Document();
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");

        var references = References(document.RootElement).ToList();

        Assert.NotEmpty(references);
        Assert.All(references, reference =>
        {
            Assert.StartsWith("#/components/schemas/", reference);
            Assert.True(schemas.TryGetProperty(reference["#/components/schemas/".Length..], out _), reference);
        });
    }

    [Fact]
    public async Task ResponsesDescribeTheirBody_OnlyWhenTheyHaveAType()
    {
        using var document = await Document();

        Assert.EndsWith("/Order", Body(document, "/orders/{id}").GetProperty("$ref").GetString());
        Assert.False(Response(document, "/orders/{id}", "404").TryGetProperty("content", out _));
        Assert.False(Response(document, "/orders/{id}", "404").TryGetProperty("$ref", out _));
        Assert.Equal("array", Body(document, "/lines").GetProperty("type").GetString());
        Assert.NotEqual(Body(document, "/lines").GetProperty("items").GetProperty("$ref").GetString(),
            Body(document, "/other").GetProperty("$ref").GetString());
        Assert.Equal("integer", Body(document, "/count").GetProperty("type").GetString());
    }

    [Fact]
    public async Task ADescribedPathParameter_IsListedOnce()
    {
        using var document = await Document();

        var parameter = Assert.Single(document.RootElement.GetProperty("paths").GetProperty("/orders/{id}")
            .GetProperty("get").GetProperty("parameters").EnumerateArray());

        Assert.Equal("path", parameter.GetProperty("in").GetString());
        Assert.Equal("integer", parameter.GetProperty("schema").GetProperty("type").GetString());
    }
}
