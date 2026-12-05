// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB.Constants.TLS;
using Xunit;

namespace HSB.Tests;

/// <summary>Configuration files written before 0.5 keep their meaning.</summary>
public sealed class RenamedKeysTests
{
    [Theory]
    [InlineData("""{ "DefaultSessionExpirationTime": 36000000000 }""")]
    [InlineData("""{ "SessionLifetime": "01:00:00" }""")]
    public void TheSessionLifetime_IsReadInBothForms(string json) =>
        Assert.Equal(TimeSpan.FromHours(1), new Configuration(json).SessionLifetime);

    [Fact]
    public void TheLogSink_ReceivesMessages_AndMayFail()
    {
        var config = new Configuration {Log = {Verbose = false}};
        var seen = new List<(Constants.LogLevel, string)>();
        config.Log.Sink = (level, message) => seen.Add((level, message));
        config.Log.Warning("careful");
        config.Log.Sink = (_, _) => throw new InvalidOperationException("broken sink");
        config.Log.Error("still running");

        Assert.Equal([(Constants.LogLevel.Warning, "careful")], seen);
    }

    [Fact]
    public void ASavedConfiguration_CanBeLoadedAgain()
    {
        var path = Path.GetTempFileName();
        try
        {
            new Configuration {SessionLifetime = TimeSpan.FromHours(2), Log = {Sink = (_, _) => { }}}.SaveToJson(path);
            Assert.Equal(TimeSpan.FromHours(2), Configuration.LoadFromJson(path).SessionLifetime);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("Debug", "SslSettings", "GlobalCors", "WebSocketOptions")]
    [InlineData("Log", "Ssl", "Cors", "WebSockets")]
    public void OldAndNewKeys_AreRead(string log, string ssl, string cors, string webSockets)
    {
        var config = new Configuration($$"""
            {
              "{{log}}": { "verbose": false },
              "{{ssl}}": { "SslPort": 9443, "PortMode": 1 },
              "{{cors}}": { "AllowedOrigins": ["https://a.example"] },
              "{{webSockets}}": { "MaxConnectionsTotal": 7000 }
            }
            """);

        Assert.False(config.Log.Verbose);
        Assert.Equal(9443, config.Ssl.SslPort);
        Assert.Equal(SslPortMode.DualPort, config.Ssl.PortMode);
        Assert.NotNull(config.Cors);
        Assert.Equal(7000, config.WebSockets.MaxConnectionsTotal);
    }
}
