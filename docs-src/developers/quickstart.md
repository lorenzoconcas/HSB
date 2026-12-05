---
title: Quick start
section: Start here
order: 10
description: Install HSB, run a server and add your first routes.
---

# Quick start

## Requirements

* .NET 10 SDK
* The ASP.NET Core runtime on the machines that run your program (it comes with the SDK)

## Add HSB to a project

HSB is a [NuGet package](https://www.nuget.org/packages/HSB). While it is in beta, ask for pre-release versions:

```bash
dotnet new console -o MyApp
cd MyApp
dotnet add package HSB --prerelease
```

To work from the source instead, to try changes not released yet or to modify HSB, clone the repository and reference the project:

```bash
git clone https://github.com/lorenzoconcas/HSB.git
dotnet add reference ../HSB/HSB/HSB.csproj       # from the folder of your project
```

## A first server

@sample quickstart-hello

Run it with `dotnet run` and open `http://localhost:8080/`. `Start()` blocks until the server is stopped; to start HSB inside another
program (a test, a desktop application) use `StartAsync()` and `Stop()` instead, see [Testing your application](guides/testing.md).

> [!TIP]
> `Port = 0` is not "pick any port": HSB chooses a random port between 1024 and 65535 and tells you which one. For tests,
> pick a free port yourself (see [Testing](guides/testing.md)).

## The same route in two styles

Routes can be written as **minimal routes** on the `Configuration`, or as methods of a **controller**. Pick the style you like:
the examples marked with this switch, here and in the guides, follow your choice.

@styles hello

Controllers are found on their own: it is enough that the class is in your project. `GET /hello?name=Ada` answers `Hello, Ada`.

Examples leave out the `using` lines. These cover almost all of them:

```csharp
using HSB;
using HSB.Routing;                  // [Controller], [Get], [NamedParameter]
using HSB.Auth;                     // [RequireAuth], AuthType
using HSB.Components.WebSockets;    // WebSocketConnection
using HSB.OpenApi.Attributes;       // [ApiSummary], [ApiResponse]
```

## What you get without configuring anything

* HTTP/1.1 with persistent connections, pipelining and `Expect: 100-continue`
* A strict request parser with size and time limits
* Security headers (`nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy`) and request validation
* Static files from `StaticFolderPath`, when you set it, with `ETag`, `Range` and conditional requests

## Next steps

1. [How HSB works](concepts.md): the life of a request, and the vocabulary used everywhere else.
2. [Routing](guides/routing.md) and [Controllers](guides/routing.md#controllers) for your first API.
3. [Configuration](guides/configuration.md) to change ports, limits and behaviour.
4. [Security](guides/security.md) and the [production checklist](recommendations/production-checklist.md) before you deploy.
