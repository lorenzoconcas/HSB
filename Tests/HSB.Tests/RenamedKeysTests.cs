using HSB.Constants.TLS;
using Xunit;

namespace HSB.Tests;

/// <summary>Configuration files written before 0.5 keep their meaning.</summary>
public sealed class RenamedKeysTests
{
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
