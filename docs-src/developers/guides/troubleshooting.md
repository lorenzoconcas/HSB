---
title: Troubleshooting
section: Guides
order: 200
description: Symptoms, causes and fixes for the problems people meet most often.
---

# Troubleshooting

## See what the server logs

```csharp
config.Debug.Enabled = true;     // log requests, routes, rejections and errors to the console
```

Without it HSB only prints start-up information, and the details of a handler exception are not sent to the client (a `500` page with a generic message).

## Symptoms

| Symptom | Likely cause and fix |
|---|---|
| The client gets an **empty reply** or "connection closed" | The handler returned without sending a response, or a module returned `Reject` without sending one. Every path through a handler must call a `Send*` method |
| **`400 Missing Host header`** | An HTTP/1.1 request without `Host`. Every real client sends it; add it to hand-written requests |
| **`400`** on a request that "looks fine" | The parser is strict: spaces before `:`, obsolete line folding, `Content-Length: +5`, a non-numeric `Content-Length`, both `Content-Length` and `Transfer-Encoding`, control characters. See [HTTP behaviour](../reference/http-behavior.md) |
| **`413 Payload Too Large`** | The body exceeds `Http.MaxBodySizeBytes` (64 MB). For uploads raise it together with `Upload.MaxFileSizeBytes` |
| **`414` / `431`** | Request line over 8 KB, or headers over 64 KB / 100 fields. Raise `Http.MaxRequestLineSizeBytes`, `MaxHeaderSizeBytes`, `MaxHeaders` if you really need it |
| **`501`** on a POST | `Transfer-Encoding` other than plain `chunked` (for example `gzip, chunked`) is not supported |
| **`505`** | An HTTP version HSB does not speak. It speaks HTTP/1.0 and 1.1, and HTTP/2 when [enabled](http2.md) |
| **`403` with a CORS message** | The `Origin` is not in `GlobalCors.AllowedOrigins`, or the method / header is not allowed ([CORS](cors.md)) |
| **WebSocket handshake `403`** | The browser's `Origin` is not accepted. Configure `AllowedOrigins`, or serve the page from the same origin ([WebSockets](websockets.md#which-origins-may-connect)) |
| **WebSocket `401`** | The endpoint has `[RequireAuth]`; browsers cannot send an `Authorization` header on a WebSocket |
| **`429`** | Rate limit (the `Retry-After` header says when to try again), too many concurrent uploads, or a WebSocket connection cap |
| **`404` for a file that exists** | `StaticFolderPath` is relative to the working directory of the process, or the path contains `..` |
| **`address already in use`** | Another process holds the port. `Port = 0` picks a random one |
| **The session cookie is missing** | `req.GetSession()` was called after the response was sent, or never called ([Sessions](sessions.md)) |
| **`res.Json("text")` does not compile** | Two overloads match a string. Use `res.Send(text, "application/json")` |
| **A route works with curl but not from the browser** | CORS (the browser blocks the response), mixed content (an `https` page calling `http`), or a service worker |
| **`Request.ClientIp` is always the same address** | You are behind a reverse proxy ([Hosting](hosting.md)) |
| **Streaming arrives all at once** | A proxy buffers the response; turn buffering off for the route |
| **`A stopped server cannot be started again`** | A stopped `Server` cannot be restarted. Create a new instance |
| **A module does not run** | Modules outside the `HSB.Modules` namespace must be added to `EnabledModules` ([Modules](modules.md)) |
| **Authentication works in one test and not in another** | The authentication registry is process-wide and shared by parallel tests |

## Reporting a problem

Include the HSB version (`Server` logs it at start), the request as sent (`curl -v` output), the response headers and what the server logged with
`Debug.Enabled = true`. Security issues should be reported privately, see [`SECURITY.md`](https://github.com/lorenzoconcas/HSB/blob/main/SECURITY.md).
