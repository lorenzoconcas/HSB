---
title: CORS
section: Guides
order: 130
description: Allow browsers on other origins to call your API, with preflight handling done for you.
---

# CORS

Browsers refuse to let a page read responses from another origin unless the server allows it. Set one policy for the whole server:

@sample cors

How HSB applies it:

| Request | Result |
|---|---|
| No `Origin` header (same-origin pages, curl, other servers) | Not a cross-origin request: always allowed, no CORS headers added |
| `Origin` in the allowed list | Allowed; the response gets `Access-Control-Allow-Origin: <that origin>`, `Vary: Origin` and `Access-Control-Expose-Headers` |
| `Origin` not in the list | `403 CORS not allowed`; the browser blocks the call |
| Preflight (`OPTIONS` with `Access-Control-Request-Method`) | Answered by HSB with `204`, `Access-Control-Allow-Methods`, `-Headers` and `Access-Control-Max-Age: 600`; no route needed |
| Method or header not in the lists | `403` |

* An **empty list means "everything"**: `new Cors()` allows any origin, method and header, and answers `Access-Control-Allow-Origin: *`. `"*"` as an entry does the same.
* Header names are matched ignoring case (browsers send them in lower case); origins and methods must match exactly.
* Credentials (`Access-Control-Allow-Credentials`) are not sent. Browsers do not allow `*` together with credentials anyway; list explicit origins.
* The same policy is used by the [WebSocket origin check](websockets.md#which-origins-may-connect).

> [!TIP]
> If your page and API are on the same origin (HSB serves both), you do not need CORS at all. Leave `GlobalCors` unset.

CORS protects users' browsers, it is not an access control for your API: curl ignores it. Use [authentication](authentication.md) for that.
