// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xunit;

namespace HSB.Tests;

public sealed class SecureDefaultsTests
{
    private static readonly TestServer Server = TestServer.Start(config =>
    {
        config.Get("/ping", (Request req, Response res) => res.Send("pong"));
        config.Get("/a/:id", (Request req, Response res) => res.Send("route"));
    });

    [Fact]
    public async Task SecurityHeaders_AreOnByDefault()
    {
        var response = await Server.SendRawAsync("GET /ping HTTP/1.1\r\nHost: x\r\n\r\n");

        Assert.Contains("X-Content-Type-Options: nosniff", response);
        Assert.Contains("X-Frame-Options: DENY", response);
        Assert.Contains("Referrer-Policy: no-referrer", response);
        Assert.DoesNotContain("Strict-Transport-Security", response); // HSTS stays opt-in: it is sticky
    }

    [Fact]
    public async Task OverlongPath_IsRefused()
    {
        var response = await Server.SendRawAsync($"GET /{new string('a', 3000)} HTTP/1.1\r\nHost: x\r\n\r\n");
        Assert.Equal(414, TestServer.StatusOf(response));
    }

    [Theory]
    [InlineData("/a/%2e%2e/%2e%2e/x")]
    [InlineData("/a/..%2f..%2fx")]
    [InlineData("/a/..%5cx")]
    public async Task EncodedTraversalInTheUrl_IsRefused(string target)
    {
        var response = await Server.SendRawAsync($"GET {target} HTTP/1.1\r\nHost: x\r\n\r\n");
        Assert.Equal(400, TestServer.StatusOf(response));
    }

    [Fact]
    public async Task TooManyQueryParameters_AreRefused()
    {
        var query = string.Join("&", Enumerable.Range(0, 300).Select(i => $"p{i}=1"));
        var response = await Server.SendRawAsync($"GET /ping?{query} HTTP/1.1\r\nHost: x\r\n\r\n");
        Assert.Equal(400, TestServer.StatusOf(response));
    }

    [Fact]
    public async Task NormalRequests_StillWork()
    {
        var response = await Server.SendRawAsync("GET /ping?x=1&y=2 HTTP/1.1\r\nHost: x\r\nCookie: a=b\r\n\r\n");
        Assert.Equal(200, TestServer.StatusOf(response));
    }

    [Fact]
    public void RateLimiting_StaysOptIn()
    {
        // Per-IP limits need per-application tuning, so they are the one protection that is not on by default.
        Assert.False(new Configuration().Security.RateLimit.Enabled);
    }
}
