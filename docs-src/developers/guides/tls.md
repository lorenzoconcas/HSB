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

## Post-quantum cryptography

HSB has no post-quantum code of its own. With the native handler, TLS is done by .NET on top of the operating system's library, so HSB
negotiates post-quantum algorithms where that platform does, with no change to your application.

| Platform tested with HSB 0.4.1 over TCP | `X25519MLKEM768` key exchange | ML-DSA-65 certificate |
|---|---|---|
| Ubuntu 26.04, OpenSSL 3.5.5, .NET 10.0.15 | Negotiated (TLS 1.3) | Works |
| Ubuntu 24.04, OpenSSL 3.0.13, .NET 10.0.15 | Not available | The certificate does not load |
| macOS 27.2.1, .NET 10.0.0 | Not available: the server stops at TLS 1.2 | The certificate does not load |

Windows has not been tested, and neither has post-quantum key exchange over HTTP/3 (it depends on the TLS library used by msquic).

* **Key exchange comes first.** Traffic recorded today could be decrypted later by a quantum computer; the hybrid `X25519MLKEM768` group
  addresses that. On Linux use OpenSSL 3.5 or later, or terminate TLS in a reverse proxy that supports the group.
* **Certificates are less urgent.** Check that your clients and your certificate authority accept ML-DSA before using it on a public site.
* **HSB cannot require it.** There is no setting that selects the key exchange groups: a client that offers only classical groups is
  still accepted.
* To check a server (the client needs OpenSSL 3.5 or later):
  `openssl s_client -connect example.com:443 -tls1_3 -groups X25519MLKEM768 -brief`
* `System.Security.Cryptography.MLKem.IsSupported` tells whether the platform .NET runs on offers ML-KEM.

## The HSB TLS handler is experimental

`SslHandler.Hsb` is HSB's own TLS 1.2 implementation, written to study the protocol. It is **not finished** (it does not verify record MACs, it uses
RSA key exchange and has had no review) and must not be used on a real network. To use it at all you must set
`AllowExperimentalHsbTls = true`, otherwise the `Server` constructor throws. It will be removed in 0.5; a complete implementation is planned for 2.0.

## Recommendations

* For a public service, put HSB behind a reverse proxy (nginx, Caddy, a cloud load balancer) that handles certificates, renewal and TLS
  settings, and speak plain HTTP to HSB on a private interface. See [Hosting](hosting.md).
* If HSB terminates TLS, keep `UpgradeUnsecureRequests` on and add the [HSTS header](security.md#hsts).
* HTTP/2 ([HTTP/2](http2.md)) and HTTP/3 ([HTTP/3](http3.md)) are available over TLS with the native handler.
