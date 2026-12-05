---
title: Versions and upgrading
section: Reference
order: 30
description: What changed between releases, and what to check when you upgrade.
---

# Versions and upgrading

The complete history is in the [changelog](https://github.com/lorenzoconcas/HSB/blob/main/VERSIONS.md) (an
[Italian translation](https://github.com/lorenzoconcas/HSB/blob/main/VERSIONS_ita.md) is kept next to it). HSB is pre-1.0: read the
"Breaking changes" of each version you cross.

## Coming from 1.0.0-beta.1 or 0.5 {#coming-from-1-0-0-beta-1}

| Change | What to do |
|---|---|
| OpenAPI is **off** by default | To keep `/openapi.json` and `/api`, set `config.OpenApi.Mode = Mode.SwaggerOnly` (or `Full`, which also writes the file) |
| Bearer tokens **expire after 24 hours** | For tokens registered once at start-up, pass `lifetime: Timeout.InfiniteTimeSpan` or set `config.Credentials.BearerTokenLifetime` ([Token lifetime](../guides/authentication.md#token-lifetime)) |
| Responses have a write timeout of its own | Writes follow `Http.WriteTimeoutSeconds` (30 s) instead of `Http.KeepAliveTimeoutSeconds`, and it now also covers streaming, HTTP/2 and HTTP/3 |

## Coming from 0.5.4 {#coming-from-0-5-4}

`Start` and `StartAsync` no longer take `openInBrowser`, which did not work: write `Start()`. To open a page from your
program, hand its address to `Process.Start` (with `UseShellExecute`) after `StartAsync()`.

## Coming from 0.4

| Area | What changed |
|---|---|
| Sessions, authentication | One per server: `config.Sessions`, `config.Authentication`, `config.Credentials` instead of the static instances |
| Modules | Removed: use [middleware](../guides/middleware.md). `RequestInterceptor` becomes `config.Use(...)`; a handler interceptor becomes `config.Use(...)` reading `ctx.Handler`; global and service modules become code around `new Server(config)`. `"EnabledModules"` is ignored |
| Namespaces | `HSB.Modules` (authentication) is now `HSB.Auth` |
| Start-up | Errors are thrown by `new Server` and `Start()` |
| Internal members | `Terminal`, the shared objects, the debugging helpers of `Request` and a few others are no longer public; `HSB.Exceptions` is gone. The full list is in the changelog |
| Attributes | The classes end in `Attribute` (`[Get]` is unchanged; `GetCustomAttribute<Get>()` becomes `<GetAttribute>`) |
| Namespaces | `HSB.Components.Controller` and `HSB.Components.Attributes` are now `HSB.Routing`; `HSB.OpenApi.models` is `HSB.OpenApi.Models` |
| Logging | `config.Debug` (`Debugger`) is `config.Log` (`Logger`), with `Error`, `Warning`, `Info`, `Debug` |
| Configuration | `SslSettings` → `Ssl`, `GlobalCors` → `Cors`, `OpenApiSettings` → `OpenApi`, `WebSocketOptions` → `WebSockets`. Old JSON keys are still read |
| Enums | `SSL_PORT_MODE.DUAL_PORT` → `SslPortMode.DualPort`, `BLOCK_MODE.OKLIST`/`BANLIST` → `BlockMode.AllowList`/`BanList`, `TLSVersion.TLS_1_2` → `TlsVersion.Tls12`, `HttpProtocol.HTTP1_1` → `HttpProtocol.Http11`, `CookiePriority.LOW` → `CookiePriority.Low`. Numbers in JSON files keep their meaning |
| Responses | `SendJson` → `Json`; `Json(string)` → `JsonText` (the compiler stops you); `Json(o, status, includeFields, writeIndented)` and `Json(o, options, status)` → `Json(o, status, options)`; `Send(int)` and `E404()` → `SendCode`; `Send(bytes)` → `SendRaw`; `SendObject` is gone |
| Requests | `Url` → `Path`; `Headers` and `Parameters` are read-only; `GetBasicAuthInformation()` returns `(User, Password)`; OAuth 1.0 support is removed |
| Sessions | `Session.ExpirationTime` (ticks) → `ExpiresAt` (`DateTimeOffset?`); `DefaultSessionExpirationTime` → `SessionLifetime` (`TimeSpan`; the old JSON key is still read); `CreateSession(uuid, data)` is gone |
| Server | `GetConfiguration()` → the `Configuration` property |
| Experimental TLS | Removed, with `SslHandler` and `AllowExperimentalHsbTls` |
| Controllers and handlers | A handler HSB cannot call now stops the server at start-up; see [Checked at start-up](../guides/routing.md#checked-at-start-up). Prefix and route are always joined with one slash and match whole segments; route values are percent-decoded; literal routes win over `:name` ones |

## Coming from 0.0.22 or earlier

| Area | What changed |
|---|---|
| Security defaults | Response security headers and request validation are **on**. Pages embedded in `iframe`s need `Security.Headers.AddFrameOptionsHeader = false` or a different value |
| Request parsing | Stricter: requests that were tolerated (missing `Host` on HTTP/1.1, odd `Transfer-Encoding`, `Content-Length: +5`) now get `400` / `501` / `505` |
| WebSockets | Same-origin only for browsers unless `AllowedOrigins` / `GlobalCors` / `AllowAnyOrigin`; `[RequireAuth]` now protects `[Ws]` endpoints; per-connection message limits |
| IP filter | It now really runs (before, it never executed), and an allow list without its file refuses everyone |
| Sessions | Created by the first `req.GetSession()` instead of on every request |
| Connections | HTTP/1.1 keep-alive is on; `Response.Send(byte[])` (raw bytes) closes the connection |
| Headers | `SetHeader`, `AddCookie`, `Redirect` throw `ArgumentException` for values with CR/LF/NUL |
| Errors | `5xx` pages no longer include exception text; set `config.Log.Enabled` to see it |
| Experimental TLS | `SslHandler.Hsb` requires `AllowExperimentalHsbTls = true` (both were removed in 0.5) |
| Configuration files | Keys are optional and case-insensitive; a bad file throws `InvalidDataException` instead of ending the process |

## Checklist for any upgrade

1. Read the "Breaking changes" of every version in between.
2. Run your tests against the new version, including tests with raw requests if you depend on edge-case parsing.
3. Check the `Set-Cookie` and caching headers your clients see (sessions, `ETag`, `Cache-Control`).
4. Re-run your benchmark: connection handling is where releases change the most.

## Distribution

HSB is published on [NuGet](https://www.nuget.org/packages/HSB), starting with 1.0.0-beta.2; earlier releases are only
[tags on GitHub](https://github.com/lorenzoconcas/HSB/tags). Reference an exact version, and change it when you have read what changed:

```bash
dotnet add package HSB --version 1.0.0-beta.2
```
