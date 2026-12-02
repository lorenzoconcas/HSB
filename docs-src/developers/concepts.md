---
title: How HSB works
section: Start here
order: 20
description: The pieces of HSB and the life of a request, from the socket to your handler and back.
---

# How HSB works

## The pieces

| Piece | What it is |
|---|---|
| `Configuration` | Everything you set before the server starts: port, limits, routes, middleware, TLS. Routes are registered on it (`config.Get(...)`) |
| `Server` | Owns the sockets. `Start()` blocks, `StartAsync()` returns once it is listening, `Stop()` shuts it down cleanly |
| `Request` | One parsed HTTP request: method, URL, headers, query, cookies, body, client address |
| `Response` | The way back to the client. You call exactly one of its `Send*` methods |
| Middleware | Functions registered with `config.Use(...)` that wrap every request |
| Modules | Classes marked `[Module]` that hook into the pipeline (IP filter, authentication, OpenAPI) |

## The life of a request

1. **Accept.** Connections above `Http.MaxConcurrentConnections` (default 4096) are closed immediately.
2. **TLS**, if configured, once per connection.
3. **Read the head.** All header bytes must arrive within `Http.HeaderReadTimeoutSeconds` in total (a slow client cannot trickle
   them forever). The parser is strict: bad syntax gets `400`, a long target `414`, too many or too large headers `431`, an unsupported
   `Transfer-Encoding` `501`, an unknown HTTP version `505`.
4. **Read the body.** `Content-Length` and `chunked` are supported; the whole body is read before your handler runs and must fit
   `Http.MaxBodySizeBytes` (`413` otherwise). A client that sent `Expect: 100-continue` gets the interim response first.
5. **Build the `Request`.** Query string, cookies and authentication headers are parsed, and `Security.Validation` rules are checked.
6. **Middleware.** Your `Use(...)` middleware in registration order, then the built-in rate limiter (if enabled), then the security
   headers.
7. **Core dispatch**, in this order:
   1. Interceptor modules (for example the IP filter)
   2. The CORS check, and the answer to a CORS preflight
   3. WebSocket upgrades
   4. Route resolution: minimal routes and controllers (a `HEAD` request without its own route uses the `GET` route)
   5. Handler interceptors (for example `[RequireAuth]`), then **your handler**
   6. If no route matched: the default home page for `/`, then static files, then embedded resources, then `404`
8. **Respond.** The response declares its length (or uses chunked transfer) so the connection can be reused. Persistent connections
   serve the next request with the same steps, with pipelined requests answered in order.


## Rules to keep in mind

* **Send exactly one response.** A handler that returns without sending anything closes the connection (the client sees an empty
  reply); sending twice is a bug.
* **Handlers can be `async`.** Return a `Task` and `await` freely. A blocking handler works too, but it holds a thread-pool thread for
  as long as it blocks.
* **A new controller instance is created for every request**, and it needs a public parameterless constructor. Keep state in
  `static` members, in a service you create yourself, or in `Configuration.AddSharedObject`.
* **Use `Request.Items` for per-request data** shared between middleware and handlers.
* **Read sessions before you send.** `Request.GetSession()` creates the session cookie on first use, which has to happen before the
  headers are written. See [Sessions](guides/sessions.md).

## Errors and early answers

Anything the server rejects before your code runs is answered by HSB itself with a small HTML page (`400`, `403`, `404`, `413`, `414`,
`429`, `431`, `500`, ...). An exception thrown by a handler becomes a `500` with a generic message; the details are logged, and shown to the client
only when the debugger is enabled. The full list is in [HTTP behaviour](reference/http-behavior.md).
