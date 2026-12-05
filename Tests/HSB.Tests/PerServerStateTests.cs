// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB.Auth;
using Xunit;

namespace HSB.Tests;

/// <summary>Sessions and identities belong to a server, not to the process.</summary>
public sealed class PerServerStateTests
{
    private static string Get(string path, string headers = "") => $"GET {path} HTTP/1.1\r\nHost: x\r\n{headers}\r\n";

    private static void Visits(Configuration config) => config.Get("/visit", (Request req, Response res) =>
    {
        var session = req.GetSession();
        var visits = session.GetAttribute<int>("visits") + 1;
        session.SetAttribute("visits", visits);
        res.Send($"visit {visits}");
    });

    private static string SessionCookie(string response)
    {
        var start = response.IndexOf("hsbst=", StringComparison.Ordinal);
        return response[start..response.IndexOf(';', start)];
    }

    [Fact]
    public async Task ATokenRegisteredOnOneServer_IsRefusedByAnother()
    {
        var first = TestServer.Start(config => config.Credentials.AddBearerToken("only-first", "ada"));
        var second = TestServer.Start(_ => { });
        var request = Get("/secure/data", "Authorization: Bearer only-first\r\n");

        Assert.Equal(200, TestServer.StatusOf(await first.SendRawAsync(request)));
        Assert.Equal(401, TestServer.StatusOf(await second.SendRawAsync(request)));
    }

    [Fact]
    public async Task ASessionOfOneServer_MeansNothingToAnother_UnlessTheStoreIsShared()
    {
        var first = TestServer.Start(Visits);
        var separate = TestServer.Start(Visits);
        var shared = TestServer.Start(config =>
        {
            Visits(config);
            config.Sessions = first.Config.Sessions;
        });

        var cookie = $"Cookie: {SessionCookie(await first.SendRawAsync(Get("/visit")))}\r\n";

        Assert.Contains("visit 1", await separate.SendRawAsync(Get("/visit", cookie)));
        Assert.Contains("visit 2", await shared.SendRawAsync(Get("/visit", cookie)));
    }

    [Fact]
    public void AuthenticationSettings_AreReadFromJson_AndCredentialsAreNeverWritten()
    {
        var path = Path.Combine(Path.GetTempPath(), $"hsb-auth-{Guid.NewGuid():N}.json");
        try
        {
            var config = new Configuration();
            config.Authentication.EnableApiKey = true;
            config.Authentication.ApiKeyHeaderName = "X-Key";
            config.Credentials.AddApiKey("do-not-persist");
            config.SaveToJson(path);

            Assert.DoesNotContain("do-not-persist", File.ReadAllText(path));
            var loaded = Configuration.LoadFromJson(path);
            Assert.True(loaded.Authentication.EnableApiKey);
            Assert.Equal("X-Key", loaded.Authentication.ApiKeyHeaderName);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
