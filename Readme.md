# HSB

![HSB banner](banner.png)

[![.NET](https://img.shields.io/badge/.NET-net10.0-512BD4)](https://dotnet.microsoft.com/)
[![Version](https://img.shields.io/badge/version-1.0.0--beta.2-blue)](./VERSIONS.md)
[![NuGet](https://img.shields.io/nuget/vpre/HSB)](https://www.nuget.org/packages/HSB)
[![License](https://img.shields.io/badge/license-MPL--2.0-blue)](./LICENSE.md)

HSB, historically short for *HttpServerBoxed*, is an HTTP and WebSocket web/server framework written in C#. It started as a study project focused on understanding how a web server works, and has evolved into a lightweight framework for HTTP APIs, WebSocket communication, streaming, and embedded servers.

> **Status: 1.0.0-beta.2.** The public API is closed; until 1.0.0 a release can still correct it. For stable projects, pin a tagged release (see the repository's tags and GitHub Releases) and read [VERSIONS.md](./VERSIONS.md) before upgrading.

> **License:** [Mozilla Public License 2.0](./LICENSE.md). See [License, name and logo](#license-name-and-logo).

## Introduction

HSB currently provides:

| Area | Current support |
|------|-----------------|
| HTTP server | TCP sockets, routing, static files, embedded resources |
| Modern routing | Attribute-based controllers and minimal API/Express-style mappings |
| Controllers | `[Controller]`, `[Get]`, `[Post]`, `[Query]`, `[Route]`, route parameters, `Request` and `Response` injection |
| WebSocket | Modern endpoints via `Configuration.WebSocket(...)` and `[Ws]` inside controllers |
| Streaming | Chunked responses with `InitStream`, `AddStreamChunk`, `EndStream` |
| Security | Header/request limits, timeouts, anti-Slowloris hardening, CORS, IP filters, TLS |
| Middleware | `config.Use(...)` around every request, with access to the handler that will answer |
| TLS | `SslConfiguration`, `.p12`/`.pkcs12` certificates, TLS provided by .NET |
| OpenAPI | Document and Swagger page built from your routes, off until `config.OpenApi.Mode` turns it on |
| Runtime hardening | Optional middleware pipeline, security headers, request validation, rate limiting, stricter WebSocket admission controls |

## Philosophy

HSB aims to stay small, explicit, and close to the protocol. The framework does not hide the HTTP lifecycle: it exposes `Request`, `Response`, sockets, headers, cookies, sessions, TLS, and WebSocket directly.

The design focuses on three ways of building applications:

* **Attribute-based controllers** for APIs organized by functional area.
* **Minimal API style** with `config.Get(...)`, `config.Post(...)`, `config.Query(...)`, `config.WebSocket(...)` for small endpoints or prototypes.
* **Middleware** for cross-cutting logic around every request.

The old `Servlet` and `[Binding]` model has been removed: routes are now defined through controllers or direct mappings on `Configuration`.

## Installation

HSB is a [NuGet package](https://www.nuget.org/packages/HSB). While it is in beta, ask for pre-release versions:

```bash
dotnet add package HSB --prerelease
```

To work from the source, clone the repository and build the solution:

```bash
git clone https://github.com/lorenzoconcas/HSB.git
cd HSB
dotnet build HSB.sln
```

The core project is `HSB/HSB.csproj` and currently targets `net10.0`.

To get started quickly you can use:

* [`Examples/`](Examples/README.md): small programs, one feature each, and two complete applications
* `Examples/HelloWorld`
* `Examples/ControllerExample`
* `Examples/FileDrop`: session login, roles, streaming uploads and WebSocket updates
* `Experiments/StressTest`
* `Runner` to test many features together

## Quick Start

Minimal example using Express/minimal API-style mappings:

```csharp
using HSB;

Configuration config = new()
{
    Port = 8080
};

config.Get("/", (Request req, Response res) =>
{
    res.Send("Hello from HSB");
});

config.Get("/json", (Request req, Response res) =>
{
    res.Json(new
    {
        message = "ok",
        timestamp = DateTime.UtcNow
    });
});

new Server(config).Start();
```

Run:

```bash
dotnet run --project Examples/HelloWorld/HelloWorld.csproj
```

## Routing

HSB registers routes from two sources:

1. Direct mappings on `Configuration`, such as `config.Get(...)`.
2. Controllers marked with `[Controller]`.

The actual resolution order inside the server is:

```
Express/minimal mapping -> Controller -> static files/embedded resources -> 404
```

### Minimal API style

```csharp
config.Get("/health", (Request req, Response res) =>
{
    res.Json(new
    {
        status = "ok",
        uptime = Environment.TickCount64
    });
});

config.Post("/auth/login", (Request req, Response res) =>
{
    if (!req.Body.Contains("admin"))
    {
        res.Json(new { error = "invalid_credentials" }, 401);
        return;
    }

    res.Json(new
    {
        accessToken = Guid.NewGuid(),
        expiresIn = 3600
    });
});

config.Query("/search", (Request req, Response res) =>
{
    // QUERY is safe and idempotent like GET, but its query is carried in the body.
    res.Json(new { received = req.Body });
});
```

Helpers are available for `Get`, `Post`, `Put`, `Delete`, `Patch`, `Head`, `Options`, `Trace`, `Connect`, and `Query`.

`QUERY` follows [RFC 10008](https://www.rfc-editor.org/rfc/rfc10008.html). Clients must send a `Content-Type` header; HSB rejects a QUERY request without one as `400 Bad Request`. A resource can advertise its supported query formats with `res.SetHeader("Accept-Query", "application/json")`. Browser clients must include `QUERY` in the configured CORS methods because it requires preflight.

### Route parameters

Minimal routes and controllers accept `:name` route segments. Values are copied into `req.Parameters`.

```csharp
config.Get("/users/:id", (Request req, Response res) => res.Send(req.Parameters["id"]));
```

```csharp
[Controller("/users")]
public class UserController
{
    [Get("/:id")]
    private void GetById(Request req, Response res)
    {
        res.Json(new
        {
            id = req.Parameters["id"]
        });
    }
}
```

You can also request typed parameters through `[NamedParameter]`:

```csharp
using HSB.Routing;

[Controller("/users")]
public class UserController
{
    private Response res = null!;

    [Get("/:id")]
    private void GetById([NamedParameter("id", true)] int id)
    {
        res.Json(new { id });
    }
}
```

## Middleware

HSB supports a lightweight middleware pipeline for cross-cutting request logic:

```csharp
config.Use(async (ctx, next) =>
{
    Console.WriteLine(ctx.Request.Path);
    ctx.Response.SetHeader("X-Trace", "hsb");
    await next();
});
```

Middlewares execute in registration order and can short-circuit by not calling `next()`.

## Security hardening

The `Security` options group is fully opt-in:

```csharp
config.Security.Headers.Enabled = true;
config.Security.RateLimit.Enabled = true;
config.Security.RateLimit.PermitLimit = 240;
config.Security.RateLimit.BurstLimit = 300;
config.Security.Validation.Enabled = true;
config.Security.Validation.AllowedHosts = ["localhost", "127.0.0.1"];
```

* `Security.Headers` adds common response hardening headers.
* `Security.Validation` enforces request-level guards.
* `Security.RateLimit` enables per-IP token-bucket throttling with `Retry-After` and `X-RateLimit-*` headers.

## Controllers

Controllers are the recommended way to build HSB applications. A controller is a normal C# class marked with `[Controller("/base-path")]`; it does not need to inherit from anything.

```csharp
using HSB;
using HSB.Routing;

[Controller("/api")]
public class UserController
{
    [Get("/users")]
    public void GetUsers(Request req, Response res)
    {
        res.Send("ok");
    }

    [Post("/users")]
    private void CreateUser(Request req, Response res)
    {
        res.Json(new
        {
            created = true,
            body = req.Body
        });
    }
}
```

### Available attributes

| Attribute | Usage |
|-----------|-------|
| `[Controller("/path")]` | Declares the controller prefix |
| `[Get("/path")]` | HTTP GET route |
| `[Post("/path")]` | HTTP POST route |
| `[Put("/path")]` | HTTP PUT route |
| `[Delete("/path")]` | HTTP DELETE route |
| `[Patch("/path")]` | HTTP PATCH route |
| `[Head("/path")]` | HTTP HEAD route |
| `[Options("/path")]` | HTTP OPTIONS route |
| `[Query("/path")]` | HTTP QUERY route (safe and idempotent, with request content) |
| `[Route("/path", HttpMethod.X)]` | Route with explicit method |
| `[Ws("/path")]` | WebSocket endpoint inside the controller |

### Request and Response injection

HSB can inject `Request` and `Response`:

* as method parameters;
* as public, private, or protected controller fields;
* through fields when the method uses parameters annotated with `[NamedParameter]`.

```csharp
[Controller("/reports")]
public class ReportController
{
    private Response res = null!;

    [Get("/:year")]
    private void GetReport([NamedParameter("year", true)] int year)
    {
        res.Json(new { year });
    }
}
```

## WebSocket

The WebSocket model uses `WebSocketConnection`. Each connection exposes lifecycle hooks, text/binary sending, state, request context, and endpoint-level broadcasting.

### Controller style

```csharp
using HSB;
using HSB.Routing;
using HSB.Components.WebSockets;

[Controller("/realtime")]
public class ChatController
{
    [Ws("/chat")]
    public void Chat(WebSocketConnection socket)
    {
        socket.OnOpen(() =>
        {
            socket.Send("connected");
        });

        socket.OnMessage(msg =>
        {
            socket.Send(msg.Text);
        });

        socket.OnClose(() =>
        {
            Console.WriteLine("WebSocket closed");
        });
    }
}
```

The final route in this example is `/realtime/chat`.

### Minimal API style

```csharp
config.WebSocket("/ws", socket =>
{
    socket.OnMessage(msg =>
    {
        socket.Send(msg.Text);
    });
});
```

### Async support

```csharp
config.WebSocket("/events", async socket =>
{
    await Task.Yield();

    socket.OnOpen(async () =>
    {
        await socket.SendAsync("connected");
    });

    socket.OnMessage(async msg =>
    {
        await socket.SendAsync("received:" + msg.Text);
    });
});
```

### Lifecycle

| Hook | When it runs |
|------|--------------|
| `OnOpen` | After the HTTP 101 handshake and connection opening |
| `OnMessage` | For every received text/binary frame |
| `OnClose` | When the connection closes |
| `OnError` | When the runtime intercepts a connection error |

### Broadcast

```csharp
config.WebSocket("/chat", socket =>
{
    socket.OnMessage(msg =>
    {
        socket.BroadcastExceptSelf(msg.Text);
    });
});
```

`Broadcast(...)` sends to every connection on the same route; `BroadcastExceptSelf(...)` excludes the current connection.

## Streaming

HSB supports chunked HTTP responses through `Response`.

```csharp
using System.Text.Json;

config.Get("/stream", async (Request req, Response res) =>
{
    await res.InitStream("application/x-ndjson");

    for (int i = 0; i < 10; i++)
    {
        string payload = JsonSerializer.Serialize(new
        {
            type = "event",
            index = i,
            timestamp = DateTime.UtcNow
        });

        await res.AddStreamChunk(payload + "\n");
        await Task.Delay(250);
    }

    await res.AddStreamChunk(JsonSerializer.Serialize(new { type = "done" }) + "\n");
    await res.EndStream();
});
```

`application/x-ndjson` sends one JSON object per line without waiting for the entire processing to finish. The client can progressively read each chunk and update UI, logs, or dashboards in real time.

Use streaming for:

* lightweight server-side events;
* real-time logs;
* progressive exports;
* long-running jobs with incremental state;
* integrations consuming NDJSON.

## Request/Response lifecycle

1. The server accepts the TCP connection and sets timeouts.
2. Headers are read until `\r\n\r\n`, respecting size and count limits.
3. `Request` parses the request line, query string, headers, cookies, auth, session, body, and uploads.
4. The IP filter and your middleware can accept or reject the request.
5. The HTTP or WebSocket route is resolved.
6. `[RequireAuth]` is enforced before the handler.
7. The handler writes to `Response`.
8. The connection is closed or kept alive by the runtime when needed, such as for WebSocket or streaming.

`Response` includes helpers for:

* `Send(...)` for text and `SendRaw(...)` for bytes written as they are;
* `Json(...)` and `JsonText(...)`;
* `SendFile(...)`;
* `SendHtmlFile(...)` and `SendHtmlContent(...)`;
* `Redirect(...)`;
* `SendCode(...)`;
* `InitStream(...)`, `AddStreamChunk(...)`, `EndStream(...)`.

## Authentication

`[RequireAuth]` protects routes and `[Ws]` handlers with Bearer, Basic, API keys or your own validation.

Authentication example:

```csharp
using HSB.Auth;
using HSB.Routing;

var config = new Configuration();
config.Credentials.AddBearerToken("dev-token");   // identities belong to this server; tokens expire after 24 hours

[Controller("/admin")]
public class AdminController
{
    [Get("/stats")]
    [RequireAuth(AuthType.Bearer)]
    private void Stats(Response res)
    {
        res.Json(new { status = "protected" });
    }
}
```

## SSL/TLS

TLS configuration goes through `SslConfiguration`.

```csharp
using HSB;
using HSB.Constants.TLS;

SslConfiguration ssl = new("certificate.p12", "password")
{
    PortMode = SslPortMode.DualPort,
    SslPort = 8443,
    UpgradeUnsecureRequests = true
};

Configuration config = new()
{
    Port = 8080,
    Ssl = ssl
};

new Server(config).Start();
```

Features:

* `.p12` or `.pkcs12` certificates;
* dual-port HTTP/HTTPS or single-port mode;
* automatic redirect of insecure requests when `UpgradeUnsecureRequests` is enabled;
* TLS provided by .NET (`SslStream`);
* TLS 1.0 and TLS 1.1 are deprecated: using obsolete versions throws exceptions.

For local development you can use `UseDebugCertificate`, which creates/loads a temporary certificate if OpenSSL is available.

## Performance

`Experiments/StressTest` contains a stress test project with realistic endpoints: healthcheck, fake login, medium JSON, large payload, slow endpoint, NDJSON streaming, and WebSocket broadcast.

`./Scripts/benchmark.sh` runs a reproducible k6 benchmark against it and records the environment next to the result.
On an Apple M1 Pro, `GET /health` with 64 virtual users reaches about 64,000 requests/s (median latency 0.8 ms, p95 1.9 ms) and
`GET /users` about 37,000 requests/s, over persistent HTTP/1.1 connections.
See [Documentation/Benchmark.md](./Documentation/Benchmark.md) for method, raw results and caveats.

These numbers depend on machine, .NET runtime, operating system, socket configuration, payload and tooling. They are not a production throughput guarantee.

## Hardening

Recent refactors mainly strengthened the networking and parsing pipeline:

* socket receive/send timeouts;
* closing connections that do not complete headers in time;
* header size limits;
* request line length limits;
* maximum header count;
* more defensive parsing of request lines, query strings, headers, cookies, auth, and bodies;
* case-insensitive dictionaries for headers, parameters, and cookies;
* snapshots of global headers/cookies while building responses;
* locks/semaphores in WebSocket connections for handlers and frame sending;
* concurrent WebSocket connection management through `ConcurrentDictionary`;
* global and per-response CORS support;
* IP allowlist/banlist (`BlockMode`);
* optional HTTPS redirect.

Anti-Slowloris protection is based on timeouts, header limits, and requiring header completion before parsing.

## Real-world examples

### JSON API

```csharp
[Controller("/api")]
public class ApiController
{
    [Get("/status")]
    private void Status(Response res)
    {
        res.Json(new
        {
            status = "ok",
            version = typeof(Server).Assembly.GetName().Version?.ToString()
        });
    }
}
```

### Upload/form data

`Request` exposes body, parameters, cookies, authentication, and form/upload helpers. See `Examples/FormHandling` and `Runner/Servlets/FileUpload.cs` for complete examples.

### Static files

```csharp
Configuration config = new()
{
    Port = 8080,
    StaticFolderPath = "./www"
};
```

If a route is not resolved through mappings or controllers, HSB tries to serve static files from the configured folder.

### WebSocket chat

```csharp
config.WebSocket("/chat", socket =>
{
    socket.OnOpen(() => socket.Broadcast("new client connected"));
    socket.OnMessage(msg => socket.BroadcastExceptSelf(msg.Text));
    socket.OnClose(() => socket.Broadcast("client disconnected"));
});
```

## Project structure

| Path | Description |
|------|-------------|
| `HSB/` | Core library: server, request/response, routing, controllers, WebSocket, TLS, authentication |
| `Runner/` | Development application used to test HSB in action |
| `Examples/` | Small examples focused on specific APIs |
| `Experiments/` | Prototypes and stress tests for advanced features |
| `Documentation/` | Authored documentation ([index](./Documentation/README.md)); shipped plans and removed APIs live in `archive/` |
| `docs/` | Project web page and developer documentation, published with GitHub Pages |
| `Launcher/` | Tool for launching HSB projects through a dedicated entry point |
| `Bootstrapper/` | Utilities/templates to make HSB directly executable |
| `Template/` | Visual Studio template |
| `Tests/` | Tests and experimental assets |
| `Scripts/` | Benchmark and stress-test scripts, distribution helper |

## Removed APIs

`Servlet`, `[Binding]`, servlet-style routing and the class-based servlet WebSocket have been removed. Use controllers or direct mappings, and `config.WebSocket("/path", socket => { ... })` or `[Ws("/path")]` for WebSocket.

### Servlet -> Controller migration

1. Replace `[Binding("/path")]` with `[Controller("/path")]`.
2. Remove inheritance from `Servlet`.
3. Transform `GET()`, `POST()`, etc. into methods annotated with `[Get]`, `[Post]`, etc.
4. Receive `Request` and `Response` as parameters or fields.
5. Group related routes inside the same controller when they belong to the same functional area.
6. Replace the legacy WebSocket with `[Ws]` or `config.WebSocket`.

```csharp
[Controller("/legacy")]
public class ExampleController
{
    [Get("/")]
    private void Get(Response res)
    {
        res.Send("ok");
    }
}
```

## Why use HSB

HSB is suitable when you want:

* an embedded and controllable C# server;
* lightweight APIs without a full web stack;
* to experiment with low-level HTTP, sockets, TLS, or WebSocket;
* fast prototypes with modern routing;
* NDJSON streaming or WebSocket without heavy dependencies;
* an educational but structured framework.

For enterprise services with a complete ecosystem, managed hosting, standardized middleware, and long-term support, ASP.NET Core remains the primary choice.

## Roadmap

Done in 0.1.0: security review and hardening, automated test suite and CI on Linux/macOS/Windows, reproducible benchmarks,
HTTP/1.1 keep-alive, CORS preflight, OpenAPI conformance tests.

| Version | Goal |
|---------|------|
| 0.2 | Public API cleanup: internals hidden, consistent member names, generated API reference limited to the supported surface (done) |
| 0.3 | HTTP/2 (HPACK, multiplexed streams, flow control) over TLS with ALPN, plus cleartext h2c for testing (done, opt-in) |
| 0.4 | HTTP/3 over QUIC, using .NET's QUIC (done, opt-in; needs Linux with libmsquic or Windows) |
| 0.5 | API closing, 1.0 candidate: experimental TLS handler removed, sessions and authentication per server, streaming request bodies, stable controllers, final review of the public API (done) |
| 1.0 | Stable API surface with compatibility rules, documented target framework support; TLS provided by .NET |
| 2.0 | A TLS stack owned by the framework (TLS 1.3 and 1.2 with AEAD suites, ALPN, hybrid post-quantum key exchange), see the [TLS plan](./Documentation/Plan_TLS_ita.md) (Italian) |
| 2.1 | A QUIC implementation owned by the framework, built on that TLS stack, so HTTP/3 does not depend on .NET's QUIC |

## Resources

* [Project web page](https://lorenzoconcas.github.io/HSB/)
* [Developer documentation](https://lorenzoconcas.github.io/HSB/developers/) (guides, reference, recommendations, API reference)
* [Versions and migrations](./VERSIONS.md)
* [Compatibility rules](https://lorenzoconcas.github.io/HSB/developers/reference/compatibility.html)

## License, name and logo

HSB is released under the [Mozilla Public License 2.0](./LICENSE.md), Copyright (c) 2021-2026 Lorenzo Concas. In short
(the license is what counts):

* you can use HSB in any application, commercial and closed ones included: your own files stay yours;
* the files of HSB stay under the MPL, changed or not: whoever distributes them says where their source can be obtained;
* the copyright and license notices in the source files cannot be removed.

Releases up to 0.5.5 were published under the GNU GPL v3 and remain available under it.

**The name "HSB" and its logo are not covered by the license.** Forks are welcome, but must use a name and a logo of
their own and must not present themselves as HSB or as endorsed by it. Saying that a project is based on HSB, or works
with it, is fine.

Contributions are welcome: see [CONTRIBUTING.md](./CONTRIBUTING.md).
