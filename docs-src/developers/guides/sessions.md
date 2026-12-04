---
title: Sessions
section: Guides
order: 110
description: Per-visitor state kept on the server, and what the session cookie looks like.
---

# Sessions

A session stores values on the server for one visitor, identified by the cookie `hsbst`.

@sample sessions

* **Created on first use.** `req.GetSession()` creates the session when the request has no valid cookie, and adds the cookie to the
  response. Requests that never ask for a session cost nothing and set no cookie. Call it **before** you send the response.
* **The cookie** has a 128-bit random value, `HttpOnly`, `SameSite=Lax`, `Path=/`, an expiry of one day (`config.SessionLifetime`),
  and `Secure` when the request came over TLS.
* **One store per server**: another `Server` in the same process does not see these sessions unless you assign it the same store
  (`second.Sessions = first.Sessions;`). Browsers do not separate cookies by port, so two servers with separate stores on the same host
  name replace each other's `hsbst` cookie.
* **Where it lives**: in the memory of the process. Sessions are lost when the server restarts and are not shared between several
  instances behind a load balancer (use a sticky session, or keep the state in a database or a signed token instead).
* **Bounded**: at most 100,000 sessions are stored (`config.Sessions.MaxSessions`). Expired sessions are removed automatically.
  When the store is full a new visitor gets a session that lives for the one request and receives no cookie.
* `GetAttribute<T>(name)` returns `default` for a missing key and `SetAttribute(name, value)` overwrites.

## Example: a cart

@styles cart

## Advice

* Use sessions for small things (a CSRF token, a wizard step). Keep data that must survive restarts in a database.
* Regenerate state after login: store the identity in a **new** session, never reuse one that existed before the user authenticated.
* For APIs, prefer [Bearer tokens](authentication.md) to cookies; they avoid CSRF and do not need server memory.
* If your pages are served over HTTPS only, terminate TLS in HSB or tell the proxy to forward the scheme, so the cookie gets `Secure`.
