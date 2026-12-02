using System.Text;
using System.Text.Json;
using HSB.Components.WebSockets;
using HSB.Tests.Samples;
using Xunit;

namespace HSB.Tests;

/// <summary>Runs the guide samples of the developer documentation and checks the behaviour the pages promise.</summary>
public sealed class DocsGuideSamplesTests
{
    private static async Task<HttpReply> Send(TestServer server, string request)
    {
        using var client = await HttpTestClient.ConnectAsync(server.Port);
        await client.SendAsync(request);
        return (await client.ReadReplyAsync())!;
    }

    private static string Get(string path, string extra = "") => $"GET {path} HTTP/1.1\r\nHost: x\r\n{extra}\r\n";

    // ---- middleware --------------------------------------------------------------------------------

    [Fact]
    public async Task Middleware_Timing_Passes_Through_AndTheUntypedLambdaFormCompiles()
    {
        var server = TestServer.Start(config =>
        {
            GuideSamples.MiddlewareTiming(config);
            // the form shown in the README: no parameter types
            config.Use(async (ctx, next) =>
            {
                ctx.Response.SetHeader("X-Seen", "yes");
                await next();
            });
            config.Get("/ping", (Request req, Response res) => res.Send("pong"));
        });

        var reply = await Send(server, Get("/ping"));

        Assert.Equal("pong", reply.Body);
        Assert.Equal("yes", reply.Header("X-Seen"));
    }

    [Fact]
    public async Task Middleware_CanStopTheRequest()
    {
        var maintenance = true;
        var server = TestServer.Start(config =>
        {
            GuideSamples.MiddlewareShortCircuit(config, () => maintenance);
            config.Get("/ping", (Request req, Response res) => res.Send("pong"));
        });

        var stopped = await Send(server, Get("/ping"));
        maintenance = false;
        var passed = await Send(server, Get("/ping"));

        Assert.Equal(503, stopped.Status);
        Assert.Equal("120", stopped.Header("Retry-After"));
        Assert.Equal("pong", passed.Body);
    }

    [Fact]
    public async Task Middleware_CanPassDataToTheHandlerThroughItems()
    {
        var server = TestServer.Start(GuideSamples.MiddlewareItems);

        var reply = await Send(server, Get("/whoami"));

        Assert.Matches("^request [0-9a-f]{32}$", reply.Body);
    }

    // ---- modules ---------------------------------------------------------------------------------------

    [Fact]
    public async Task CustomModule_MustBeEnabled_ThenRejectsRequests()
    {
        var enabled = TestServer.Start(config =>
        {
            config.EnabledModules.Add(typeof(RejectBotsModule).FullName!);
            config.Get("/ping", (Request req, Response res) => res.Send("pong"));
        });
        var notEnabled = TestServer.Start(config => config.Get("/ping", (Request req, Response res) => res.Send("pong")));

        Assert.Equal(403, (await Send(enabled, Get("/ping", "User-Agent: BadBot/1.0\r\n"))).Status);
        Assert.Equal(200, (await Send(enabled, Get("/ping", "User-Agent: curl\r\n"))).Status);
        Assert.Equal(200, (await Send(notEnabled, Get("/ping", "User-Agent: BadBot/1.0\r\n"))).Status);
    }

    // ---- authentication ---------------------------------------------------------------------------------

    [Fact]
    public async Task Authentication_BearerApiKeyRolesAndIdentity()
    {
        GuideSamples.AuthenticationSetup();
        var server = TestServer.Start(_ => { });

        Assert.Equal(401, (await Send(server, Get("/api/admin/stats"))).Status);
        Assert.Equal(403, (await Send(server, Get("/api/admin/stats", "Authorization: Bearer t0ken-bob\r\n"))).Status);

        var admin = await Send(server, Get("/api/admin/stats", "Authorization: Bearer t0ken-ada\r\n"));
        Assert.Equal(200, admin.Status);
        var json = JsonDocument.Parse(admin.Body).RootElement;
        Assert.Equal("ada", json.GetProperty("user").GetString());
        Assert.Equal("admin", json.GetProperty("roles")[0].GetString());

        // the API key has the "reader" role only
        Assert.Equal(403, (await Send(server, Get("/api/admin/stats", "X-Api-Key: key-for-service-x\r\n"))).Status);

        // /ping needs a bearer token but no role
        Assert.Equal(200, (await Send(server, Get("/api/admin/ping", "Authorization: Bearer t0ken-bob\r\n"))).Status);
        Assert.Equal(401, (await Send(server, Get("/api/admin/ping", "Authorization: Bearer wrong\r\n"))).Status);
    }

    [Fact]
    public async Task Authentication_AttributeOnAMinimalRoute()
    {
        GuideSamples.AuthenticationSetup();
        var server = TestServer.Start(GuideSamples.AuthenticationMinimalRoute);

        Assert.Equal(401, (await Send(server, Get("/me"))).Status);
        var ok = await Send(server, Get("/me", "Authorization: Bearer t0ken-bob\r\n"));
        Assert.Equal(200, ok.Status);
        Assert.Equal("bob", JsonDocument.Parse(ok.Body).RootElement.GetProperty("user").GetString());
    }

    // ---- websockets ---------------------------------------------------------------------------------------

    [Fact]
    public async Task WebSocketMinimal_AnnouncesAndEchoes()
    {
        var server = TestServer.Start(GuideSamples.WebSocketMinimal);
        using var ws = await RawWsClient.ConnectAsync(server.Port, "/echo");

        Assert.Equal(101, ws.HandshakeStatus);
        Assert.Equal("connected", System.Text.Encoding.UTF8.GetString((await ws.ReadFrameAsync())!.GetPayload()));
        await ws.SendTextAsync("hi");
        Assert.Equal("echo: hi", System.Text.Encoding.UTF8.GetString((await ws.ReadFrameAsync())!.GetPayload()));
    }

    [Fact]
    public async Task WebSocketController_BroadcastsToTheOtherClients()
    {
        var server = TestServer.Start(_ => { });
        using var alice = await RawWsClient.ConnectAsync(server.Port, "/realtime/chat");
        using var bob = await RawWsClient.ConnectAsync(server.Port, "/realtime/chat");
        Assert.Equal(101, alice.HandshakeStatus);
        Assert.Equal(101, bob.HandshakeStatus);
        await Task.Delay(100);

        await alice.SendTextAsync("hello bob");

        var received = System.Text.Encoding.UTF8.GetString((await bob.ReadFrameAsync())!.GetPayload());
        Assert.EndsWith(": hello bob", received);
    }

    [Fact]
    public async Task WebSocketAuth_IsCheckedDuringTheHandshake()
    {
        GuideSamples.AuthenticationSetup();
        var server = TestServer.Start(_ => { });

        using var anonymous = await RawWsClient.ConnectAsync(server.Port, "/realtime/private");
        using var member = await RawWsClient.ConnectAsync(server.Port, "/realtime/private", "Authorization: Bearer t0ken-bob\r\n");

        Assert.Equal(401, anonymous.HandshakeStatus);
        Assert.Equal(101, member.HandshakeStatus);
        Assert.Equal("welcome", System.Text.Encoding.UTF8.GetString((await member.ReadFrameAsync())!.GetPayload()));
    }

    // ---- streaming and uploads -----------------------------------------------------------------------------

    [Fact]
    public async Task Streaming_SendsOneJsonObjectPerLine()
    {
        var server = TestServer.Start(GuideSamples.Streaming);

        var reply = await Send(server, Get("/events"));

        var lines = reply.Body.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(5, lines.Length);
        Assert.Equal(4, JsonDocument.Parse(lines[4]).RootElement.GetProperty("tick").GetInt32());
        Assert.Equal("application/x-ndjson", reply.Header("Content-Type"));
    }

    [Fact]
    public async Task Upload_SavesFilesUnderASafeName()
    {
        Directory.CreateDirectory("./uploads");
        Directory.CreateDirectory("./temp");
        var server = TestServer.Start(GuideSamples.Upload);
        var name = "docs-" + Guid.NewGuid().ToString("N") + ".txt";
        var body = $"--B\r\nContent-Disposition: form-data; name=\"file\"; filename=\"../../{name}\"\r\nContent-Type: text/plain\r\n\r\nhello upload\r\n--B--\r\n";

        var reply = await Send(server,
            $"POST /upload HTTP/1.1\r\nHost: x\r\nContent-Type: multipart/form-data; boundary=B\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\n\r\n{body}");

        Assert.Equal(200, reply.Status);
        var saved = Path.Combine("uploads", name);
        try
        {
            Assert.Equal("hello upload", File.ReadAllText(saved));
            Assert.False(File.Exists(Path.Combine("..", "..", name)));
        }
        finally
        {
            File.Delete(saved);
        }
    }

    // ---- sessions, cors, openapi ------------------------------------------------------------------------------

    [Fact]
    public async Task Sessions_CountVisitsAcrossRequestsThatSendTheCookie()
    {
        var server = TestServer.Start(GuideSamples.Sessions);

        var first = await Send(server, Get("/visit"));
        var cookie = System.Text.RegularExpressions.Regex.Match(first.Head, "hsbst=([0-9a-f]{32})").Value;
        var second = await Send(server, Get("/visit", $"Cookie: {cookie}\r\n"));
        var third = await Send(server, Get("/visit", $"Cookie: {cookie}\r\n"));
        var stranger = await Send(server, Get("/visit"));

        Assert.Equal("visit number 1", first.Body);
        Assert.Equal("visit number 2", second.Body);
        Assert.Equal("visit number 3", third.Body);
        Assert.Equal("visit number 1", stranger.Body);
    }

    [Fact]
    public async Task Cors_SampleAllowsOnlyTheListedOrigin()
    {
        var server = TestServer.Start(config =>
        {
            GuideSamples.CorsPolicy(config);
            config.Get("/ping", (Request req, Response res) => res.Send("pong"));
        });

        var allowed = await Send(server, Get("/ping", "Origin: https://app.example.com\r\n"));
        var refused = await Send(server, Get("/ping", "Origin: https://evil.example\r\n"));

        Assert.Equal("https://app.example.com", allowed.Header("Access-Control-Allow-Origin"));
        Assert.Equal("X-Total-Count", allowed.Header("Access-Control-Expose-Headers"));
        Assert.Equal(403, refused.Status);
    }

    [Fact]
    public async Task OpenApiAttributes_AppearInTheDocument()
    {
        var server = TestServer.Start(GuideSamples.OpenApiInfo);

        var reply = await Send(server, Get("/openapi.json"));

        using var doc = JsonDocument.Parse(reply.Body);
        Assert.Equal("Orders API", doc.RootElement.GetProperty("info").GetProperty("title").GetString());
        Assert.Equal("1.2.0", doc.RootElement.GetProperty("info").GetProperty("version").GetString());
        var operation = doc.RootElement.GetProperty("paths").GetProperty("/api/orders/{id}").GetProperty("get");
        Assert.Equal("Get one order", operation.GetProperty("summary").GetString());
        Assert.Equal("Orders", operation.GetProperty("tags")[0].GetString());
        var parameter = operation.GetProperty("parameters").EnumerateArray().Single(p => p.GetProperty("name").GetString() == "id");
        Assert.Equal("path", parameter.GetProperty("in").GetString());
        Assert.True(parameter.GetProperty("required").GetBoolean());
        Assert.Equal(200, (await Send(server, Get("/docs"))).Status); // the Swagger page moved to /docs
    }

    [Fact]
    public async Task Testing_Sample_StartsRequestsAndStops()
    {
        Assert.Equal("pong", await GuideSamples.TestingYourApplication());
    }

    [Fact]
    public async Task Recipe_ErrorEnvelope_TurnsExceptionsIntoJson()
    {
        var logged = new List<Exception>();
        var server = TestServer.Start(config =>
        {
            GuideSamples.RecipeErrorEnvelope(config, logged.Add);
            config.Get("/boom", (Request req, Response res) => ThrowNow());
            config.Get("/ok", (Request req, Response res) => res.Send("fine"));
        });

        var failed = await Send(server, Get("/boom"));
        var fine = await Send(server, Get("/ok"));

        Assert.Equal(500, failed.Status);
        var json = JsonDocument.Parse(failed.Body).RootElement;
        Assert.Equal("internal_error", json.GetProperty("error").GetString());
        Assert.Matches("^[0-9a-f]{8}$", json.GetProperty("id").GetString());
        Assert.DoesNotContain("secret", failed.Body);
        Assert.Single(logged);
        Assert.Equal("fine", fine.Body);

        static void ThrowNow() => throw new InvalidOperationException("secret detail");
    }

    [Fact]
    public async Task Recipe_ForwardedFor_IsTrustedOnlyFromTheProxy()
    {
        var server = TestServer.Start(GuideSamples.RecipeForwardedFor);

        // the test client connects from loopback, which the sample lists as a trusted proxy
        var viaProxy = await Send(server, Get("/ip", "X-Forwarded-For: 203.0.113.9, 10.0.0.1\r\n"));
        var direct = await Send(server, Get("/ip"));

        Assert.Equal("203.0.113.9", viaProxy.Body);
        Assert.Contains("127.0.0.1", direct.Body);
    }

    [Fact]
    public async Task Recipe_ProgressFeed_BroadcastsToConnectedClients()
    {
        var server = TestServer.Start(config => GuideSamples.RecipeProgressFeed(config));
        using var ws = await RawWsClient.ConnectAsync(server.Port, "/progress");
        Assert.Equal("subscribed", System.Text.Encoding.UTF8.GetString((await ws.ReadFrameAsync())!.GetPayload()));

        var started = await Send(server, "POST /jobs HTTP/1.1\r\nHost: x\r\nContent-Length: 0\r\n\r\n");

        Assert.Equal(202, started.Status);
        Assert.Equal("{\"progress\":25}", System.Text.Encoding.UTF8.GetString((await ws.ReadFrameAsync())!.GetPayload()));
    }

    [Fact]
    public async Task Recipe_Download_IsProtected_AndResumable()
    {
        var folder = Path.Combine(Path.GetTempPath(), "hsb-reports-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "q1.txt"), "0123456789");
        DownloadsController.ReportsFolder = folder;
        AuthenticationSettings_Setup();
        HSB.Modules.AuthenticationManager.Instance.AddBearerToken("t0ken-fin", "fin", roles: ["finance"]);
        var server = TestServer.Start(_ => { });
        try
        {
            Assert.Equal(401, (await Send(server, Get("/files/reports/q1.txt"))).Status);
            Assert.Equal(403, (await Send(server, Get("/files/reports/q1.txt", "Authorization: Bearer t0ken-ada\r\n"))).Status);

            var full = await Send(server, Get("/files/reports/q1.txt", "Authorization: Bearer t0ken-fin\r\n"));
            Assert.Equal("0123456789", full.Body);

            var part = await Send(server, Get("/files/reports/q1.txt", "Authorization: Bearer t0ken-fin\r\nRange: bytes=2-4\r\n"));
            Assert.Equal(206, part.Status);
            Assert.Equal("234", part.Body);

            Assert.Equal(400, (await Send(server, Get("/files/reports/..%2Fsecret.txt", "Authorization: Bearer t0ken-fin\r\n"))).Status);
        }
        finally
        {
            Directory.Delete(folder, true);
        }

    }

    private static void AuthenticationSettings_Setup() => GuideSamples.AuthenticationSetup();

    // ---- compile-only samples ---------------------------------------------------------------------------------

    [Fact]
    public void ConfigurationSamples_Apply()
    {
        var config = new Configuration();
        GuideSamples.WebSocketOrigins(config);
        GuideSamples.StaticFiles(config);
        GuideSamples.SecurityHardening(config);

        Assert.Equal(["https://app.example.com"], config.WebSocketOptions.AllowedOrigins);
        Assert.Equal("./www", config.StaticFolderPath);
        Assert.True(config.Security.RateLimit.Enabled);
        Assert.Equal(["api.example.com"], config.Security.Validation.AllowedHosts);
    }
}
