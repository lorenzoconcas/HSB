---
title: Security
section: Guides
order: 140
description: What HSB protects by default, what you have to turn on, and what stays your responsibility.
---

# Security

## On by default

| Protection | Details |
|---|---|
| Strict request parser | Rejects malformed heads, `Transfer-Encoding` tricks, duplicate `Content-Length`, bare line feeds, invalid versions; see [HTTP behaviour](../reference/http-behavior.md) |
| Limits | Head 64 KB, 100 headers, body 64 MB, 4096 concurrent connections, 15 s to send the headers, 1000 requests per connection |
| Slow-client defence | The header deadline is a total time; idle persistent connections are closed after 30 s |
| Response headers | `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer` |
| Request validation | Path ≤ 2048 characters, query ≤ 4096 characters and 128 parameters, ≤ 64 cookies, no backslash or encoded `..` in the path |
| Safe static files | Resolved inside the folder; no directory listing |
| Safe errors | `5xx` pages show no exception text unless `config.Log.Enabled` is on; messages are HTML-encoded |
| Header injection | A header value containing a line break throws instead of being sent |
| Cross-site WebSocket hijacking | Same-origin only unless you configure origins |
| Sessions | Random 128-bit ids, `HttpOnly`, `SameSite=Lax`, bounded store |

## Turn on what your deployment needs

@sample security

### Rate limiting

A token bucket per client IP: `PermitLimit` requests refill every `RefillPeriodSeconds`, with `BurstLimit` as the bucket size. Over the limit the
answer is `429` with `Retry-After` and, when `AddResponseHeaders` is on, `X-RateLimit-*` headers. It is **off** by default because the right
numbers depend on your application, and the key is the TCP peer address: behind a reverse proxy every user shares the proxy's address,
so rate limit at the proxy as well, or not at all in HSB.

### Host validation

`Security.Validation.AllowedHosts` refuses requests whose `Host` is not on the list (`403`). It defends against host-header attacks (password-reset
poisoning, cache poisoning) when your application builds links from the `Host` header.

### HSTS

`AddStrictTransportSecurityHeader` tells browsers to use HTTPS only for a year. Turn it on once the whole site works over HTTPS, because it is hard to undo.

## What stays your job

* **Validate input.** HSB parses requests, it does not know your data. Check sizes, formats and ranges, and use parameterized queries.
* **Encode output.** HTML built from user text must be encoded; JSON responses should say `application/json`.
* **Authorization.** `[RequireAuth]` proves who the caller is and a role; deciding what *this* caller may see is application logic.
* **CSRF.** Cookies are sent by browsers on cross-site requests (`SameSite=Lax` covers the common cases). For state-changing routes that rely on
  cookies, require a token or a custom header.
* **Secrets.** Do not log tokens or passwords, and do not put them in URLs.
* **Dependencies and the host.** Keep .NET updated and run the process as an unprivileged user.

See the [production checklist](../recommendations/production-checklist.md).
