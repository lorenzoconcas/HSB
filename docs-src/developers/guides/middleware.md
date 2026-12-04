---
title: Middleware
section: Guides
order: 50
description: Code that wraps every request: timing, request ids, maintenance mode, custom checks.
---

# Middleware

Middleware wraps every request, and is how HSB is extended. It runs in the order it was registered, before the built-in rate limiter and the security headers,
and before routing.

@sample middleware-timing

Anything after `await next()` runs once the rest of the pipeline, handler included, has finished. A middleware that does not call `next()`
ends the request: it must send the response itself.

@sample middleware-short-circuit

## Passing data to the handler

`ctx.Items` (and `ctx.Request.SetItem` / `TryGetItem`) are per-request storage:

@sample middleware-items

## Knowing which handler will answer

The route is chosen before the middleware runs: `ctx.Handler` is its method (for a `[Ws]` controller, the WebSocket method), so a
middleware can act on the attributes you put on handlers.

@sample middleware-attribute

@sample middleware-handler

## What to use for what

| Need | Use |
|---|---|
| Logging, timing, request ids, headers on every response | Middleware |
| Refusing a class of requests (user agent, a header, a maintenance window) | Middleware that does not call `next()` |
| Allowing or banning IP addresses | `BlockMode` and `PermanentIpList` ([security](security.md)), applied before any middleware |
| Protecting a route | [`[RequireAuth]`](authentication.md) |
| Cross-origin rules | [`GlobalCors`](cors.md) |

Middleware runs for every request, including ones that end in `404`, but not for WebSocket frames after the handshake.
