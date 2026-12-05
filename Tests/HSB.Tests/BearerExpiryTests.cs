// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB.Auth;
using Xunit;

namespace HSB.Tests;

public sealed class BearerExpiryTests
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(100);

    private static Task LetShortTokensExpire() => Task.Delay(250);

    [Fact]
    public void Tokens_ExpireAfterADay_UnlessToldOtherwise()
    {
        Assert.Equal(TimeSpan.FromHours(24), new Configuration().Credentials.BearerTokenLifetime);
    }

    [Fact]
    public async Task AnExpiredToken_IsRefused_ByTheServer()
    {
        var server = TestServer.Start(config =>
        {
            config.Credentials.AddBearerToken("brief", "ada", lifetime: TimeSpan.FromSeconds(1));
            config.Credentials.AddBearerToken("lasting", "bob");
            config.Get("/secret", [RequireAuth] (Request req, Response res) =>
                res.Send(req.GetAuthContext()!.ExpiresAt > DateTimeOffset.UtcNow ? "dated" : "undated"));
        });
        string Get(string token) => $"GET /secret HTTP/1.1\r\nHost: x\r\nAuthorization: Bearer {token}\r\nConnection: close\r\n\r\n";

        var before = await server.SendRawAsync(Get("brief"));
        Assert.StartsWith("HTTP/1.1 200", before);
        Assert.EndsWith("dated", before);

        await Task.Delay(1300);
        Assert.StartsWith("HTTP/1.1 401", await server.SendRawAsync(Get("brief")));
        Assert.StartsWith("HTTP/1.1 200", await server.SendRawAsync(Get("lasting")));
    }

    [Fact]
    public async Task TheDefaultLifetime_AppliesToTokensWithoutTheirOwn_WhateverTheOrder()
    {
        var credentials = new AuthenticationManager();
        credentials.AddBearerToken("default");
        credentials.AddBearerToken("forever", "ada", lifetime: Timeout.InfiniteTimeSpan);
        credentials.AddBearerToken("hour", "ada", lifetime: TimeSpan.FromHours(1));
        credentials.BearerTokenLifetime = Short;

        await LetShortTokensExpire();
        Assert.False(credentials.ValidateBearer("default"));
        Assert.True(credentials.ValidateBearer("forever"));
        Assert.True(credentials.ValidateBearer("hour"));
    }

    [Fact]
    public async Task RegisteringAgain_StartsANewPeriod()
    {
        var credentials = new AuthenticationManager();
        credentials.AddBearerToken("again", "ada", lifetime: Short);
        await LetShortTokensExpire();
        credentials.AddBearerToken("again", "ada");
        Assert.True(credentials.ValidateBearer("again"));
    }

    [Fact]
    public void AHugeLifetime_MeansNoExpiry_AndNonPositiveOnesAreRefused()
    {
        var credentials = new AuthenticationManager { BearerTokenLifetime = TimeSpan.MaxValue };
        credentials.AddBearerToken("huge");
        Assert.True(credentials.ValidateBearer("huge"));
        Assert.Throws<ArgumentOutOfRangeException>(() => credentials.BearerTokenLifetime = TimeSpan.Zero);
        Assert.Throws<ArgumentOutOfRangeException>(() => credentials.AddBearerToken("t", "ada", lifetime: TimeSpan.FromSeconds(-5)));
    }
}
