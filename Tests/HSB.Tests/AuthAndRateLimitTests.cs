using HSB.Components.Controller;
using HSB.Modules;
using Xunit;

namespace HSB.Tests;

[Controller("/secure")]
public class SecureTestController
{
    [Get("/data")]
    [RequireAuth(AuthType.Bearer)]
    public void Data(Response res) => res.Send("data-ok");

    [Get("/admin")]
    [RequireAuth(AuthType.Bearer, Roles = ["admin"])]
    public void Admin(Response res) => res.Send("admin-ok");
}

public sealed class AuthTests
{
    private const string UserToken = "tok-user-test";
    private const string AdminToken = "tok-admin-test";

    private static readonly TestServer Server = CreateServer();

    private static TestServer CreateServer()
    {
        AuthenticationSettings.Instance.EnableBearer = true;
        AuthenticationManager.Instance.AddBearerToken(UserToken, "user", ["reader"]);
        AuthenticationManager.Instance.AddBearerToken(AdminToken, "root", ["admin"]);
        return TestServer.Start(_ => { });
    }

    private static string Get(string path, string? token) =>
        $"GET {path} HTTP/1.1\r\nHost: x\r\n" + (token == null ? "" : $"Authorization: Bearer {token}\r\n") + "\r\n";

    [Fact]
    public async Task Protected_WithoutToken_Is401()
    {
        var response = await Server.SendRawAsync(Get("/secure/data", null));
        Assert.Equal(401, TestServer.StatusOf(response));
        Assert.DoesNotContain("data-ok", response);
    }

    [Fact]
    public async Task Protected_WithWrongToken_Is401()
    {
        var response = await Server.SendRawAsync(Get("/secure/data", "nope"));
        Assert.Equal(401, TestServer.StatusOf(response));
    }

    [Fact]
    public async Task Protected_WithValidToken_Is200()
    {
        var response = await Server.SendRawAsync(Get("/secure/data", UserToken));
        Assert.Equal(200, TestServer.StatusOf(response));
        Assert.Contains("data-ok", response);
    }

    [Fact]
    public async Task Role_Missing_Is403()
    {
        var response = await Server.SendRawAsync(Get("/secure/admin", UserToken));
        Assert.Equal(403, TestServer.StatusOf(response));
        Assert.DoesNotContain("admin-ok", response);
    }

    [Fact]
    public async Task Role_Present_Is200()
    {
        var response = await Server.SendRawAsync(Get("/secure/admin", AdminToken));
        Assert.Equal(200, TestServer.StatusOf(response));
    }
}

public sealed class RateLimitTests
{
    [Fact]
    public async Task ExceedingTheBurst_IsAnswered429()
    {
        var server = TestServer.Start(config =>
        {
            config.Security.RateLimit.Enabled = true;
            config.Security.RateLimit.PermitLimit = 3;
            config.Security.RateLimit.BurstLimit = 3;
            config.Security.RateLimit.RefillPeriodSeconds = 60;
            config.Get("/ping", (Request req, Response res) => res.Send("pong"));
        });

        var statuses = new List<int>();
        for (var i = 0; i < 8; i++)
        {
            statuses.Add(TestServer.StatusOf(await server.SendRawAsync("GET /ping HTTP/1.1\r\nHost: x\r\n\r\n")));
        }

        Assert.Equal(200, statuses[0]);
        Assert.Contains(429, statuses);
    }
}

public sealed class WebSocketAuthTests
{
    [Fact]
    public async Task WebSocketEndpoint_WithRequireAuth_RefusesAnonymousHandshake()
    {
        HSB.Modules.AuthenticationSettings.Instance.EnableBearer = true;
        var server = TestServer.Start(_ => { });

        using var ws = await RawWsClient.ConnectAsync(server.Port, path: "/wsc/secure");
        Assert.NotEqual(101, ws.HandshakeStatus);
    }

    [Fact]
    public async Task WebSocketEndpoint_WithRequireAuth_AcceptsValidToken()
    {
        HSB.Modules.AuthenticationSettings.Instance.EnableBearer = true;
        HSB.Modules.AuthenticationManager.Instance.AddBearerToken("ws-valid-token", "wsuser", ["reader"]);
        var server = TestServer.Start(_ => { });

        using var ws = await RawWsClient.ConnectAsync(server.Port, path: "/wsc/secure",
            extraHeaders: "Authorization: Bearer ws-valid-token\r\n");
        Assert.Equal(101, ws.HandshakeStatus);
    }
}
