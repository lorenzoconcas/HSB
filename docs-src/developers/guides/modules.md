---
title: Modules
section: Guides
order: 60
description: The module system behind the IP filter, authentication and OpenAPI, and how to write your own.
---

# Modules

A module is a class marked `[Module]` with one method marked `[ModuleInvokeMethod]`. HSB finds them by scanning the loaded assemblies.

| Type | When it runs | Examples |
|---|---|---|
| `Global` | Once, at start | |
| `Service` | Once, at start | OpenAPI document and Swagger page |
| `RequestInterceptor` | For every request, before routing | IP allow/ban filter |
| `RequestHandlerInterceptor` | Before a resolved handler is called | Authentication (`[RequireAuth]`) |

The invoke method can take `Request`, `Response`, `Configuration` and, for handler interceptors, the `MethodInfo` of the handler. It returns a
`ModuleExitCode`:

| Code | Effect |
|---|---|
| `Continue` / `Success` | The request goes on to the next module |
| `Error` | Logged, the request goes on |
| `Reject` | The request stops. The module must have sent a response, otherwise the connection is just closed |

All modules of a type run, highest `priority` first; only `Reject` stops the chain.

## Writing one

@sample module-custom

> [!IMPORTANT]
> Only classes in the `HSB.Modules` namespace are enabled by default. A module in your own namespace must be enabled explicitly:
> `config.EnabledModules.Add(typeof(RejectBotsModule).FullName!)`.

## Built-in modules

| Module | Type | What it does |
|---|---|---|
| `Filter` | request interceptor | `BlockMode` allow-list / ban-list from `allowed_ips.txt` / `banned_ips.txt` and `PermanentIpList`. A missing allow-list file refuses everyone except `PermanentIpList` |
| `Authentication` | handler interceptor | Enforces `[RequireAuth]` on routes and `[Ws]` handlers |
| `OpenApi` | service | Builds `/openapi.json` and the Swagger page |
| `FileLister` | request interceptor | Directory listing, only when the process is started with `--listFiles` (development tool) |
