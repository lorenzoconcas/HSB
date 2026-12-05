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

## Logging in with a session {#logging-in-with-a-session}

A browser application usually logs in once and is then recognised by its cookie. The session cookie plays the part of the token: there is
nothing else to generate or to send. What the session has to remember is **who the visitor is**.

`[RequireAuth]` does not look into sessions by itself (`AuthType.Bearer` only reads the `Authorization` header). You connect the two with a
[custom validator](authentication.md#custom-validation), which reads the session and returns the identity, or `null`:

@sample login-setup

Then the login stores the user, the protected routes ask for `AuthType.Custom`, and the logout ends the session:

@styles login

1. **Login.** Check the password, then call `req.RegenerateSession()` and write the user into the session it returns. The visitor gets a new
   id, so one that somebody planted or saw before the login opens nothing. Attributes already there, a cart for instance, are kept.
2. **Protected routes.** The validator runs for each request; `req.GetAuthContext()` gives the identity it returned. For roles, save them at
   login too and set `Roles` on the `AuthContext`.
3. **Logout.** `req.DestroySession()` removes the session from the server and tells the browser to delete the cookie. A copy of the old
   cookie is refused.

Call both before sending the response. From a terminal, `curl` keeps the cookie in a file:

```bash
curl -c jar -H "Content-Type: application/json" -d '{"username":"ada","password":"correct horse"}' http://localhost:8080/account/login
curl -b jar http://localhost:8080/account/me
```

`MyUsers.PasswordIsRight` stands for your user store: keep a salted, slow hash of each password (PBKDF2 with
`Rfc2898DeriveBytes.Pbkdf2`, for example), never the password itself, and [limit the rate](security.md#rate-limiting) of the login route.

## Example: a cart

@styles cart

## Advice

* Use sessions for small things (a CSRF token, a wizard step). Keep data that must survive restarts in a database.
* Change the session id when the visitor logs in (`req.RegenerateSession()`), and end the session on logout (`req.DestroySession()`).
* For APIs, prefer [Bearer tokens](authentication.md) to cookies; they avoid CSRF and do not need server memory.
* If your pages are served over HTTPS only, terminate TLS in HSB or tell the proxy to forward the scheme, so the cookie gets `Secure`.
