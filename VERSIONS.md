# HSB Versions
This file documents the evolution of the HSB framework. Recent versions are described in detail to support migrations and maintenance; historical versions are summarized from the information available in the repository, examples, and previous roadmap.
HSB is still pre-1.0: until a stable release, APIs may change. The "Breaking changes" and "Migration notes" sections should always be checked before upgrading.
## 1.0.0-beta.2
Safer defaults, and a response can no longer be kept open forever by a client that stops reading. The first version published on [NuGet](https://www.nuget.org/packages/HSB).

### Breaking changes
- `OpenApi.Mode` is `Disabled` by default (it was `Full`): no `/openapi.json`, no Swagger page at `/api` and no `openapi.json` file unless asked for.
- Bearer tokens expire 24 hours after they are registered (they never did).

### Migration notes
- To keep the API description, set `config.OpenApi.Mode = Mode.SwaggerOnly`, or `Mode.Full` to write the file too.
- For a token registered once at start-up, pass `lifetime: Timeout.InfiniteTimeSpan` to `AddBearerToken`, or set `config.Credentials.BearerTokenLifetime`.

### Security
- The write timeout only applied to blocking writes. A client that stopped reading a streamed response (`InitStream`/`AddStreamChunk`), or any HTTP/2 response, or that granted no HTTP/2 flow-control window, kept the handler and the connection forever. Such connections, or streams, are now dropped; HTTP/3 responses have the same limit.

### Added
- `Credentials.BearerTokenLifetime`, the `lifetime` parameter of `AddBearerToken` and `AuthContext.ExpiresAt`.
- `Http.WriteTimeoutSeconds` (30 s), used for writes instead of `Http.KeepAliveTimeoutSeconds`.
- A JSON configuration can set `OpenApi.Mode`, `Path` and `FilePath`.

## 1.0.0-beta.1
The first beta of 1.0: a new license, and the library ready to be packaged.

### Changed
- License: HSB moves from the GNU GPL v3 to the [Mozilla Public License 2.0](./LICENSE.md). Applications that use HSB no longer have to be released under the GPL; the files of HSB, changed or not, stay open. Earlier releases remain under the GPL v3. The name and the logo are not covered by the license (see the readme).
- The version is set in `HSB/HSB.csproj` (`Properties/AssemblyInfo.cs` is gone). The assembly version is `1.0.0.0`; the startup banner, the `Server` header and the footer of the built-in pages show `1.0.0-beta.1`.
- Release builds are deterministic and have symbols.

### Added
- NuGet package metadata (readme, icon, license, source link, symbol package) and a workflow that builds the package and publishes it only when asked. This version was not published on NuGet.

## 0.5.5
Correct HTTP dates, a documented example for every feature including the new FileDrop, and a refreshed BackofficeDemo.

### Breaking changes
- `Server.Start` and `Server.StartAsync` no longer take `openInBrowser`. It did not work: the address it handed to the system was malformed.

### Migration notes
- Replace `Start(true)` with `Start()` (and `StartAsync(true)` with `StartAsync()`). To open a page from your program, call `Process.Start(new ProcessStartInfo("http://localhost:8080/") { UseShellExecute = true })` after `StartAsync()`.

### Fixed
- The `Date` and default `Last-Modified` headers carried the local time of the machine labelled `GMT`; they are now UTC.
- Examples: `FormHandling` no longer puts the submitted text into the page without encoding it, and `AjaxRequest` serves only its `wwwroot` folder instead of the current one, source code included.
- `BackofficeDemo`: order statuses were sent as numbers, which broke the dashboard; the CSV export did not send the token; moving between pages multiplied the live notifications.

### Added
- The `FileDrop` example (session login, roles, streaming uploads, live updates over WebSocket) and a README for every example, with an index in `Examples/`.

### Changed
- `BackofficeDemo`: frontend dependencies updated (two security advisories closed, Tailwind CSS 4) and redesigned like the HSB site, with a light and a dark theme.

## 0.5.4
A security fix for WebSocket authentication, session renewal for logins, and the developer guide in Italian.

### Security
- `[RequireAuth]` on a handler given to `config.WebSocket(...)` was silently ignored: anyone could connect. It is now checked during the handshake, as on `[Ws]` methods.

### Added
- `Configuration.GetWebSocketEndpoint(path)` returns an endpoint, those of `[Ws]` controllers too, to send to its connections from outside them.
- `Request.RegenerateSession()` gives the session a new id, keeping its attributes (for logins), and `Request.DestroySession()` ends it and deletes the cookie (for logouts). The guide shows a complete login with a session.

### Changed
- New logo, and new built-in pages: the home page links the documentation, and error pages and the file list share its style. They carry an inline icon, unless `CustomServerName` is set. The library is about 240 KB smaller.
- The developer guide is also available in Italian, with a language switch in the header. The icons of the note and warning boxes are aligned with their titles and take their colour.

### Fixed
- The title of error pages read `#404`, and the pages had no viewport for phones.

## 0.5.3
Fixes for static pages: the charset they declare, and the methods they accept.

### Breaking changes
- Static files, embedded resources and `/` (when no route handles it) answered any method with their content, as if it were a `GET`. Methods other than `GET` and `HEAD` now get `405` with `Allow: GET, HEAD`.

### Fixed

- `/` served the static `index.html` declaring `charset=us-ascii` while sending UTF-8, which broke accented text in the page and in its scripts. It is now served like every other static file (as is, with validators, ranges and compression).
- `SendHtmlFile` always declares the UTF-8 it sends, and no longer answers `500` for files shorter than four bytes.
- `SendHtmlContent` writes the page in the encoding it declares.
- With no static folder configured, `/` could serve an `index.html` found at the root of the disk.

### Documentation
- Eleven new examples, each shown as minimal routes or as a controller, with one switch for the whole site; tests check that both versions behave the same.

## 0.5.2
The API page can be used to try a server: authorization and request bodies are described.

### Added
- The OpenAPI document describes the JSON body read through `[NamedParameter(body: true)]`, so Swagger UI offers it ready to fill in.
- The OpenAPI document describes `[RequireAuth]`: "Authorize" in Swagger UI offers the schemes the protected routes accept (Bearer, Basic, API key), with the allowed roles and the `401`/`403` answers.

### Fixed
- "Authorize" was shown with nothing in it; it now appears only when there is something to authorize.

## 0.5.1
The API page works again, and minimal routes accept parameters.

### Added
- Minimal routes accept `:name` segments, as controller routes do: `config.Get("/items/:id", ...)`.

### Breaking changes
- A minimal route with a segment starting with `:` used to match that text literally; the segment is now a parameter.

### Fixed
- Responses documented with `[ApiResponse]` produced references that could not be resolved ("Resolver error at responses.200.$ref"). A response with a type now describes its JSON body, lists included, and one without a type has only its description. Attributes on minimal routes are read too, and two classes with the same name no longer stop the server from starting.
- The API page (`/api`) showed "Unable to render this definition": it loaded a Swagger UI older than OpenAPI 3.2. It now loads 5.36.0, with integrity hashes.

## 0.5.0
The candidate for 1.0: the public API has been reviewed and closed. Upgrading from 0.4 needs changes, listed under "Breaking changes" and in the upgrading guide.
### Security
- A second response to the same request (two `Send` calls, or an exception after the response was sent) was written to the persistent connection and received by the client as the answer to its next request; behind a proxy that shares connections, possibly by another client. It is now dropped with a warning. A response whose content cannot be sent in full closes the connection. Versions 0.1.0 to 0.4.2 are affected.
- `Http.BodyReadTimeoutSeconds` and `Upload.TimeoutSeconds` never fired, because socket receive timeouts do not apply to asynchronous reads: a client that announced a body and then stayed silent kept its connection (and an upload slot) open indefinitely. Both are now enforced between reads, with `408`.
- Emptying `EnabledModules` (also from a JSON file) silently switched `[RequireAuth]` off, leaving protected routes open. Authentication is now a fixed step of the server.
### Added
- Compatibility rules for 1.0, and a test that keeps the list of the public API.
- `Response.JsonText`, and `config.Log.Sink` to connect another logging library.
- `RequestContext.Handler`: middleware can read the attributes of the handler that is going to answer; route parameters are already filled in.
- Controller registration can be chosen per server: `config.DiscoverControllers`, `config.AddController<T>()`, `[Controller(AutoDiscover = false)]`. Disposable controllers are disposed after the request; minimal handlers can take `Configuration` and `[NamedParameter]` values.
- Streaming request bodies: a route marked `[StreamBody]` (optionally with `MaxBytes`) reads from `Request.BodyStream` as the data arrives, after middleware and authentication have run, with a delayed `100 Continue`. It works on HTTP/1.1, HTTP/2 and HTTP/3: on the multiplexed protocols the client gets new flow-control credit only as the handler reads.
### Fixed
- Static files whose names contain spaces or non-ASCII characters were always answered `404`. A static folder that does not exist is now reported with a warning at start-up.
- File listing mode (`ListFiles`, `--listFiles`): every listing was followed by a stray `404` on the same connection, and the `..` link could point to the folder itself.
- HTTP/2: trailers sent by a client after the server had already answered closed the whole connection.
- HTTP/3: two control or QPACK streams arriving together could both be accepted instead of closing the connection.
- Creating the debug certificate could hang forever: the output of `openssl` was redirected but never read, so once it filled the pipe (a few KB, easily reached on Windows) neither side went on.
- Controllers: `[NamedParameter]` together with a `Request` or `Response` parameter always answered `500`, as did a missing optional value, a value that did not parse (now `400`) and every `body: true` parameter. Decimal values depended on the culture of the machine.
- Controllers: `[Controller(..., enabled: false)]` was served anyway; a method with two route attributes stopped the server; a controller under `/` or with a route not starting with `/` was not reachable; two controllers sharing a prefix could hide each other; a prefix matched in the middle of a segment.
- Several servers starting at once with `UseDebugCertificate` could fail while one was creating the certificate another was reading.
### Breaking changes
- The file listing mode behaves like `python -m http.server`: a folder with `index.html` or `index.htm` serves it, folders are redirected to their trailing slash, entries are sorted and registered routes now come first (before, the mode replaced them).
- `SslConfiguration.PortMode` is a property; `Configuration.WebSocketRouteAdded` is no longer public.
- Requests and sessions: `Request.Url` is removed (use `Path`); `Headers` and `Parameters` are read-only; `GetBasicAuthInformation` returns a named tuple; OAuth 1.0 parsing is removed; `Session.ExpirationTime` is `ExpiresAt`; `DefaultSessionExpirationTime` is `SessionLifetime`; `SessionManager.CreateSession(uuid, data)` is removed; `Server.GetConfiguration()` is the `Configuration` property.
- Responses: `Json(object, status, options)` is the one way to serialize and `JsonText` sends ready JSON (`Json(string)` is now a compile error); removed `SendJson`, `Send(int)`, `E400`, `E401`, `E404`, `E500`, `SendObject`; `Send(byte[])` is `SendRaw`.
- Renamed: attribute classes end in `Attribute`; `HSB.Components.Controller` and `HSB.Components.Attributes` are `HSB.Routing`; `HSB.OpenApi.models` is `HSB.OpenApi.Models`; `Debugger`/`config.Debug` are `Logger`/`config.Log` with `Error`, `Warning`, `Info`, `Debug`; `SslSettings`, `GlobalCors`, `OpenApiSettings`, `WebSocketOptions` (properties of `Configuration`) are `Ssl`, `Cors`, `OpenApi`, `WebSockets`; enum names follow .NET conventions (`SslPortMode.DualPort`, `BlockMode.AllowList`, `TlsVersion.Tls12`, `HttpProtocol.Http11`, `CookiePriority.Low`); public fields became properties. Old JSON keys are still read.
- No longer public: the `FromJson` methods of the option classes (load JSON with `Configuration`); `Request.Dispose` (no more `IDisposable`), `ValidRequest`, `IsValidRequest`, `InvalidStatusCode`, `InvalidReason`, `FullPrint`, `DumpRequest`, `DumpBody`, `GetRawRequestText`, `RawHeaders`; `Terminal`, `BgColor`, `FgColor`; `SslConfiguration.TryLoadDebugCertificate`, `GetCertificate`, `IsDebugModeEnabled`; the shared objects of `Configuration`; the constructors of `FormPart`, `FilePart`, `Form`, `MultiPartFormData` and `FormPart.Build`. The `HSB.Exceptions` namespace is gone: standard exceptions are thrown.
- Modules are removed (`[Module]`, `[ModuleInvokeMethod]`, `ModuleType`, `ModuleExitCode`, `ModuleInfo`, `EnabledModules`): use middleware. The IP filter, authentication, OpenAPI and file listing are built-in steps. The `HSB.Modules` namespace is now `HSB.Auth`.
- Removed: `Configuration.MaxConnections`, `RequestMaxSize` (the JSON key is still read; use `Http.MaxBodySizeBytes`), `EmbeddedPaths`, the positional `Configuration` constructor, `HideBrandingOnStartup`, `GetRawArguments` (use `ListFiles`), `AddExpressMapping`, `Debugger.Port`, `Debugger.Address`, `Debugger.UseDebugCertificate`, `InvalidConfigurationParameterException`.
- Start-up errors are exceptions: `new Server` and `Server.Start` no longer end the process or just log them.
- Controllers and handlers are checked when registered: unsupported parameter types, `async void`, return values, static route methods, a missing public constructor and duplicate controller routes now throw at start-up.
- Routing: literal routes win over `:name` routes, a trailing slash never matters, route values are percent-decoded (except `%2F`), and `[RequireAuth]` runs before parameters are read. `RequestParameterAttribute` was removed; the fields of the route attributes became properties.
- Sessions and authentication belong to a server instead of the process. Replace `AuthenticationSettings.Instance` with `config.Authentication`, `AuthenticationManager.Instance` with `config.Credentials` (or `req.Credentials` inside a handler) and `SessionManager.GetInstance()` with `config.Sessions` (or `req.Sessions`). Two servers share them only if you assign the same object to both. `config.Authentication` can now be set in the JSON configuration; credentials are never written to it.
- The experimental TLS handler was removed, with `SslConfiguration.SslHandler`, `SslConfiguration.AllowExperimentalHsbTls`, the `SslHandler` enum and `NonHttpRequestException`. Delete those assignments: TLS is provided by .NET. The same keys in a JSON configuration are ignored. A TLS stack owned by the framework is planned for 2.0.

## 0.4.2
Current version indicated in `HSB/Properties/AssemblyInfo.cs`.
### Security
- With the native TLS handler, a connection whose TLS handshake failed was not closed: the server went on reading the same socket **in cleartext** and served the requests it found there, which handlers saw as TLS requests. A client could therefore bypass the TLS requirements of the HTTPS port (protocol versions and, by the same path, a required client certificate). The connection is now closed. Upgrade if you terminate TLS in HSB.
### Fixed
- HTTP/3 on macOS with Homebrew `libmsquic`: every handshake failed because the certificate key was not exportable. On macOS clients must connect by host name (SNI), not by IP address.
### Documentation
- Post-quantum support by platform (TLS guide), HTTP/3 on macOS, new roadmap (0.5 closes the API, own TLS in 2.0, own QUIC in 2.1) and the TLS stack plan.

## 0.4.1
Previous version (tag `v0.4.1`).
### Fixed
- Test suite only (no change to the library): the HTTP/3 protocol tests accept the socket error Windows reports instead of the QUIC error code when the server closes a connection, and the connection-cap test waits for the connections to be registered instead of using a fixed delay.

## 0.4.0
Previous version (tag `v0.4.0`).
### Added
- **HTTP/3** (RFC 9114) over QUIC, opt-in with `HttpVersions.Http3`: the server listens on the HTTPS port over UDP (`server.Http3Port` tells which). It needs TLS and QUIC support in .NET: Linux with `libmsquic`, Windows 11 / Server 2022 or later. macOS is not supported by .NET; on a platform without QUIC the server logs a warning and runs without HTTP/3.
- QPACK header compression (RFC 9204) with the static table and no dynamic table (capacity announced as 0), reusing the Huffman coder of HPACK.
- `Alt-Svc` advertisement on HTTP/1.1 and HTTP/2 responses over TLS so browsers switch to HTTP/3 (`config.Http.Http3.AdvertiseAltSvc`, `AltSvcMaxAgeSeconds`).
- `config.Http.Http3` (`Http3Options`): concurrent streams, idle timeout, and the limit on aborted requests that disconnects Rapid Reset style clients with `H3_EXCESSIVE_LOAD`.
- Protocol protections: control-stream and critical-stream rules, frame placement rules, request validation shared with HTTP/2 (pseudo-headers, connection-specific headers, content-length), body size limit with `413`, bounded buffering per connection.
- Developer guide page "HTTP/3".
- Development on Linux from a Mac: `Scripts/Dockerfile.linux-quic` and `Scripts/test-linux.sh` run the tests in a container with libmsquic. The CI installs libmsquic on Ubuntu; the HTTP/3 tests are skipped on platforms without QUIC.
### Changed
- Internal: the HTTP/1-to-multiplexed response translation is shared by HTTP/2 and HTTP/3 (`StreamResponseTransport`).
- `Request.GetSocket()` throws `NotSupportedException` for HTTP/2 and HTTP/3 requests (they do not have a socket of their own). WebSockets are unaffected (HTTP/1.1).
### Known limitations
- HTTP/3 is off by default; enable it with `config.Http.Versions`.
- Same as HTTP/2: request bodies are buffered completely before the handler runs; no WebSocket over HTTP/3; no server push, priorities, `CONNECT`, 0-RTT or QPACK dynamic table.
- QUIC itself comes from .NET (msquic): a framework-owned QUIC stack is planned for 1.1.

## 0.3.1
Previous version (tag `v0.3.1`).
### Fixed
- HTTP/2: when a connection is closed because of a protocol error or abuse, the `GOAWAY` frame could be lost (TCP answered with a reset because unread data was still pending). The server now stops sending and discards incoming data for a short, bounded time before closing, so the peer receives the error code.

## 0.3.0
Previous version (tag `v0.3.0`).
### Added
- `config.Http.Versions` (`HttpVersions`, JSON key `versions`): the protocol versions the server speaks. `Http11` is the default; add `Http2` to enable HTTP/2. HTTP/1.1 cannot be disabled.
- HPACK (RFC 7541) header compression codec, internal for now: decoder with dynamic table, size limits and strict Huffman padding, and an encoder that never indexes secrets. Verified against all the RFC appendix C examples.
- **HTTP/2** (RFC 9113), opt-in with `config.Http.Versions = HttpVersions.Http11 | HttpVersions.Http2`: ALPN negotiation over TLS (native handler), cleartext "prior knowledge" with `config.Http.AllowCleartextHttp2`, stream multiplexing, HPACK, flow control in both directions, trailers, HEAD, streaming responses and cancellation by the client. Requests are bridged to the existing pipeline, so limits, routing, middleware, compression, ranges and static files behave as over HTTP/1.1. Request bodies are buffered completely before the handler runs; WebSocket stays on HTTP/1.1.
- `config.Http.Http2` (`Http2Options`): concurrency, flow-control windows, frame and header-block sizes, and the abuse limits (Rapid Reset, control-frame floods, CONTINUATION flood) that close a connection with `GOAWAY ENHANCE_YOUR_CALM`.
- Developer guide page "HTTP/2".
### Changed
- Internal: `Response` no longer talks to the socket or the TLS stream; it writes through an `IResponseTransport`. This is the groundwork for HTTP/2, where several responses share one connection. No behaviour change (the 338 existing tests pass unchanged; the benchmark stays within noise of 0.2.0).
### Fixed
- With the listening address set to "any", the HTTPS listener of a `DUAL_PORT` server accepted IPv6 clients only (IPv4 connections to the HTTPS port were refused); it is now dual-stack like the HTTP listener.
### Known limitations
- HTTP/2 is off by default; enable it with `config.Http.Versions`.
- Request bodies over HTTP/2 are buffered completely before the handler runs (bounded by `MaxBodySizeBytes` for the connection). Streaming a request body to the handler as it arrives is not available on HTTP/2.
- WebSocket upgrades are HTTP/1.1 only (RFC 8441 is not implemented). Server push, priorities and `CONNECT` are not supported.
- The experimental HSB TLS handler has no ALPN, so it serves HTTP/1.1 only.

## 0.2.0
Previous version (tag `v0.2.0`).
### Focus
- The public API is now what an application is meant to use: 63 internal types stopped being public (146 public types became 83), members got consistent names and the generated API reference lists only what you can rely on. This is the release that lets 1.0 freeze the API. The custom TLS stack moved to the end of the roadmap, right before 1.0.
### Breaking changes
- **Types that are no longer public:** `Utils.*` (including `PathUtils`, `ResourceUtils`, `ClassUtils`...), `Constants.TLS.Manual.*` (`Tls12Handler`, `TlsCrypto`...), `TlsConnection`, `Constants.WebSocket.*`, `MimeTypeUtils`, `ServerErrors`, `DefaultPages.*`, the built-in modules (`Authentication`, `Filter`, `FileLister`, `OpenApi`), `InternalModule`, `ModuleManager`, `Frame`, `Message`, `WebSocketRouter`, the route tables (`Map`, `ExpressMap`, `RoutableMethod`, `RoutableMethodType`), `HttpUtils`, `OpenApiBuilder` and the OpenAPI model classes other than `Info`, `Contact` and `License`. The `Request` and `Response` constructors, `Configuration.GetDetectedRoutes` / `SetRoutes` / `WebSocketRouter` / `ExpressRouteAdded` and `Server.GetRoutes()` are internal too. If you used one of them, tell us what for: the supported way will be added to the public API.
- **`Cookie`** members are properties with standard names: `name` -> `Name`, `value` -> `Value`, `expiration` -> `Expires`, `path` -> `Path`, `priority` -> `Priority`, `secure` -> `Secure`, `HttpOnly` stays, `sameSite` -> `SameSitePolicy`. `ToString()` now throws `ArgumentException` for a name or value that could add attributes or lines (`;`, control characters, spaces in the name).
- **`Debugger`** (`config.Debug`) members are properties: `enabled` -> `Enabled`, `verbose` -> `Verbose`, `port` -> `Port`, `address` -> `Address`, `logPath` -> `LogPath`, `logLevel` -> `LogLevel`. Its JSON keys are optional and case-insensitive.
- `Configuration`, `SslConfiguration`, `FormPart` and `Request` (`IsTls`, `IsValidRequest`, `ValidRequest`) expose properties instead of public fields (source compatible, binary incompatible). `Request.IsValidRequest` and `ValidRequest` can no longer be assigned by user code.
- `Server.Main()` (a message for someone who ran the library as a program) and the commented-out `jwt.cs` were removed.
- First-party applications of this repository (`Runner`, `Bootstrapper`, `Experiments/WebSockets`) see library internals through `InternalsVisibleTo`; this is not part of the API.
### Changed
- The experimental TLS handler stays opt-in and unfinished; finishing it is now the last item before 1.0 (the planned order is 0.3 HTTP/2, 0.4 HTTP/3, then the TLS stack).
### Known limitations
- `AuthenticationSettings.Instance`, `AuthenticationManager.Instance` and `SessionManager.GetInstance()` are still process-wide, so several servers in one process share them.
## 0.1.2
Previous version (tag `v0.1.2`).
### Focus
- HTTP edge cases (HEAD, 100-continue, conditional requests, ranges, compression), the developer documentation site, and a round of fixes found while documenting.
### Added
- **Developer documentation** at <https://lorenzoconcas.github.io/HSB/developers/>: guides, a configuration reference generated from the code, HTTP behaviour, recommendations and an API reference generated from the XML documentation. Sources are in `docs-src/developers`, `Tools/DocsBuilder` generates `docs/developers`; the code in the pages is compiled and tested (`Tests/HSB.Tests/Samples`). `SECURITY.md` describes how to report vulnerabilities.
- `Request.Cookies` (the cookies the client sent) and `Form.Keys` / `Form.TryGet`.
- **HEAD**: a HEAD request without its own route is served by the GET route, with the GET headers (including `Content-Length`) and no body; the connection stays open. An explicit `config.Head(...)` route wins.
- **`Expect: 100-continue`**: the server sends `100 Continue` before the body is read (after the size limit check); any other expectation gets `417`.
- **Static files**: `ETag` and `Last-Modified` from the file, `If-None-Match`/`If-Modified-Since` answered with `304`, single byte ranges answered with `206` (`If-Range` supported, `416` with `Content-Range: bytes */N` when unsatisfiable), `Accept-Ranges: bytes`, and an optional `Configuration.StaticCacheControl`. This applies to every `Response.SendFile(path)`.
- **Response compression** (gzip and Brotli), opt-in through `Configuration.Compression` (`Enabled`, `MinSizeBytes`, `MimeTypes`, `Level`, `MaxStaticFileBytes`, JSON key `compression`). Negotiated with `Accept-Encoding` q-values; adds `Vary: Accept-Encoding` and a separate ETag per coding for static files. Streams, ranges and already encoded content are never compressed. See the BREACH note in the documentation before enabling it for pages that mix secrets and user input.
### Fixed
- `Configuration.SaveToJson` wrote a file that `LoadFromJson` could not read, and a parse error ended the process. JSON keys are now optional (a file lists only what it changes) and case-insensitive, `maxBodySize` and `MaxBodySizeBytes` style names both work, and a bad file throws `InvalidDataException` naming the property. A configuration loaded from JSON no longer gets an allow-everything CORS policy unless CORS keys are present.
- `config.Use(async (ctx, next) => ...)` (the form shown in the README) did not compile because two overloads matched.
- `Form` threw on a field without a value, truncated values containing `=` and did not percent-decode; cookie values containing `=` (base64) were truncated.
- CORS compared header names case-sensitively, but browsers send them in lower case, so preflights failed for configured `Content-Type`.
- OpenAPI wrote route parameters as `:id`; they are now `{id}` and declared as required path parameters.
- `BlockMode`, `IpAutoblock`, `CustomServerName`, `PublicUrl`, `ServeEmbeddedResource`, `EmbeddedResourcePrefix` and `DefaultSessionExpirationTime` could only be set from a JSON file; they are now ordinary settable members.
- Registering two methods on the same path (for example `config.Get("/users")` and `config.Post("/users")`) made the `Server` constructor throw while building the OpenAPI document; the operations are now merged into one path item.
- `304 Not Modified` was treated as a redirect and failed with a missing `Location`; only 301/302/303/307/308 need one.
- Status lines used the placeholder reason phrase `Status` for most codes (206, 416, 417, 505, ...); all registered codes now have their standard phrase.
## 0.1.1
Previous version (tag `v0.1.1`).
### Focus
- Server lifecycle (start/stop/drain) and a 10x throughput gain from creating sessions on demand.
### Added
- **Server lifecycle:** `Server.StartAsync()` (returns once the sockets are listening, throws on bind errors), `Stop()`/`StopAsync(drainTimeout)` and `Dispose()`. Stopping closes the listeners, closes idle persistent connections and WebSockets at once, lets requests in progress finish (their responses say `Connection: close`) and force-closes what is left after the drain timeout (default 10 s). `IsRunning` and `OpenConnections` are available for monitoring. `Start()` still blocks, now until the server is stopped; a stopped server cannot be restarted.
### Changed
- **Sessions are created on demand.** Every request without a session cookie used to create a stored session and a `Set-Cookie`; now the session is created by the first call to `Request.GetSession()` (call it before the response is sent), so API traffic costs nothing. A full session store no longer rescans itself for every new visitor. Together with keep-alive this took `/health` from about 2,400 to about 64,000 requests/s in the reproducible benchmark.
- A WebSocket closed by the server is dropped after a 1 s grace period if the peer does not answer the Close frame.
### Fixed
- The accept loop survives transient accept errors (for example running out of file descriptors) instead of ending silently.
- A full session store no longer rescans itself for every new visitor.
### Breaking changes
- `Request.GetSession()` creates the session (and its cookie) on first use: call it before the response is sent, otherwise the cookie cannot be added.
## 0.1.0
Previous version (tag `v0.1.0`).
### Focus
- First release after the 0.1.0-alpha security review: HTTP/1.1 keep-alive, CORS preflight, reproducible benchmarks, the large source files split by responsibility, and the remaining [MEDIUM]/[LOW] items.
### Breaking changes (since 0.1.0-alpha)
- Connections are persistent by default: clients and proxies must honour `Connection: close`; set `Http.EnableKeepAlive = false` for the old behaviour.
- Code that writes raw bytes with `Response.Send(byte[])` still works but closes the connection afterwards; use the framed senders (`Send`, `SendFile`, `SendJson`, ...) to keep it open.
### Migration notes
- Upgrading from 0.0.22: read the "Breaking changes" of 0.1.0-alpha below as well (secure defaults, WebSocket same-origin policy, stricter request parsing).
### Added
- **HTTP/1.1 keep-alive** (persistent connections), enabled by default: several requests are served on one connection, pipelined requests are answered in order, and `Http.EnableKeepAlive`, `Http.MaxRequestsPerConnection` (default 1000) and `Http.KeepAliveTimeoutSeconds` (idle time between requests) control it. HEAD requests, WebSocket upgrades, errors and raw `Response.Send(byte[])` close the connection. Benchmark on `/health`: about 2,400 -> 6,400 requests/s with no failed requests.
- CORS preflight: `OPTIONS` requests with `Origin` and `Access-Control-Request-Method` are answered with `204`, `Access-Control-Allow-Methods`/`-Headers` and `Access-Control-Max-Age`; configured `ExposedHeaders` are sent as `Access-Control-Expose-Headers`.
- `Scripts/benchmark.sh`: reproducible k6 benchmark that stores the environment next to the result in `Documentation/benchmarks/`; `Documentation/Benchmark.md` replaces the old unreproducible throughput claim with a measured figure and its limits.
- OpenAPI tests, `Documentation/README.md` (index) and `Experiments/README.md`.
### Changed
- `Server`, `Request` and `Response` are split into partial classes by responsibility (no behavior change); `Server.cs` went from 1740 to about 410 lines.
- The OpenAPI document always contains a valid `info` object (default title and version `1.0.0`); generated `openapi.json` files are no longer tracked.
- Request heads are always decoded as UTF-8 (the reader had already validated them), and error pages show the HSB version only when the debugger is enabled.
- Shipped plans, the old 0.0.19 benchmark notes and the removed Servlet documentation moved to `Documentation/archive/`; `tag-build.yml` runs the tests before uploading artifacts.
### Fixed
- Redirects now declare `Content-Length: 0`, `204` responses no longer carry a `Content-Length`, and `SendObject` with a `byte[]` (embedded resources) sends a proper status line and headers instead of raw bytes.
- `SendCode`/`Redirect` no longer append two stray bytes after the headers of an empty response.
- Basic authentication takes the same time for unknown users as for a wrong password.
### Known limitations
- HEAD responses still carry a body and therefore close the connection.
- The custom TLS stack is unfinished (planned for 0.2).
## 0.1.0-alpha
Previous version (tag `v0.1.0-alpha`).
### Focus
- First alpha toward 0.1.0: a security review of the request pipeline, with fixes, and the first real automated test suite and CI.
### Security
- **Fixed a path traversal in static file serving.** With `StaticFolderPath` set, a request such as `GET /../file` could read files outside the static folder, because `PathUtils.IsUnsafePath` never matched `/../`. Static files are now resolved with a containment check (`PathUtils.TryResolveUnderRoot`), and `IsUnsafePath` detects `..` segments in raw and percent-decoded form, with `/` and `\` separators. Anyone serving a static folder with 0.0.22 or earlier should upgrade.
- Request-head parsing is stricter (smuggling hardening): whitespace before the `:` of a header name, obsolete line folding and control characters in header values are rejected with `400`; `Content-Length` must be plain digits; `Transfer-Encoding` other than a bare `chunked` (e.g. `chunked, gzip`) is rejected with `501`; an unknown HTTP version gets `505`; `Host` is required on HTTP/1.1.
- Chunked request bodies now bound the length of size/trailer lines and the number of trailers, and reject blank lines where a chunk size is expected.
- `Http.HeaderReadTimeoutSeconds` is now a total deadline for the whole header block instead of a per-read timeout, so trickling clients (Slowloris) are cut off.
- New `Http.MaxConcurrentConnections` (default 4096): connections above the cap are closed immediately.
- **WebSocket auth bypass fixed.** `[RequireAuth]` (and any handler interceptor) was ignored on `[Ws]` controller endpoints, so anonymous clients could open the socket. It is now enforced before the upgrade. Upgrades require `GET`, and invalid UTF-8 in text messages closes the connection with 1007.
- **IP allow/ban filter now actually runs.** `ExecuteModule` returned after the first module of each type, so the `Filter` module (and the IP autoblock) never executed; the ban-list branch also tested for the wrong file. All modules of a type now run in `priority` order and only `Reject` stops the chain.
- **Sessions:** the store is now thread-safe, bounded (`SessionManager.MaxSessions`, default 100000), expires sessions and uses 128-bit random tokens; every cookieless request used to add an immortal entry to a non-thread-safe dictionary. The `hsbst` cookie is `HttpOnly`, `SameSite=Lax` and `Secure` over TLS; cookie `Expires` is now UTC and culture-invariant.
- **Header injection / response splitting:** `Response.SetHeader`, `AddCookie` and `Redirect` reject CR, LF and NUL (`ArgumentException`), and header serialization strips them as a last defence.
- **Error pages** HTML-encode their message, and 5xx responses no longer include exception text or stack traces unless the debugger is enabled.
- **Uploads:** `FilePart.SaveToDisk` only uses the last segment of the client file name (absolute paths and `..` could previously escape the target folder); new `Upload.MaxParts` (default 1000).
- **Memory:** request bodies with `Content-Length` are allocated as data arrives instead of reserving the declared size up front.
- **CORS** now answers with a single `Access-Control-Allow-Origin` (`*` or the validated request origin) plus `Vary: Origin`.
- Directory-listing module (`--listFiles`): paths are contained in the served folder and names are HTML-encoded.
- Experimental TLS handler: server random and CBC IV use a CSPRNG and the Finished check is constant-time. It still does not verify record MACs, which is one more reason it stays opt-in.
- **WebSockets:** reads are now asynchronous (an idle socket no longer parks a thread; 300 idle sockets used to starve HTTP requests for minutes), each connection is limited to `MaxMessagesPerSecond` (200) data frames and `MaxControlFramesPerSecond` (20) control frames per second (close 1008), and the global/endpoint/per-IP limits are checked and reserved atomically.
- **WebSocket Origin is secure by default:** with no `AllowedOrigins` and no global CORS policy only same-origin browser handshakes are accepted (blocks cross-site WebSocket hijacking); set `WebSocketOptions.AllowAnyOrigin = true` for the old behaviour. Clients that send no `Origin` are unaffected.
- **Secure defaults:** response security headers (`nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`) and request validation (bounded path/query/cookies, no backslash or encoded traversal) are now enabled by default. Rate limiting and HSTS stay opt-in because they need per-application tuning.
- **IP lists:** `allowed_ips.txt` / `banned_ips.txt` are cached and reloaded only when the file changes; the allow list now fails closed when the file is missing (only `PermanentIpList` is allowed); refused requests get `403`; autoblock appends are serialized, de-duplicated and capped at 100000 entries.
### Changed
- The experimental HSB TLS handler (`SslHandler.Hsb`) now requires `SslConfiguration.AllowExperimentalHsbTls = true`; without it the `Server` constructor throws. It logs a warning at runtime when enabled. It is unaudited and must not be used in production.
### Breaking changes
- Clients that send requests without `Host` on HTTP/1.1, use `Transfer-Encoding` values other than `chunked`, or send malformed header names now receive `400`/`501`/`505`.
- `SslHandler.Hsb` configurations must opt in explicitly (see above).
- `Response.SetHeader`, `AddCookie` and `Redirect` now throw `ArgumentException` when the value contains CR, LF or NUL.
- 5xx error pages are generic unless the debugger is enabled; `Session.GetAttribute` returns `default` for a missing key and `SetAttribute` overwrites instead of throwing; an empty CORS origin list now answers `Access-Control-Allow-Origin: *`.
- Browsers connecting to a `[Ws]`/`WebSocket` endpoint from another origin are refused unless you configure `AllowedOrigins`, a CORS policy or `AllowAnyOrigin`; security headers and request validation are on by default (disable with `Security.Headers.Enabled = false` / `Security.Validation.Enabled = false`); `BLOCK_MODE.OKLIST` without `allowed_ips.txt` now denies everyone but `PermanentIpList`.
### Tests and CI
- New xUnit project `Tests/HSB.Tests` (replaces `HSB.WebSocketRuntimeTests`): the 18 existing runtime tests plus black-box regression tests against a real in-process server (path traversal, parser strictness, chunked limits, header deadline, connection cap, bearer auth 401/403, rate limiting, TLS opt-in).
- New workflow `.github/workflows/ci.yml` builds and tests on every push to `main` and every pull request (Ubuntu, macOS, Windows).
### Known limitations
- `Request.cs` still re-parses the header block with a second parser after `HttpRequestReader` validated it; they should be unified.
- The HSB TLS handler is unfinished (it does not verify record MACs or padding and uses RSA key exchange): study use only. Completing it as a production-grade, framework-owned TLS stack is the goal of 0.2.
- CORS preflight responses do not yet send `Access-Control-Allow-Methods`/`-Headers`.
- Rate limiting is opt-in.
## 0.0.22
Previous version.
### Focus
- Release dedicated to the first real security/runtime hardening layer on top of the modern streaming server.
- Introduces a middleware pipeline, request hardening controls, advanced throttling, and stronger authentication/runtime protections while preserving the current routing APIs.
### Added
- HTTP `QUERY` support following RFC 10008 across request parsing, minimal routes, controller attributes, and OpenAPI 3.2 output.
- `Configuration.Query(...)`, `[Query(...)]`, and `HttpMethod.Query`.
- Request middleware pipeline through `Configuration.Use(...)`.
- Request-scoped middleware context with:
  - `Request`
  - `Response`
  - `Configuration`
  - per-request `Items`
- New `Security` configuration group with:
  - response security headers
  - request validation rules
  - token-bucket rate limiting
- Per-response header mutation APIs on `Response`:
  - `SetHeader(...)`
  - `RemoveHeader(...)`
  - `TryGetHeader(...)`
- Request-scoped item storage on `Request`.
- Request authentication context support through `AuthContext` and request helpers for retrieving the authenticated principal.
- Structured authentication registrations with identity metadata for:
  - bearer tokens
  - API keys
  - basic users
- WebSocket hardening options for:
  - allowed origins
  - required origin header
  - allowed subprotocols
  - per-IP connection caps
### Changed
- QUERY requests now require `Content-Type` and retain their request body for route handlers.
- Generated OpenAPI documents now use OpenAPI 3.2 so QUERY operations can be represented natively.
- HTTP requests now execute through a compiled middleware pipeline before route dispatch.
- Minimal API delegates and controller handlers can now complete asynchronously when they return `Task` or `ValueTask`.
- Request parsing can now reject invalid host/path/query/cookie patterns earlier when `Security.Validation` is enabled.
- Built-in rate limiting can now emit `Retry-After` and `X-RateLimit-*` headers.
- WebSocket admission can now enforce stricter origin/subprotocol rules before handshake completion.
- The authentication module now:
  - stores authenticated identity data on the request
  - supports role-based authorization through `[RequireAuth(Roles = ...)]`
  - writes proper `401` vs `403` responses
  - emits `WWW-Authenticate` challenges when configured
- The TokenAuthentication example now demonstrates a real configured auth flow instead of dynamically minting a placeholder token inside the login endpoint.
### Fixed
- Fixed `[Options(...)]` incorrectly registering a POST route.
- Invalid parsed requests now preserve their specific 4xx status and reason in the server response.
- Fixed minimal-route async handlers previously being invoked without awaiting completion.
- Fixed authentication behavior so endpoint protection is no longer a simple boolean example with no authenticated request context.
- Fixed authorization responses so insufficient roles now produce `403 Forbidden` instead of generic unauthorized behavior.
### Security
- Optional hardening headers now cover common response safety controls such as `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, and optional HSTS.
- Optional request validation can now enforce host allow-lists and stricter request-target hygiene.
- Optional per-IP throttling can now reject abusive request rates before route execution.
- Basic credential checks now use fixed-time comparison.
- WebSocket handshake validation can now reject unknown origins, missing origins, unsupported subprotocols, and excessive per-IP fan-out.
### Validation
- Verified builds:
  - `HSB/HSB.csproj`
  - `Examples/HelloWorld/HelloWorld.csproj`
  - `Examples/StreamingResponse/StreamingResponse.csproj`
  - `Examples/TokenAuthentication/TokenAuthentication.csproj`
  - `Runner/Runner.csproj`
### Known limitations
- Middleware is append-only in the current API: there is no built-in remove/disable handle once registered.
- Legacy module interceptors remain part of the runtime for backward compatibility and still coexist with the new middleware pipeline.
- Endpoint-aware middleware metadata is not yet exposed as a dedicated post-routing middleware stage.
## 0.0.21
Previous version.
### Focus
- Release dedicated to memory discipline and internal performance cleanup on top of the 0.0.20 streaming architecture.
- No new end-user features were introduced in this release.
### Added
- Shared pooled byte-buffer helper for internal hot paths.
- Route dispatch indexing by HTTP method.
- Route metadata caching for parameterized routes.
### Changed
- The HTTP request reader now uses pooled buffers for header accumulation and read scratch space.
- The chunked request decoder now reuses internal buffers instead of allocating fresh arrays while parsing.
- Multipart parsing now uses pooled buffers for file-copy and field-accumulation loops.
- Manual TLS transport read/write bridges now avoid unnecessary per-call array allocations where possible.
- Fixed-length request-body reads now reuse the direct-length fast path instead of always building through `MemoryStream`.
- Response file/stream sending now reuses pooled buffers and avoids extra per-chunk copy allocations.
- Route matching now avoids per-request LINQ pipelines and regex construction for parameterized path checks.
### Fixed
- Reduced allocation churn in request, upload, chunked, and response streaming paths.
- Reduced avoidable copies in chunked output and streamed file responses.
- Reduced route-dispatch overhead for larger controller/minimal-route sets.
### Known limitations
- The repository sandbox still does not provide full benchmark and soak-test evidence for the optimization claims.
- Response transport internals still rely on the existing `Response` write path rather than the shared request transport abstraction.
## 0.0.20
Previous version.
### Focus
- Release dedicated to the first true streaming architecture pass.
- The server now uses a single modern HTTP request pipeline instead of maintaining the previous duplicated body-reading flow.
- Chunked request-body handling is now supported in the modern parser, including multipart uploads.
### Added
- Unified transport abstraction for plain sockets, `SslStream`, and the manual TLS handler.
- Streaming HTTP request reader with a dedicated request-body stream abstraction.
- Chunked request-body decoder with bounded size enforcement and trailer consumption.
- Multipart parsing entrypoints that accept a generic `Stream`, enabling parser reuse beyond temp-file-backed request bodies.
- Regression tests for:
  - buffered body prefix reads
  - chunked body reads
  - chunked multipart reads
  - rejection of conflicting `Content-Length` + `Transfer-Encoding: chunked`
### Changed
- Multipart uploads on the modern request path are now parsed directly from the incoming body stream instead of first spooling the full request body to an intermediate temp file.
- `Request` can now accept a pre-built `MultiPartFormData` instance injected by the server pipeline.
- HTTP request parsing now treats `Content-Length` as optional when `Transfer-Encoding: chunked` is present.
- Legacy duplicated request-reading helpers in `Server` were removed in favor of the unified reader/transport pipeline.
### Fixed
- Fixed truncated fixed-length body handling so disconnects during body reads are not silently accepted as complete requests.
- Fixed request-reader validation for duplicate non-repeatable headers and conflicting transfer semantics.
- Improved cleanup for partially parsed multipart uploads when parsing fails mid-stream.
### Known limitations
- Request-side backpressure remains coarse-grained and still relies on the upload semaphore rather than a deeper streaming scheduler.
- Response streaming already supports chunked output, but response transport internals are not yet fully migrated to the shared transport abstraction.
- Heavy external stress/benchmark runs still need to be rerun outside the repository sandbox.
## 0.0.19
Previous version.
### Focus
- Release dedicated to HTTP/WebSocket stability and classic multipart upload hardening.
- No new end-user features were introduced in this release.
- Advanced upload streaming, NDJSON upload, and experimental chunked upload parsing are postponed to 0.0.20+.
### Added
- Centralized `Http` limits:
  - max body size
  - max headers
  - max header size
  - request line size
  - header/body/read timeouts
- Centralized `Upload` limits:
  - max concurrent uploads
  - temp path
  - max file size
  - form field size
  - upload timeout
- Structured upload and WebSocket lifecycle logging:
  - `[UPLOAD][START]`
  - `[UPLOAD][PROGRESS]`
  - `[UPLOAD][DONE]`
  - `[UPLOAD][ERROR]`
  - `[WS][CONNECT]`
  - `[WS][DISCONNECT]`
  - `[WS][ERROR]`
### Changed
- Multipart parsing now relies on bounded request buffering and temp-file-backed file parts instead of full in-memory payload duplication.
- File responses and `Response.SendFile(...)` now stream from disk instead of loading the whole file into RAM.
- HTTP request reading now separates bounded header parsing from body handling and enforces early rejection for invalid or oversized requests.
- Request parsing rejects duplicate non-repeatable headers such as `Content-Length`, `Connection`, `Upgrade`, and WebSocket handshake headers.
- Upload concurrency now uses server-side backpressure instead of unbounded parallel body buffering.
- WebSocket idle handling now includes heartbeat ping/pong and bounded pending-buffer checks.
### Fixed
- Reduced `Broken pipe` / disconnect noise on HTTP writes and WebSocket frame sends.
- Fixed the configuration parser bug where `RequestMaxSize` was incorrectly read from `Port`.
- Fixed duplicated header emission in HTTP responses and corrected the HTTP status line reason phrase.
- Improved cleanup of temp upload artifacts and request-scoped multipart resources.
### Security
- Invalid or abusive headers are rejected earlier with bounded parser limits.
- Chunked request bodies and postponed experimental upload modes are rejected instead of entering unstable paths.
- Multipart file MIME validation can now reject malformed values before route execution.
### Validation
- Runtime regression tests cover WebSocket framing, configuration parsing, duplicate-header rejection, classic multipart parsing, and invalid MIME rejection.
- Heavy 1GB/2GB, 10/50 concurrent, and 1h+ soak benchmarks still need to be rerun outside the repository sandbox after this code update.
## 0.0.18
Previous version.
### Breaking changes
- Completely removed the servlet-style API:
  - `Servlet`
  - `[Binding]`
  - `AssociateFile`
  - inheritance-based routing with overridden `GET()`, `POST()`, etc.
- Examples and the Runner were migrated to controllers or direct routes on `Configuration`.
- The public WebSocket model now remains endpoint-based only through `WebSocketConnection`, `config.WebSocket(...)`, and `[Ws]`.
### Migration notes
- Use `[Controller]` with `[Get]`, `[Post]`, `[Route]`, etc. for structured routes.
- Use `config.Get(...)`, `config.Post(...)`, etc. for minimal routes.
- Use `Response.SendHtmlFile(...)` inside a route instead of `AssociateFile`.
## 0.0.17
Previous version.
### Added
- New modern controller system with attributes:
  - `[Controller("/path")]`
  - `[Get]`, `[Post]`, `[Put]`, `[Delete]`, `[Patch]`, `[Head]`, `[Options]`
  - `[Route("/path", HttpMethod.X)]`
- Support for parameterized routes with `:name` segments.
- `Request` and `Response` injection into controller methods.
- `Request` and `Response` injection into controller fields.
- Support for typed parameters through `[NamedParameter]`.
- Minimal API/Express-style routing through:
  - `config.Get(...)`
  - `config.Post(...)`
  - `config.Put(...)`
  - `config.Delete(...)`
  - `config.Patch(...)`
  - `config.Options(...)`
  - `config.WebSocket(...)`
- New WebSocket model with `WebSocketConnection`.
- WebSocket controller endpoints through `[Ws("/path")]`.
- WebSocket lifecycle:
  - `OnOpen`
  - `OnMessage`
  - `OnClose`
  - `OnError`
- Synchronous/asynchronous WebSocket send for text and binary.
- WebSocket broadcast per endpoint:
  - `Broadcast`
  - `BroadcastAsync`
  - `BroadcastExceptSelf`
  - `BroadcastExceptSelfAsync`
- Header and query string snapshots in WebSocket connections.
- Chunked HTTP streaming:
  - `Response.InitStream(...)`
  - `Response.AddStreamChunk(...)`
  - `Response.EndStream()`
- Examples and stress endpoints for NDJSON streaming.
- Stress tests with realistic endpoints in `Experiments/StressTest`.
### Changed
- `Servlet` is now deprecated with the `[Obsolete]` attribute.
- Modern routing is resolved before static file fallback.
- Minimal API routes are handled uniformly with controller routes.
- The HTTP parser is more defensive against malformed request lines, query strings, headers, cookies, auth, and bodies.
- HTTP headers are handled with a case-insensitive dictionary.
- Parameters and cookies are handled with case-insensitive dictionaries.
- `Response` creates snapshots of global headers/cookies during header generation.
- The server sets receive/send timeouts on accepted sockets.
- The server reads headers until the `\r\n\r\n` delimiter before constructing `Request`.
- The WebSocket runtime uses locks/semaphores for handler registration and frame sending.
- WebSocket connection handling uses concurrent structures.
- TLS/SSL has been consolidated into `SslConfiguration`, with support for both native and experimental HSB handlers.
### Fixed
- Improved resilience against malformed requests.
- Reduced crash risk caused by invalid headers/cookies/formats.
- Improved handling of slow or incomplete connections.
- Improved stability under connection storm scenarios.
- Improved thread safety for WebSocket broadcasting and frame sending.
- Improved security of Basic/Bearer auth parsing.
- Improved socket shutdown handling in TLS, WebSocket, and invalid request paths.
### Security
- Anti-Slowloris hardening through timeouts and header limits.
- Maximum header size limit.
- Maximum request line length limit.
- Maximum number of headers limit.
- Early connection shutdown for requests that do not complete headers.
- Global CORS support.
- IP allowlist/banlist support through the `Filter` module.
- TLS 1.0 and TLS 1.1 deprecated through `DeprecatedTLSVersionException`.
### Performance
- Recently observed tests:
  - around 18k req/s on a minimal endpoint;
  - around 8k req/s on medium-sized JSON;
  - improved concurrency stress stability;
  - improved Slowloris resilience;
  - improved connection storm stability.
- Results are indicative and do not replace reproducible benchmarks with fixed environment, tooling, and configuration.
### Deprecated
- `Servlet` is still available but no longer recommended.
- The legacy servlet-style WebSocket model should be replaced with `WebSocketConnection`.
- Previous documentation based on `ProcessGet()`/`ProcessPOST()` is outdated: the real legacy API used `GET()`, `POST()`, etc.
### Breaking changes
- New controllers do not inherit from `Servlet`.
- New code should use controller attributes instead of `[Binding]`.
- Old servlet-style WebSocket examples no longer represent the preferred model.
- The core project target is `net1## 0.0`; consumers of the library should align SDK/runtime versions.
### Migration notes
#### Servlet -> Controller
Before:
```csharp
[Binding("/hello")]
public class HelloServlet : Servlet
{
    public HelloServlet(Request req, Response res) : base(req, res)
    {
    }
    public override void GET()
    {
        res.Send("hello");
    }
}

After:

[Controller("/hello")]
public class HelloController
{
    [Get("/")]
    private void Get(Response res)
    {
        res.Send("hello");
    }
}

Legacy WebSocket -> WebSocketConnection

Before: WebSocket endpoints modeled as legacy servlet/classes.

After:

config.WebSocket("/ws", socket =>
{
    socket.OnMessage(msg => socket.Send(msg.Text));
});

or:

[Controller("/realtime")]
public class RealtimeController
{
    [Ws("/chat")]
    private void Chat(WebSocketConnection socket)
    {
        socket.OnMessage(msg => socket.BroadcastExceptSelf(msg.Text));
    }
}
```
## 0.0.16

Intermediate release/refactor reconstructed from repository changes.

### Added

* Initial modern routing APIs inspired by minimal APIs/Express.
* Internal Configuration events for route registration.
* Improvements to request-level modules.
* Preparation for the new WebSocket router.

### Changed

* Rationalized route resolution in Server.
* Greater separation between delegate mapping, controllers, and static fallback.
* Improved Request/Response lifecycle.

### Fixed

* Fixes for global header and global cookie handling.
* Fixes for routes and base parameter injection.

## 0.0.15

Intermediate release/refactor reconstructed from current features.

### Added

* Initial foundations of the attribute-based Controller system.
* Dedicated HTTP attributes for controllers.
* Support for custom routes through [Route].
* Initial OpenAPI integrations through attributes.

### Changed

* Gradual migration from the servlet model to controllers.
* Initial examples in Examples/ControllerExample.

### Deprecated

* Conceptual deprecation of the Servlet model for new projects began.

## 0.0.14

### Added

* Improvements to the HTTP parser.
* Better handling of body, form data, multipart, and uploads.
* Improvements to the session/cookie lifecycle.

### Changed

* Request parsing became more tolerant of malformed input.
* Infrastructure became more prepared for modern request handlers.

### Fixed

* Fixes for invalid requests.
* Fixes for malformed cookies and abnormal headers.

## 0.0.13

Added

* SSL/TLS improvements.
* Extended support for .p12/.pkcs12 certificates.
* Preparation for local certificate debugging.

Changed

* SslConfiguration became the central point for HTTPS configuration.
* Consolidated HTTP -> HTTPS redirect handling.

Security

* Obsolete TLS versions considered deprecated.
* Support for revocation checks and client certificate settings.

## 0.0.12

### Added

* Networking and socket handling refactor.
* Initial structured protections against slow connections.
* Improved server concurrency.

### Changed

* More controlled request reading.
* Preparation for future anti-Slowloris limits.

### Fixed

* Improved stability under load.
* Reduced race conditions in the request/response path.

## 0.0.11

Release available in Releases/ as HSB_v## 0.0.11_ALPHA.

Added

* Initial SSL/TLS support.
* SslConfiguration.
* Dual-port HTTP/HTTPS mode.
* Optional redirect for insecure requests.

Changed

* TLS integration into the connection accept cycle.

Known limitations

* The old roadmap indicated the custom TLS implementation was still a work in progress.

## 0.0.10

Release available in Releases/ as HSB_v## 0.0.10.

### Added

* Initial WebSocket support.
* Legacy WebSocket examples.

### Changed

* Extended the server beyond simple HTTP request/response.

### Deprecated later

* The original WebSocket model has been replaced by the WebSocketConnection system.

## 0.0.9

### Added

* Form data.
* File uploads.
* Multipart components.

### Changed

* Request gained broader functionality for body parsing and uploads.

## 0.0.8

### Added

* HTTP authentication.
* Basic/Bearer auth support and authentication components.
* Authentication examples.

## 0.0.7

### Changed

* Refactor/cleanup planned in the historical roadmap.

### Notes

* The previous roadmap indicated that this version could potentially be skipped.

## 0.0.6

### Added

* HTTP session implementation.
* Cookie/session token handling.

## 0.0.5 / ## 0.0.5 RC

### Added

* Improved debugging.
* Initial development and diagnostic utilities.

## 0.0.1 - ## 0.0.4

### Added

* Initial HTTP server versions.
* Servlet-based routing.
* Initial Request and Response.
* Static files and default pages.
* Base structure of the HSB library.

Versioning roadmap

### Next areas to stabilize

* Controllers as the primary public API surface.
* Complete migration of legacy examples.
* Automated tests for parser, timeouts, WebSocket, and streaming.
* Reproducible benchmarks with scripts and declared environments.
* Consistent manual documentation in Documentation/ aligned with README and VERSIONS.md; docs/ remains generated Doxygen output.
* Compatibility and target framework policies.

Towards 1.0

Before a 1.0 release, the project should define:

* stable public APIs;
* deprecation policies;
* supported runtime matrix;
* automated test suite;
* reproducible benchmarks;
* complete documentation for controllers, WebSocket, streaming, TLS, and modules.
