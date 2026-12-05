// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB.Constants;
using System.Reflection;
using System.Diagnostics;
using HSB;
using HSB.Components;
using HSB.Routing;
using HSB.Components.WebSockets;
using HSB.Constants.TLS;
using HSB.Auth;
using HSB.OpenApi;
using HSB.OpenApi.Attributes;
using HSB.OpenApi.Models;

namespace HSB.Tests.Samples;

public static class GuideSamples
{
    // ---- middleware ---------------------------------------------------------------------------------

    public static void MiddlewareTiming(Configuration config)
    {
        #region docs:middleware-timing
        config.Use(async (RequestContext ctx, MiddlewareNext next) =>
        {
            var started = Stopwatch.GetTimestamp();

            await next();   // the rest of the pipeline, handler included

            var ms = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            Console.WriteLine($"{ctx.Request.Method} {ctx.Request.Path} took {ms:0.0} ms");
        });
        #endregion
    }

    public static void MiddlewareShortCircuit(Configuration config, Func<bool> inMaintenance)
    {
        #region docs:middleware-short-circuit
        config.Use(async (RequestContext ctx, MiddlewareNext next) =>
        {
            if (inMaintenance())
            {
                ctx.Response.SetHeader("Retry-After", "120");
                ctx.Response.Send("Back soon", "text/plain", 503);
                return;                 // not calling next() stops the request here
            }

            await next();
        });
        #endregion
    }

    public static void MiddlewareItems(Configuration config)
    {
        #region docs:middleware-items
        config.Use(async (RequestContext ctx, MiddlewareNext next) =>
        {
            ctx.Request.SetItem("request-id", Guid.NewGuid().ToString("N"));   // per-request data
            await next();
        });

        config.Get("/whoami", (Request req, Response res) =>
        {
            req.TryGetItem<string>("request-id", out var id);
            res.Send($"request {id}");
        });
        #endregion
    }

    // ---- authentication -----------------------------------------------------------------------------

    public static void AuthenticationSetup(Configuration config)
    {
        #region docs:auth-setup
        config.Authentication.EnableBearer = true;
        config.Authentication.EnableApiKey = true;
        config.Authentication.ApiKeyHeaderName = "X-Api-Key";

        // identities: the token (or key, or user) maps to a name and roles; each server has its own
        config.Credentials.AddBearerToken("t0ken-ada", "ada", roles: ["admin"]);
        config.Credentials.AddBearerToken("t0ken-bob", "bob", roles: ["reader"]);
        config.Credentials.AddApiKey("key-for-service-x", "service-x", roles: ["reader"]);
        #endregion
    }

    public static void AuthenticationCustom(Configuration config)
    {
        #region docs:auth-custom
        config.Authentication.EnableCustom = true;
        config.Credentials.CustomContextValidator = request =>
        {
            // return null to refuse the request, or the identity of the caller
            if (!request.Headers.TryGetValue("X-Internal-Token", out var token) || token != "internal")
            {
                return null!;
            }

            return new AuthContext { Username = "internal-job", AuthType = AuthType.Custom, Roles = ["reader"] };
        };
        #endregion
    }

    public static void AuthenticationSession(Configuration config)
    {
        #region docs:login-setup
        config.Authentication.EnableCustom = true;
        config.Credentials.CustomContextValidator = request =>
        {
            // without a cookie there is no session to read, and no reason to create one
            if (!request.Cookies.ContainsKey("hsbst")) return null;

            var user = request.GetSession().GetAttribute<string>("user");
            return user == null ? null : new AuthContext { Username = user };
        };
        #endregion
    }

    public static void AuthenticationMinimalRoute(Configuration config)
    {
        #region docs:auth-minimal
        // an attribute on the lambda protects a minimal route
        config.Get("/me", [RequireAuth(AuthType.Bearer)] (Request req, Response res) =>
        {
            res.Json(new { user = req.GetAuthContext().Username });
        });
        #endregion
    }

    // ---- websocket (minimal) --------------------------------------------------------------------------

    public static void WebSocketMinimal(Configuration config)
    {
        #region docs:ws-minimal
        config.WebSocket("/echo", socket =>
        {
            socket.OnOpen(() => socket.Send("connected"));
            socket.OnMessage(message => socket.Send(message.IsText ? "echo: " + message.Text : "binary frame"));
            socket.OnClose(() => Console.WriteLine($"{socket.Id} left"));
        });
        #endregion
    }

    public static void WebSocketOrigins(Configuration config)
    {
        #region docs:ws-origins
        // browsers may only connect from these origins (a request without an Origin header, such as a native client, is fine)
        config.WebSockets.AllowedOrigins = ["https://app.example.com"];

        // protect each connection from floods and cap the number of sockets
        config.WebSockets.MaxMessagesPerSecond = 50;
        config.WebSockets.MaxConnectionsPerIp = 20;
        #endregion
    }

    // ---- streaming ----------------------------------------------------------------------------------------

    public static void Streaming(Configuration config)
    {
        #region docs:streaming-ndjson
        config.Get("/events", async (Request req, Response res) =>
        {
            await res.InitStream("application/x-ndjson");

            for (var i = 0; i < 5; i++)
            {
                await res.AddStreamChunk($"{{\"tick\":{i}}}\n");
                await Task.Delay(100);
            }

            await res.EndStream();      // always finish a stream, it sends the terminating chunk
        });
        #endregion
    }

    // ---- uploads ------------------------------------------------------------------------------------------

    public static void Upload(Configuration config)
    {
        #region docs:upload
        config.Upload.MaxFileSizeBytes = 20 * Configuration.MEGABYTE;
        config.Upload.TempPath = "./temp";

        config.Post("/upload", (Request req, Response res) =>
        {
            var form = req.GetMultiPartFormData();
            if (form is null)
            {
                res.Json(new { error = "multipart/form-data expected" }, 400);
                return;
            }

            var saved = new List<string>();
            foreach (var file in form.GetFiles())
            {
                file.SaveToDisk("./uploads");       // the client's file name is reduced to a safe one
                saved.Add(file.FileName);
            }

            res.Json(new { saved });
        });
        #endregion
    }

    // ---- static files -------------------------------------------------------------------------------------

    public static void StaticFiles(Configuration config)
    {
        #region docs:static-files
        config.StaticFolderPath = "./www";
        config.StaticCacheControl = "public, max-age=3600";   // optional: lets browsers reuse files without asking
        config.Compression.Enabled = true;                    // small text files are sent gzip/Brotli compressed
        #endregion
    }

    // ---- streamed bodies --------------------------------------------------------------------------------

    public static void StreamedUpload(Configuration config)
    {
        #region docs:stream-body
        config.Post("/backup", [StreamBody(MaxBytes = 5L * 1024 * 1024 * 1024)] [RequireAuth] async (Request req, Response res) =>
        {
            // [RequireAuth] has already run: nothing of the body was received for an anonymous caller
            await using var file = File.Create(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()));
            await req.BodyStream.CopyToAsync(file);      // the data goes to disk as it arrives
            res.Send($"{file.Length} bytes stored", statusCode: 201);
        });
        #endregion
    }

    // ---- sessions -----------------------------------------------------------------------------------------

    public static void Sessions(Configuration config)
    {
        #region docs:sessions
        config.Get("/visit", (Request req, Response res) =>
        {
            var session = req.GetSession();              // creates the session and its cookie on first use
            var visits = session.GetAttribute<int>("visits") + 1;
            session.SetAttribute("visits", visits);

            res.Send($"visit number {visits}");           // the cookie goes out with this response
        });
        #endregion
    }

    // ---- cors ---------------------------------------------------------------------------------------------

    public static void CorsPolicy(Configuration config)
    {
        #region docs:cors
        config.Cors = new Cors(
            origins: ["https://app.example.com"],
            methods: ["GET", "POST"],
            headers: ["Content-Type", "Authorization"],
            exposed: ["X-Total-Count"]);
        #endregion
    }

    // ---- security -----------------------------------------------------------------------------------------

    public static void SecurityHardening(Configuration config)
    {
        #region docs:security
        // already on: nosniff, X-Frame-Options, Referrer-Policy and request validation. Tighten them:
        config.Security.Headers.AddStrictTransportSecurityHeader = true;     // only if the whole site is HTTPS
        config.Security.Headers.AddPermissionsPolicyHeader = true;
        config.Security.Validation.AllowedHosts = ["api.example.com"];     // refuse any other Host header

        // opt in to per-IP throttling
        config.Security.RateLimit.Enabled = true;
        config.Security.RateLimit.PermitLimit = 120;       // requests per refill period...
        config.Security.RateLimit.BurstLimit = 200;        // ...with room for short bursts
        config.Security.RateLimit.RefillPeriodSeconds = 60;
        config.Security.RateLimit.AddResponseHeaders = true;

        // limits that bound memory and time per connection
        config.Http.MaxBodySizeBytes = 5 * Configuration.MEGABYTE;
        config.Http.MaxConcurrentConnections = 2000;
        #endregion
    }

    // ---- tls ------------------------------------------------------------------------------------------------

    public static void Tls(Configuration config)
    {
        #region docs:tls
        config.Ssl = new SslConfiguration("certificate.p12", "password")
        {
            PortMode = SslPortMode.DualPort,   // HTTP on Port, HTTPS on SslPort
            SslPort = 8443,
            UpgradeUnsecureRequests = true        // redirect plain HTTP requests to HTTPS
        };
        #endregion
    }

    // ---- openapi --------------------------------------------------------------------------------------------

    public static void OpenApiInfo(Configuration config)
    {
        #region docs:openapi-info
        config.OpenApi.Info = new Info("Orders API", "Create and query orders") { Version = "1.2.0" };
        config.OpenApi.Mode = Mode.Full;                  // Disabled (default) | SwaggerOnly | FileOnly | Full
        config.OpenApi.Path = "/docs";                    // Swagger page (default: /api)
        #endregion
    }

    // ---- testing -----------------------------------------------------------------------------------------

    public static async Task<string> TestingYourApplication()
    {
        #region docs:testing
        var port = FreePort();                                   // see below
        var config = new Configuration { Port = (ushort) port, HideBranding = true };
        config.Get("/ping", (Request req, Response res) => res.Send("pong"));

        using var server = new Server(config);                   // Dispose() stops it
        await server.StartAsync();                               // returns once the socket is listening

        using var http = new HttpClient();
        var body = await http.GetStringAsync($"http://127.0.0.1:{port}/ping");

        await server.StopAsync(TimeSpan.FromSeconds(2));         // lets requests in progress finish
        #endregion
        return body;
    }

    #region docs:testing-free-port
    private static int FreePort()
    {
        var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        probe.Start();
        var port = ((System.Net.IPEndPoint) probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }
    #endregion

    // ---- hosting ---------------------------------------------------------------------------------------------

    public static void StopOnSigterm(Configuration config)
    {
        #region docs:hosting-sigterm
        using var server = new Server(config);

        // Docker and systemd stop a service with SIGTERM; Ctrl+C sends SIGINT
        using var sigterm = System.Runtime.InteropServices.PosixSignalRegistration.Create(
            System.Runtime.InteropServices.PosixSignal.SIGTERM,
            context =>
            {
                context.Cancel = true;
                server.Stop(TimeSpan.FromSeconds(15));          // finish what is running, then Start() returns
            });

        server.Start();
        #endregion
    }

    public static void JsonOptions(Response res, object order)
    {
        #region docs:response-json-options
        res.Json(order, 200, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        #endregion
    }

    public static void LogSink(Configuration config, Action<string, string> write)
    {
        #region docs:log-sink
        config.Log.Verbose = false;                                     // nothing on the console
        config.Log.Sink = (level, message) => write(level.ToString(), message);
        #endregion
    }

    // ---- recipes ---------------------------------------------------------------------------------------------

    public static void RecipeErrorEnvelope(Configuration config, Action<Exception> log)
    {
        #region docs:recipe-errors
        // one place that turns any unhandled exception into a JSON error, with an id to find it in the logs
        config.Use(async (RequestContext ctx, MiddlewareNext next) =>
        {
            try
            {
                await next();
            }
            catch (Exception e)
            {
                var id = Guid.NewGuid().ToString("N")[..8];
                log(new InvalidOperationException($"error {id} on {ctx.Request.Path}", e));
                ctx.Response.Json(new { error = "internal_error", id }, 500);
            }
        });
        #endregion
    }

    public static void RecipeForwardedFor(Configuration config)
    {
        #region docs:recipe-forwarded
        var trustedProxies = new HashSet<string> { "127.0.0.1", "::1", "::ffff:127.0.0.1" };

        config.Use(async (RequestContext ctx, MiddlewareNext next) =>
        {
            var request = ctx.Request;
            var clientIp = request.ClientIp;

            // X-Forwarded-For is only meaningful when it comes from a proxy you run
            if (trustedProxies.Contains(clientIp) && request.Headers.TryGetValue("X-Forwarded-For", out var forwarded))
            {
                clientIp = forwarded.Split(',')[0].Trim();   // the first entry is the original client
            }

            request.SetItem("client-ip", clientIp);
            await next();
        });

        config.Get("/ip", (Request req, Response res) =>
        {
            req.TryGetItem<string>("client-ip", out var ip);
            res.Send(ip ?? req.ClientIp);
        });
        #endregion
    }

    public static WebSocketEndpoint RecipeProgressFeed(Configuration config)
    {
        #region docs:recipe-progress
        // every connected client receives what the job reports, from outside any connection
        var feed = config.WebSocket("/progress", socket => socket.OnOpen(() => socket.Send("subscribed")));

        config.Post("/jobs", (Request req, Response res) =>
        {
            _ = Task.Run(async () =>
            {
                for (var percent = 25; percent <= 100; percent += 25)
                {
                    await Task.Delay(50);
                    await feed.BroadcastAsync($"{{\"progress\":{percent}}}");
                }
            });

            res.Json(new { started = true }, 202);
        });
        #endregion
        return feed;
    }

    // ---- shutdown ---------------------------------------------------------------------------------------------

    public static void GracefulShutdown(Configuration config)
    {
        #region docs:shutdown
        using var server = new Server(config);

        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;                                   // do not kill the process, stop the server instead
            server.Stop(TimeSpan.FromSeconds(10));             // wait up to 10 s for requests in progress
        };

        server.Start();                                        // returns after Stop()
        #endregion
    }
}

public static class HandlerAwareSamples
{
    public static void Setup(Configuration config)
    {
        #region docs:middleware-handler
        config.Use(async (ctx, next) =>
        {
            // ctx.Handler is the method that is going to answer, or null when no route matches
            if (ctx.Handler?.GetCustomAttribute<InternalOnly>() != null && ctx.Request.ClientIp != "127.0.0.1")
            {
                ctx.Response.SendCode(403);          // next() is not called: the request stops here
                return;
            }

            await next();
        });

        config.Get("/internal/state", [InternalOnly] (Response res) => res.Send("ok"));
        #endregion
    }
}

#region docs:middleware-attribute
[AttributeUsage(AttributeTargets.Method)]
public sealed class InternalOnly : Attribute;
#endregion

#region docs:auth-controller
[Controller("/api/admin")]
public class AdminController
{
    [Get("/stats")]
    [RequireAuth(AuthType.Bearer | AuthType.ApiKey, Roles = ["admin"])]
    public void Stats(Request req, Response res)
    {
        var caller = req.GetAuthContext();          // who is calling, as registered with the AuthenticationManager
        res.Json(new { user = caller.Username, roles = caller.Roles });
    }

    [Get("/ping")]
    [RequireAuth(AuthType.Bearer)]                  // any valid bearer token, no role needed
    public void Ping(Request req, Response res) => res.Send("pong");
}
#endregion

#region docs:ws-controller
[Controller("/realtime")]
public class ChatController
{
    [Ws("/chat")]
    public void Chat(WebSocketConnection socket)
    {
        socket.OnMessage(message =>
        {
            // tell everyone else on this endpoint
            socket.BroadcastExceptSelf($"{socket.RemoteIp}: {message.Text}");
        });
    }
}
#endregion

#region docs:ws-auth
[Controller("/realtime")]
public class PrivateFeedController
{
    // [RequireAuth] is checked during the handshake: an anonymous client gets 401 instead of a socket
    [Ws("/private")]
    [RequireAuth(AuthType.Bearer)]
    public void Feed(WebSocketConnection socket) => socket.OnOpen(() => socket.Send("welcome"));
}
#endregion

#region docs:ws-outside
[Controller("/board")]
public class BoardController
{
    // nothing to do for each connection: it only listens
    [Ws("/changes")]
    public void Changes() { }

    [Post("/notes")]
    public async Task Add(Configuration config, Response res)
    {
        // ... save the note, then tell everyone who has /board/changes open
        res.SendCode(201);

        var listeners = config.GetWebSocketEndpoint("/board/changes")!;
        await listeners.BroadcastAsync("{\"type\":\"notes-changed\"}");
    }
}
#endregion

#region docs:openapi-attributes
[Controller("/api/orders")]
[ApiTag("Orders")]
public class OrdersController
{
    [Get("/:id")]
    [ApiSummary("Get one order")]
    [ApiDescription("Returns the order with the given identifier.")]
    [ApiResponse(200, "The order")]
    [ApiResponse(404, "No such order")]
    public void Get(Request req, Response res) => res.Json(new { id = req.Parameters["id"] });
}
#endregion

#region docs:recipe-download
[Controller("/files")]
public class DownloadsController
{
    // the folder is an example: tests point it at a temporary directory
    public static string ReportsFolder = "/var/reports";

    [Get("/reports/:name")]
    [RequireAuth(AuthType.Bearer, Roles = ["finance"])]
    public void Report(Request req, Response res)
    {
        var name = Path.GetFileName(req.Parameters["name"]);        // never use the raw value as a path
        var path = Path.Combine(ReportsFolder, name);
        if (!File.Exists(path)) { res.SendCode(HttpCodes.NOT_FOUND); return; }

        res.SendFile(path);                                          // ETag, Range and 304 come for free
    }
}
#endregion
