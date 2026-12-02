---
title: Middleware
section: Guides
order: 50
description: Code that wraps every request: timing, request ids, maintenance mode, custom checks.
---

# Middleware

Middleware wraps every request. It runs in the order it was registered, before the built-in rate limiter and the security headers,
and before routing.

@sample middleware-timing

Anything after `await next()` runs once the rest of the pipeline, handler included, has finished. A middleware that does not call `next()`
ends the request: it must send the response itself.

@sample middleware-short-circuit

## Passing data to the handler

`ctx.Items` (and `ctx.Request.SetItem` / `TryGetItem`) are per-request storage:

@sample middleware-items

## What to use for what

| Need | Use |
|---|---|
| Logging, timing, request ids, headers on every response | Middleware |
| Refusing a class of requests before routing (IP, user agent) | A request interceptor [module](modules.md) |
| Protecting a route | [`[RequireAuth]`](authentication.md) |
| Cross-origin rules | [`GlobalCors`](cors.md) |

Middleware runs for every request, including ones that end in `404`, but not for WebSocket frames after the handshake.
