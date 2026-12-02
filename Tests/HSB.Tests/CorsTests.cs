using Xunit;

namespace HSB.Tests;

public sealed class CorsTests
{
    private static readonly TestServer Restricted = TestServer.Start(config =>
    {
        config.GlobalCors = new Cors(["https://a.example", "https://b.example"], [], [], []);
        config.Get("/ping", (Request req, Response res) => res.Send("pong"));
    });

    private static readonly TestServer Wildcard = TestServer.Start(config =>
    {
        config.GlobalCors = new Cors(["*"], [], [], []);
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
}
