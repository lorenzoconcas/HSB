---
title: WebSockets
section: Guides
order: 70
description: WebSocket endpoints, broadcast, authentication, origin checks and the limits that protect a connection.
---

# WebSockets

An endpoint is a path plus a handler that registers callbacks on the new `WebSocketConnection`.

## A minimal endpoint

@sample ws-minimal

| Callback | When |
|---|---|
| `OnOpen` | After the handshake has been accepted |
| `OnMessage` | For every complete text or binary message (fragments are reassembled for you) |
| `OnClose` | Once, when the connection ends for any reason |
| `OnError` | When the runtime intercepts an error on the connection |

Every callback exists as an `Action` and as an `async` `Func<Task>`; `Send` has an `async` twin, `SendAsync`.

## In a controller

`[Ws]` works like `[Get]`. The route is the controller prefix plus the path (`/realtime/chat`).

@sample ws-controller

`Broadcast(...)` sends to every connection on the same endpoint, `BroadcastExceptSelf(...)` to everyone else.

> [!TIP]
> `socket.Request` and `socket.Response` give you the handshake request: its headers, query string and cookies.
> `socket.Query` and `socket.Headers` are shortcuts.

## Sending from outside a connection {#sending-from-outside}

Often the news does not come from a socket: a file was uploaded, a job finished. `config.WebSocket(...)` returns the endpoint; for a
`[Ws]` controller ask for it with `config.GetWebSocketEndpoint(path)`, where the path is the full one, prefix included:

@sample ws-outside

`BroadcastAsync` sends to every open connection of the endpoint and drops the ones that fail. Answering first, as above, keeps a slow
listener from delaying the caller.

## A room, in either style

Everyone connected to `/room/live` receives what anyone says:

@styles room

## Authentication

`[RequireAuth]`, on a `[Ws]` method or on the handler given to `config.WebSocket(...)`, is enforced **during the handshake**: an anonymous client gets `401` (or `403` for a missing role) instead of a socket.

@sample ws-auth

Browsers cannot set an `Authorization` header on a WebSocket. For browser clients authenticate with a cookie, or enable a
[custom validator](authentication.md#custom-validation) that reads a short-lived, single-use token from the query string
(`socket.Query` / `req.Parameters`); do not put long-lived secrets in a URL, it ends up in logs.

## Which origins may connect

Browsers always send an `Origin` header with a WebSocket handshake, and a page on *any* site can open a socket to your server using the
visitor's cookies (cross-site WebSocket hijacking). HSB closes that door by default:

* With no `AllowedOrigins` and no global [CORS](cors.md) policy, a browser handshake is accepted only from **the same origin**
  (the `Origin` host and port equal the `Host` header).
* `AllowedOrigins` lists the origins allowed; `ValidateOriginWithCors` (default on) also applies `Cors`.
* Clients that send no `Origin` (native apps, scripts) are not affected by the origin policy.

@sample ws-origins

`AllowAnyOrigin = true` restores "everyone", which is only reasonable for sockets that do not use cookies or any ambient authority.

## Limits

| Option | Default | Effect when exceeded |
|---|---|---|
| `MaxFramePayloadBytes` / `MaxMessagePayloadBytes` | 64 KB / 256 KB | Close `1009` |
| `MaxMessagesPerSecond` | 200 | Close `1008` |
| `MaxControlFramesPerSecond` | 20 | Close `1008` (ping floods) |
| `MaxConnectionsPerEndpoint` / `MaxConnectionsTotal` | 1000 / 10000 | Handshake refused (`429` / `503`) |
| `MaxConnectionsPerIp` | unlimited | Handshake refused (`429`) |
| `IdleTimeoutMilliseconds`, `HeartbeatIntervalMilliseconds` | 60 s, 15 s | The server pings idle clients and closes silent ones |

Protocol errors close with `1002` (unmasked client frame, bad opcode, ...) and invalid UTF-8 in a text message with `1007`.
The handshake must be a `GET` with `Sec-WebSocket-Version: 13`.

## Advice

* **Send from one place.** `Send` writes to the socket directly and blocks until the data is accepted; a client that never reads
  can stall `Broadcast`. Keep messages small and cap `MaxConnectionsPerEndpoint`.
* **Do not trust messages.** Validate the size and shape of what arrives, as for any request body.
* **Prefer `async` callbacks** when you call into slow services, so the connection loop is not held up.
* **Behind a proxy**, forward the `Upgrade` and `Connection` headers and raise the proxy's read timeout above `HeartbeatIntervalMilliseconds`,
  see [Hosting](hosting.md).
