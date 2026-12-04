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

A handler is a delegate whose parameters are usually `Request` and `Response`, in any order.
It can be `async` (return `Task`, never `async void`). It may also take `Configuration`, and
[`[NamedParameter]`](#values-as-parameters) values from the route, the query string or the body. Paths may have
[`:name` segments](#route-parameters), as in controllers:

@sample routing-parameters

## Controllers

A controller is a plain class marked `[Controller("/prefix")]` with one method per route. Every controller found in the loaded
assemblies is registered when the server is created.

To choose them yourself, for example when one process runs several servers, turn discovery off and name them:

```csharp
config.DiscoverControllers = false;
config.AddController<UsersController>();
```

`[Controller("/x", AutoDiscover = false)]` keeps a controller out of discovery, and `enabled: false` switches it off altogether.

@sample controller-basic

| Attribute | Meaning |
|---|---|
| `[Controller("/path")]` | Prefix of every route of the class |
| `[Get("/p")]`, `[Post]`, `[Put]`, `[Delete]`, `[Patch]`, `[Head]`, `[Options]`, `[Query]` | The route of a method |
| `[Route("/p", HttpMethod.X)]` | The same with an explicit method |
| `[Ws("/p")]` | A [WebSocket endpoint](websockets.md) |
| `[RequireAuth(...)]` | [Authentication and roles](authentication.md) |

### Field injection

Fields of type `Request` and `Response`, inherited ones too, are filled in before your method runs:

@sample controller-injection

### Values as parameters

`[NamedParameter]` takes a route or query value, or with `body: true` a property of a JSON body, as a typed parameter:

@sample controller-values

* Route and query values can be strings, numbers, `bool`, enums, `Guid`, dates and times, and their nullable forms. They are always read
  with the invariant culture. Body properties may be of any type `System.Text.Json` can fill.
* A value that does not fit, or a body that is not a JSON object, is answered with `400` before your method runs.
* A missing value gives the parameter its C# default; with `required: true` it is a `400`.
* `[RequireAuth]` and the other interceptors run first, so a refused caller learns nothing about the parameters.

> [!NOTE]
> A **new controller instance is created for every request**, needs a public parameterless constructor and is disposed afterwards if it is
> `IDisposable` or `IAsyncDisposable`. Fields are not shared between requests; keep shared state in `static` members or a service of
> your own.

### Checked at start-up

The server refuses to start, with an `InvalidOperationException` naming the method, if a controller or handler could never work: an
unsupported parameter type, `async void` or a return value, a `static` route method, no public parameterless constructor, two controller
routes taking the same method and path, or a `[StreamBody]` route that wants values from the body.

## A complete resource

List, read, create, update and delete, with the values arriving already typed:

@styles crud

An id that is not a number, or a missing `text`, is answered with `400` before your code runs.

## Route parameters

In both kinds of route a `:name` segment matches one non-empty path segment and its value lands, percent-decoded, in `req.Parameters["name"]`, together with
the query string parameters (`/api/users/7?verbose=1` gives `id` and `verbose`). An encoded slash stays `%2F`. The value is whatever the
client sent: check it before using it in a file path or a query.

## How a path is matched

1. A route whose path is written out wins over one with `:name` segments (`/users/me` before `/users/:id`); among those with segments to
   fill, the one with a literal segment further left wins.
2. The method must match. A `HEAD` request without a `Head` route is served by the `Get` route, without a body.
3. Paths are case-sensitive, and a trailing slash makes no difference. The prefix of a controller and the path of its route are joined
   with exactly one slash, however you write them.
4. If nothing matches: the home page for `/`, then [static files](static-files.md), then embedded resources, then `404`.

## Pitfalls

* A string that already is JSON is sent with `res.JsonText(json)`; `res.Json(...)` serializes objects.
* Between two minimal routes with the same method and path, or a minimal route and a controller route, the minimal one registered first
  wins; the server logs a warning. Names do not tell routes apart: `/items/:id` and `/items/:name` are the same path.
* Handlers must send exactly one response. See [How HSB works](../concepts.md#rules-to-keep-in-mind).
