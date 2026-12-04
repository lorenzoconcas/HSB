---
title: HTTP/3
section: Guides
order: 156
description: HTTP/3 over QUIC: what you need, how to turn it on, how browsers find it, and its limits.
---

# HTTP/3

HTTP/3 is HTTP over QUIC, a transport built on UDP that removes the head-of-line blocking of TCP and starts connections faster. As with
[HTTP/2](http2.md), your handlers do not change: the same `Request` and `Response` work on every version.

HTTP/3 is **off by default**. It needs three things:

1. **TLS.** QUIC is always encrypted, so the server needs a certificate (see [TLS](tls.md)).
2. **QUIC support in .NET on your platform.** Linux needs the `libmsquic` package, Windows needs Windows 11 or Server 2022 or later, macOS
   needs the Homebrew package (see [below](#macos)). If the platform has no QUIC, HSB logs a warning at startup and runs without HTTP/3; it
   never fails to start because of it.
3. **UDP open.** The server listens on the HTTPS port number, over UDP (`SslPort`, or `Port` with `SINGLE_PORT`). Open that UDP port in the firewall too.

```csharp
var config = new Configuration { Port = 8080 };
config.SslSettings = new SslConfiguration("cert.p12", "password");   // HTTPS on SslPort (8443), HTTP/3 on UDP 8443
config.Http.Versions = HttpVersions.Http11 | HttpVersions.Http2 | HttpVersions.Http3;
```

`server.Http3Port` is the UDP port while HTTP/3 is running, and 0 otherwise: use it to check that it really started.

## macOS

.NET supports QUIC on macOS only partially, through a library you install yourself. Use it for development, and deploy on Linux or Windows.

```bash
brew install libmsquic
DYLD_FALLBACK_LIBRARY_PATH="$(brew --prefix)/lib" dotnet run
```

The variable is needed every time the application starts, and on macOS clients must connect by host name (`https://localhost:8443/`), not by
IP address: a handshake without SNI fails. HSB loads the certificate with an exportable private key on macOS, which QUIC
requires there.

## How clients find it

Browsers do not start with HTTP/3: they connect with HTTP/1.1 or HTTP/2 first. HSB then adds an `Alt-Svc: h3=":8443"; ma=86400` header to the
responses it sends over TLS, which tells the browser that the same site is available over HTTP/3, and the browser switches for later requests.
`config.Http.Http3.AdvertiseAltSvc` turns the header off and `AltSvcMaxAgeSeconds` sets how long clients remember it.
Test with a client that speaks it directly: `curl --http3-only -k https://localhost:8443/`, or in .NET set `Version = HttpVersion.Version30`
and `VersionPolicy = HttpVersionPolicy.RequestVersionExact`.

## Limits and behaviour

| Setting (`config.Http.Http3`) | Default | Meaning |
|---|---|---|
| `MaxConcurrentStreams` | 100 | Requests in flight per connection; QUIC makes the others wait |
| `IdleTimeoutSeconds` | 60 | An idle connection is closed |
| `MaxStreamAbortsPer10Seconds` | 1000 | A client that keeps aborting requests (the Rapid Reset pattern) is disconnected with `H3_EXCESSIVE_LOAD` |
| `AdvertiseAltSvc`, `AltSvcMaxAgeSeconds` | true, 86400 | The `Alt-Svc` advertisement |

* **Header compression (QPACK)** is used without a dynamic table. The peer cannot reference one, which keeps the implementation simple and removes
  a class of attacks; headers are still Huffman-compressed and common fields use the static table.
* As over HTTP/2, **the request body is buffered completely** before the handler runs (up to `Http.MaxBodySizeBytes`) unless the route
  [streams it](uploads.md#streaming-the-body). The request validation and all
  limits (`MaxHeaders`, `MaxHeaderSizeBytes`, rate limiting) are the same as for HTTP/1.1, and connection-specific headers are removed from responses.
* **WebSockets** still use HTTP/1.1. Server push, priorities and `CONNECT` are not supported.
* **`req.GetSocket()`** throws on HTTP/2 and HTTP/3 requests: they do not arrive on a socket of their own.
