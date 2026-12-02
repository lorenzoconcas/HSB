---
title: Routing
section: Guides
order: 20
description: Minimal routes, controllers, route parameters and how a path is matched.
---

# Routing

HSB has two ways to define routes, and they can be mixed freely in one application.

## Minimal routes

One call per route on the `Configuration`: `Get`, `Post`, `Put`, `Delete`, `Patch`, `Head`, `Options`, `Trace`, `Connect` and
[`Query`](https://www.rfc-editor.org/rfc/rfc10008.html).

@sample routing-minimal

A handler is a delegate whose parameters are `Request` and/or `Response`, in any order (other parameter types are not supported).
It can be `async`. The path must match exactly: minimal routes have no `:id` parameters, use the query string or a controller for that.

## Controllers

A controller is a plain class marked `[Controller("/prefix")]` with one method per route. Every controller found in the loaded
assemblies is registered when the server is created.

@sample controller-basic

| Attribute | Meaning |
|---|---|
| `[Controller("/path")]` | Prefix of every route of the class |
| `[Get("/p")]`, `[Post]`, `[Put]`, `[Delete]`, `[Patch]`, `[Head]`, `[Options]`, `[Query]` | The route of a method |
| `[Route("/p", HttpMethod.X)]` | The same with an explicit method |
| `[Ws("/p")]` | A [WebSocket endpoint](websockets.md) |
| `[RequireAuth(...)]` | [Authentication and roles](authentication.md) |

### Route parameters

A `:name` segment matches one path segment and its value lands in `req.Parameters["name"]`, together with the query string
parameters (`/api/users/7?verbose=1` gives `id` and `verbose`).

### Typed parameters and field injection

`[NamedParameter]` converts a route or query value to the method's parameter type, and `Request` / `Response` can be injected
into fields:

@sample controller-injection

With `required: true`, a missing value is answered with `400` before your method runs.

> [!NOTE]
> A **new controller instance is created for every request** and needs a public parameterless constructor. Fields are not shared
> between requests; keep shared state in `static` members or a service of your own.

## How a path is matched

1. Routes are tried longest path first.
2. The method must match. A `HEAD` request without a `Head` route is served by the `Get` route, without a body.
3. If nothing matches: the home page for `/`, then [static files](static-files.md), then embedded resources, then `404`.

## Pitfalls

* `res.Json("literal string")` does not compile (it matches two overloads). Pass an object, or use `res.Send(json, "application/json")`.
* Two routes with the same method and path are not detected: the first registered wins. Use one registration per method and path.
* Handlers must send exactly one response. See [How HSB works](../concepts.md#rules-to-keep-in-mind).
