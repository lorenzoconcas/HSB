---
title: Configuration
section: Guides
order: 10
description: Configure HSB in code or from a JSON file, and where each group of options lives.
---

# Configuration

Everything is set on a `Configuration` object before the server starts. Changing it afterwards has no effect on the running server,
except for routes and middleware, which are picked up when registered.

## In code

@sample config-code

The groups of options:

| Property | What it controls | Reference |
|---|---|---|
| `Port`, `Address`, `ListeningMode` | Where the server listens | [Configuration reference](../reference/configuration.md) |
| `Http` | Limits, timeouts, keep-alive | [HTTP options](../reference/configuration.md#httpoptions) |
| `Upload` | Multipart limits and the temp folder | [Upload options](../reference/configuration.md#uploadoptions) |
| `Security` | Response headers, request validation, rate limiting | [Security](security.md) |
| `WebSocketOptions` | WebSocket limits and origin policy | [WebSockets](websockets.md) |
| `Compression` | gzip / Brotli | [Static files](static-files.md) |
| `SslSettings` | TLS | [TLS](tls.md) |
| `OpenApiSettings` | The OpenAPI document and the Swagger page | [OpenAPI](openapi.md) |
| `GlobalCors` | Cross-origin policy | [CORS](cors.md) |
| `Debug` | Logging | [Troubleshooting](troubleshooting.md) |

## From a JSON file

@sample config-json

`SaveToJson` writes every option with its current value, which makes a good starting point. The loader follows a few simple rules:

* **Every key is optional.** What a file does not mention keeps its default, so a file can be as short as `{ "port": 9090 }`.
* **Keys are case-insensitive**: `port`, `Port` and `PORT` are the same key. Unknown keys are ignored.
* **Sizes** in the `http` and `upload` groups also accept short forms (`"maxBodySize": "2MB"`), and both `maxBodySize` and
  `MaxBodySizeBytes` work.
* **A bad value throws `InvalidDataException`** naming the property that failed; it does not end the process.

```json
{
  "port": 9090,
  "staticFolderPath": "./www",
  "http": { "maxBodySize": "8MB", "keepAliveTimeout": 30 },
  "compression": { "enabled": true },
  "security": { "rateLimit": { "enabled": true, "permitLimit": 300 } }
}
```

> [!WARNING]
> `SaveToJson` also writes `SslSettings.CertificatePassword`. Do not commit the file if it contains a password; build the
> configuration in code from your secrets store or environment variables instead. HSB reads no environment variables by itself.

## Shared objects and global headers

* `config.AddCustomGlobalHeader("X-Name", "value")` adds a header to every response; `AddCustomGlobalCookie` does the same for a cookie.
* `config.AddSharedObject("key", obj)` / `GetSharedObject("key")` store application-wide state reachable from every handler.

## Several servers in one process

Each `Server` has its own `Configuration`, sockets and routes. A few things are shared by design: the authentication
registry (`AuthenticationManager.Instance`), the session store (`SessionManager.GetInstance()`) and the discovered
`[Controller]` classes (every controller found in the loaded assemblies is registered on every server).
