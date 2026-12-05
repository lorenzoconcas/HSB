// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace HSB.Tests;

public sealed class CorsTests
{
    private static readonly TestServer Restricted = TestServer.Start(config =>
    {
        config.Cors = new Cors(["https://a.example", "https://b.example"], [], [], []);
        config.Get("/ping", (Request req, Response res) => res.Send("pong"));
    });

    private static readonly TestServer Wildcard = TestServer.Start(config =>
    {
        config.Cors = new Cors(["*"], [], [], []);
        config.Get("/ping", (Request req, Response res) => res.Send("pong"));
    });

    private static string Get(string? origin) =>
        "GET /ping HTTP/1.1\r\nHost: x\r\n" + (origin == null ? "" : $"Origin: {origin}\r\n") + "\r\n";

    private static List<string> AllowOriginHeaders(string response) =>
        response.Split("\r\n\r\n")[0].Split("\r\n")
            .Where(l => l.StartsWith("Access-Control-Allow-Origin:", StringComparison.OrdinalIgnoreCase)).ToList();

    [Fact]
    public async Task AllowedOrigin_IsEchoedAlone_WithVaryOrigin()
    {
        var response = await Restricted.SendRawAsync(Get("https://b.example"));

        var headers = AllowOriginHeaders(response);
        Assert.Single(headers);
        Assert.Equal("Access-Control-Allow-Origin: https://b.example", headers[0]);
        Assert.Contains("Vary: Origin", response);
    }

    [Fact]
    public async Task UnlistedOrigin_IsRefused_AndNeverReceivesAllowOrigin()
    {
        var response = await Restricted.SendRawAsync(Get("https://evil.example"));

        Assert.Equal(403, TestServer.StatusOf(response));
        Assert.Empty(AllowOriginHeaders(response));
    }

    [Fact]
    public async Task SameOriginRequest_WithoutOriginHeader_GetsNoAllowOrigin()
    {
        var response = await Restricted.SendRawAsync(Get(null));

        Assert.Equal(200, TestServer.StatusOf(response));
        Assert.Empty(AllowOriginHeaders(response));
    }

    [Fact]
    public async Task Wildcard_EmitsStar()
    {
        var response = await Wildcard.SendRawAsync(Get("https://anything.example"));

        Assert.Equal(["Access-Control-Allow-Origin: *"], AllowOriginHeaders(response));
    }

    // ---- preflight ----------------------------------------------------------------------------

    private static string Preflight(string origin, string method, string? headers = null) =>
        "OPTIONS /ping HTTP/1.1\r\nHost: x\r\n" +
        $"Origin: {origin}\r\nAccess-Control-Request-Method: {method}\r\n" +
        (headers == null ? "" : $"Access-Control-Request-Headers: {headers}\r\n") + "\r\n";

    private static readonly TestServer Strict = TestServer.Start(config =>
    {
        config.Cors = new Cors(["https://a.example"], ["GET", "POST"], ["Content-Type", "Authorization"], ["X-Total"]);
        config.Get("/ping", (Request req, Response res) => res.Send("pong"));
    });

    [Fact]
    public async Task Preflight_ForAllowedRequest_Answers204WithTheNegotiatedHeaders()
    {
        var response = await Strict.SendRawAsync(Preflight("https://a.example", "POST", "Content-Type"));

        Assert.Equal(204, TestServer.StatusOf(response));
        Assert.Contains("Access-Control-Allow-Origin: https://a.example", response);
        Assert.Contains("Access-Control-Allow-Methods: GET, POST", response);
        Assert.Contains("Access-Control-Allow-Headers: Content-Type, Authorization", response);
        Assert.Contains("Access-Control-Max-Age: 600", response);
        Assert.EndsWith("\r\n\r\n", response); // no stray bytes after the headers of an empty response
    }

    [Fact]
    public async Task Preflight_HeaderNames_AreMatchedIgnoringCase_LikeBrowsersSendThem()
    {
        // browsers lower-case the names listed in Access-Control-Request-Headers
        var response = await Strict.SendRawAsync(Preflight("https://a.example", "POST", "content-type, authorization"));

        Assert.Equal(204, TestServer.StatusOf(response));
    }

    [Fact]
    public async Task Preflight_ForDisallowedMethod_IsRefused()
    {
        var response = await Strict.SendRawAsync(Preflight("https://a.example", "DELETE"));
        Assert.Equal(403, TestServer.StatusOf(response));
    }

    [Fact]
    public async Task Preflight_ForDisallowedHeader_IsRefused()
    {
        var response = await Strict.SendRawAsync(Preflight("https://a.example", "GET", "X-Evil"));
        Assert.Equal(403, TestServer.StatusOf(response));
    }

    [Fact]
    public async Task Preflight_ForUnlistedOrigin_IsRefused()
    {
        var response = await Strict.SendRawAsync(Preflight("https://evil.example", "GET"));
        Assert.Equal(403, TestServer.StatusOf(response));
        Assert.DoesNotContain("Access-Control-Allow-Methods", response);
    }

    [Fact]
    public async Task Wildcard_Preflight_EchoesTheRequestedMethodAndHeaders()
    {
        var response = await Wildcard.SendRawAsync(Preflight("https://any.example", "PUT", "X-Custom, Content-Type"));

        Assert.Equal(204, TestServer.StatusOf(response));
        Assert.Contains("Access-Control-Allow-Methods: PUT", response);
        Assert.Contains("Access-Control-Allow-Headers: X-Custom, Content-Type", response);
    }

    [Fact]
    public async Task ActualResponse_ExposesTheConfiguredHeaders()
    {
        var response = await Strict.SendRawAsync(Get("https://a.example"));
        Assert.Contains("Access-Control-Expose-Headers: X-Total", response);
    }

    [Fact]
    public async Task PlainOptions_WithoutCors_StillGoesToRouting()
    {
        var response = await Strict.SendRawAsync("OPTIONS /ping HTTP/1.1\r\nHost: x\r\n\r\n");
        Assert.NotEqual(204, TestServer.StatusOf(response));
    }
}
