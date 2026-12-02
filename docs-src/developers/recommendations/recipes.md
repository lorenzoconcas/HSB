---
title: Recipes
section: Recommendations
order: 20
description: Small, tested solutions to common needs: JSON errors, client IP behind a proxy, progress over WebSocket.
---

# Recipes

Every recipe below is compiled and exercised by the test suite of the repository.

## One JSON error format for every failure

An unhandled exception becomes a `500` page. A middleware can turn it into JSON with an id that you also write to your logs, without leaking
the exception to the client:

@sample recipe-errors

For expected failures (not found, invalid input) return the status yourself with `res.Json(new { error = "..." }, 404)` so that clients see the same shape.

## The real client IP behind a proxy

HSB's `ClientIp` is the proxy. Read `X-Forwarded-For` only when the request really comes from a proxy you operate, and keep the result
in the request items:

@sample recipe-forwarded

Use the value from `Items` in your code. Note that HSB's own rate limiter and IP filter keep using the TCP address.

## Progress and notifications over WebSocket

`config.WebSocket(...)` returns the endpoint, and the endpoint can broadcast from anywhere (a background job, a timer, another request):

@sample recipe-progress

## Protect a download

Put `[RequireAuth]` on a controller method and send the file with `SendFile`: the `ETag`, `Range` and conditional-request handling of
[static files](../guides/static-files.md) apply to it too, so large downloads can resume.

@sample recipe-download

## Checklist for new code

* Does every path through the handler send exactly one response?
* Is every value taken from the request validated before it is used in a path, a query, an HTML page or a header?
* Is the route protected, and does it need a role?
* What is the biggest body it accepts, and is that limit configured?
