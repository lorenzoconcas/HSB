---
title: TLS and HTTPS
section: Guides
order: 150
description: Serve HTTPS with a certificate, redirect HTTP, and what the experimental HSB TLS handler is.
---

# TLS and HTTPS

HSB can serve HTTPS itself, using the TLS implementation of .NET, or you can terminate TLS in a reverse proxy.

@sample tls

| Setting | Meaning |
|---|---|
| `new SslConfiguration(path, password)` | A `.p12` / `.pkcs12` certificate with its private key |
| `PortMode` | `DUAL_PORT`: HTTP on `Port` and HTTPS on `SslPort`. `SINGLE_PORT`: HTTPS only on `Port` |
| `UpgradeUnsecureRequests` | Plain HTTP requests receive a redirect to the HTTPS address |
| the `SslConfiguration(path, password, tlsVersions, ...)` constructor | The protocol versions to accept; TLS 1.0 and 1.1 are refused |
| `UseDebugCertificate` | Creates a self-signed certificate for `localhost` with OpenSSL, for development only |
| `SslHandler` | `Native` (default) or `Hsb` |

With a certificate you must still decide where certificate renewal happens. The `.p12` is loaded when the server starts: restart (or
`Stop()` and create a new server) after renewing.

## The HSB TLS handler is experimental

`SslHandler.Hsb` is HSB's own TLS 1.2 implementation, written to study the protocol. It is **not finished** (it does not verify record MACs, it uses
RSA key exchange and has had no review) and must not be used on a real network. To use it at all you must set
`AllowExperimentalHsbTls = true`, otherwise the `Server` constructor throws. A complete, production-grade implementation is planned for 0.2.

## Recommendations

* For a public service, put HSB behind a reverse proxy (nginx, Caddy, a cloud load balancer) that handles certificates, renewal and TLS
  settings, and speak plain HTTP to HSB on a private interface. See [Hosting](hosting.md).
* If HSB terminates TLS, keep `UpgradeUnsecureRequests` on and add the [HSTS header](security.md#hsts).
* HTTP/2 and HTTP/3 are not supported yet (planned for 0.3 and 0.4); browsers use HTTP/1.1 with your server.
