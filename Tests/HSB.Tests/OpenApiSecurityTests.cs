// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using HSB.Auth;
using Xunit;

namespace HSB.Tests;

public sealed class OpenApiSecurityTests
{
    private static async Task<JsonDocument> Document(Action<Configuration> configure)
    {
        var server = TestServer.Start(config =>
        {
            config.DiscoverControllers = false;   // only the routes of the test
            config.OpenApi.Mode = HSB.OpenApi.Mode.SwaggerOnly;
            configure(config);
        });
        var reply = await server.SendRawAsync("GET /openapi.json HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n");
        return JsonDocument.Parse(reply.Split("\r\n\r\n", 2)[1]);
    }

    private static JsonElement Get(JsonDocument document, string path) =>
        document.RootElement.GetProperty("paths").GetProperty(path).GetProperty("get");

    private static string[] Accepted(JsonElement operation) =>
        operation.GetProperty("security").EnumerateArray().Select(r => r.EnumerateObject().Single().Name).ToArray();

    private static JsonElement Schemes(JsonDocument document) =>
        document.RootElement.GetProperty("components").GetProperty("securitySchemes");

    [Fact]
    public async Task ProtectedRoutes_NameTheSchemesTheyAccept()
    {
        using var document = await Document(config =>
        {
            config.Authentication.EnableApiKey = true;
            config.Authentication.ApiKeyHeaderName = "X-Drop-Key";
            config.Get("/open", (Response res) => res.Send(""));
            config.Get("/token", [RequireAuth] (Response res) => res.Send(""));
            config.Get("/either", [RequireAuth(AuthType.All, Roles = ["admin", "ops"])] (Response res) => res.Send(""));
        });

        Assert.False(Get(document, "/open").TryGetProperty("security", out _));
        Assert.Equal(["bearer"], Accepted(Get(document, "/token")));
        // Basic and Custom are not enabled
        Assert.Equal(["bearer", "apiKey"], Accepted(Get(document, "/either")));
        Assert.Equal("bearer", Schemes(document).GetProperty("bearer").GetProperty("scheme").GetString());
        Assert.Equal("X-Drop-Key", Schemes(document).GetProperty("apiKey").GetProperty("name").GetString());
        Assert.False(Schemes(document).TryGetProperty("basic", out _));

        Assert.True(Get(document, "/token").GetProperty("responses").TryGetProperty("401", out _));
        Assert.False(Get(document, "/token").GetProperty("responses").TryGetProperty("403", out _));
        Assert.True(Get(document, "/either").GetProperty("responses").TryGetProperty("403", out _));
        Assert.Contains("admin, ops", Get(document, "/either").GetProperty("description").GetString());
    }

    [Fact]
    public async Task ARenamedAuthorizationHeader_IsAskedByName()
    {
        using var document = await Document(config =>
        {
            config.Authentication.AuthorizationHeaderName = "X-Auth";
            config.Authentication.EnableBasic = true;
            config.Get("/token", [RequireAuth(AuthType.Basic)] (Response res) => res.Send(""));
        });

        var scheme = Schemes(document).GetProperty("basic");
        Assert.Equal("apiKey", scheme.GetProperty("type").GetString());
        Assert.Equal("X-Auth", scheme.GetProperty("name").GetString());
    }

    [Fact]
    public async Task WithoutProtectedRoutes_ThereIsNothingToAuthorize()
    {
        using var document = await Document(config => config.Get("/open", (Response res) => res.Send("")));

        Assert.False(document.RootElement.GetProperty("components").TryGetProperty("securitySchemes", out _));
    }
}
