---
title: Authentication and authorization
section: Guides
order: 120
description: Protect routes and WebSocket endpoints with bearer tokens, API keys, basic credentials or your own check, and restrict them by role.
---

# Authentication and authorization

`[RequireAuth]` on a controller method makes HSB check the request before your code runs. A request without valid credentials gets
`401 Unauthorized` (with a `WWW-Authenticate` challenge); a valid caller without the required role gets `403 Forbidden`.

## 1. Register identities

@sample auth-setup

`config.Authentication` holds the settings and `config.Credentials` the identities. To register or revoke one while the server runs (a login
endpoint, for instance) use `req.Credentials`.

| Scheme | Credential sent by the client | Enabled by default |
|---|---|---|
| Bearer | `Authorization: Bearer <token>` | yes |
| Basic | `Authorization: Basic <base64(user:password)>` | no (`EnableBasic`) |
| API key | `X-API-KEY: <key>` (the header name is configurable) | no (`EnableApiKey`) |
| Custom | whatever your validator reads | no (`EnableCustom`) |

An identity is a name plus roles and optional claims: `AddBearerToken(token, username, roles, claims)`, `AddApiKey(...)`, `AddBasicUser(user, password, roles)`.

### Token lifetime {#token-lifetime}

A bearer token is accepted for **24 hours** after it is registered; then the client gets `401` and has to log in again.

| To get | Write |
|---|---|
| Another default for the server | `config.Credentials.BearerTokenLifetime = TimeSpan.FromHours(1)` |
| A lifetime for one token | `AddBearerToken(token, username, roles, lifetime: TimeSpan.FromMinutes(15))` |
| A token that never expires | `lifetime: Timeout.InfiniteTimeSpan` |

* The period starts when the token is registered and is not extended by use. Registering the token again starts a new one.
* `req.GetAuthContext()!.ExpiresAt` tells when the caller's token stops being accepted.
* `RemoveBearerToken` revokes a token at once, for a logout for instance.
* A WebSocket is checked at the handshake: a connection that is already open is not closed when the token expires.
* API keys and Basic users do not expire; remove them when they must stop working.

## 2. Protect routes

@sample auth-controller

* `AuthType` is a set of flags: `AuthType.Bearer | AuthType.ApiKey` accepts either.
* `Roles = [...]` means *any of these roles*.
* `req.GetAuthContext()` returns the caller (`Username`, `Roles`, `Claims`, `AuthType`).
* Minimal routes are protected with the same attribute, written on the lambda:

@sample auth-minimal

* `[RequireAuth]` on a `[Ws]` method protects the WebSocket handshake too ([WebSockets](websockets.md)).

## The caller and its roles

Without a valid token these routes answer `401`; the second also answers `403` to a caller who is not an `admin`:

@styles roles

## Custom validation

When credentials do not fit the built-in schemes (a signed JWT, a session lookup, a mutual-TLS check) supply a validator. It returns the
identity of the caller, or `null` to refuse:

@sample auth-custom

To recognise a visitor who logged in through a web page by the session cookie, see
[Logging in with a session](sessions.md#logging-in-with-a-session).

Put `AuthType.Custom` in the `[RequireAuth]` of the routes that accept it. HSB has no built-in JWT validation: verify the signature, expiry and
audience with a maintained library inside your validator.

## Things to know

> [!IMPORTANT]
> Settings and identities belong to one `Configuration`, so two servers in the same process do not accept each other's tokens. To share them,
> say so: `second.Credentials = first.Credentials;`.

* Tokens, API keys and passwords live in memory, in plain text. Load them from a secrets store at start-up; do not hard-code them.
* Comparison of Basic passwords is constant-time. There is **no lockout** after failed attempts: enable
  [rate limiting](security.md#rate-limiting) for the login routes.
* Always send credentials over HTTPS (terminate TLS in HSB, or at a proxy you control).
* Generate tokens with a cryptographically secure source: `Convert.ToHexString(RandomNumberGenerator.GetBytes(32))`.
