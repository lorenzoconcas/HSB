---
title: HSB for developers
section: Start here
order: 0
description: Guides, reference and recommendations for building, securing and running applications with HSB.
---

<div class="hero">

# HSB for developers

A small, explicit HTTP and WebSocket server for C#. These pages explain how it works, how to build on it, what each setting does and
what we recommend for production.

<div class="cta">
<a class="btn primary" href="quickstart.md">Quick start</a>
<a class="btn" href="concepts.md">How HSB works</a>
<a class="btn" href="api/index.md">API reference</a>
</div>
</div>

## Where to go

<div class="cards">
<a class="card" href="quickstart.md"><b>Quick start</b><span>A running server in five minutes.</span></a>
<a class="card" href="guides/routing.md"><b>Routing</b><span>Minimal routes, controllers and route parameters.</span></a>
<a class="card" href="guides/websockets.md"><b>WebSockets</b><span>Endpoints, broadcast, limits and origin checks.</span></a>
<a class="card" href="guides/authentication.md"><b>Authentication</b><span>Bearer, Basic, API keys, roles.</span></a>
<a class="card" href="guides/security.md"><b>Security</b><span>What is on by default and what to turn on.</span></a>
<a class="card" href="reference/configuration.md"><b>Configuration reference</b><span>Every option with its default value.</span></a>
<a class="card" href="reference/http-behavior.md"><b>HTTP behaviour</b><span>Limits, status codes, keep-alive, what is not supported.</span></a>
<a class="card" href="recommendations/production-checklist.md"><b>Production checklist</b><span>Before you put it on the internet.</span></a>
</div>

## What HSB is, and is not

HSB (*HttpServerBoxed*) implements HTTP/1.1 and WebSocket directly on top of sockets. It does not hide the protocol: you receive a
`Request` and a `Response`, and decide what to do with them.

| It is a good fit for | It is not a fit for |
|---|---|
| Embedded servers and tools that ship an HTTP endpoint | Large applications that need a full ecosystem (identity, data, templating) |
| Small and medium JSON APIs, WebSocket and streaming services | A browser-facing edge on the open internet with no reverse proxy in front (HTTP/3 is also unavailable on macOS) |
| Learning how a web server works, with readable code | Workloads that need a vendor-supported runtime |

> [!NOTE]
> HSB is **pre-1.0**: 0.5 closed the API that 1.0 will freeze ([compatibility rules](reference/compatibility.md)). Until then a release can still change it: pin a tagged release and read the
> [changelog](https://github.com/lorenzoconcas/HSB/blob/main/VERSIONS.md) before upgrading.
