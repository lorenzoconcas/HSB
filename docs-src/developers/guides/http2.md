---
title: HTTP/2
section: Guides
order: 155
description: Turn on HTTP/2, how the version is chosen, what it changes for your handlers, and its limits.
---

# HTTP/2

HTTP/2 lets a client send many requests at once over a single connection, with compressed headers. Your handlers do not change:
`Request` and `Response` look the same whichever version the client speaks, and one server can serve both on the same port.

HTTP/2 is **off by default** in 0.3. Switch it on in the configuration:

```csharp
var config = new Configuration { Port = 8080 };
config.Http.Versions = HttpVersions.Http11 | HttpVersions.Http2;
config.SslSettings = new SslConfiguration("cert.p12", "password");   // browsers only use HTTP/2 over TLS
```

## How the version is chosen

* **Over TLS** the client and the server agree with ALPN, during the TLS handshake. A client that does not speak HTTP/2 simply gets
  HTTP/1.1 from the same port. This needs the native TLS handler (`SslHandler.Native`, the default): the experimental HSB handler has no
  ALPN and always serves HTTP/1.1.
* **Without TLS** browsers never use HTTP/2. HSB can still accept it from tools and proxies that start the connection with the HTTP/2
  preface ("prior knowledge", also called h2c) if you set `config.Http.AllowCleartextHttp2 = true`. Leave it off unless you need it:
  a client of an untrusted network gains nothing from it.
* `HttpVersions.Http11` cannot be removed; it is the fallback every client understands.

## What changes for your code

Nothing in the API, but a few things are worth knowing:

* **The request body is buffered completely before your handler runs** (up to `Http.MaxBodySizeBytes`, in total for the connection).
  Large uploads work, but a handler cannot start reading a body that is still arriving. Bodies over the limit are answered with `413`.
* **Header names are lowercase** and the headers HTTP/2 forbids (`Connection`, `Keep-Alive`, `Transfer-Encoding`, `Upgrade`) are not sent;
  HSB removes them for you. Your code can keep setting `Content-Type`, cookies, CORS headers and so on.
* **Streaming responses, Server-Sent Events, compression, ranges and static files** work as they do over HTTP/1.1.
* **WebSocket** connections still use HTTP/1.1 (a browser opens a separate connection for them).
* A request can be **cancelled by the client** at any moment. Writing to a cancelled response throws `IOException`, which ends your handler.
* `CONNECT`, server push and HTTP/2 priorities are not supported. See also [HTTP/3](http3.md).

## Limits and protection

Every setting is in `config.Http.Http2` and in the [configuration reference](../reference/configuration.md).

| Setting | Default | Why |
|---|---|---|
| `MaxConcurrentStreams` | 100 | Requests a client may have in flight; more are refused with `REFUSED_STREAM` |
| `InitialStreamWindowSizeBytes` / `ConnectionWindowSizeBytes` | 1 MiB / 4 MiB | Flow control: how much a client may send before HSB acknowledges |
| `MaxFrameSizeBytes` | 16384 | Largest frame accepted |
| `MaxHeaderBlockBytes` | 128 KiB | Cuts off a header block that never ends (CONTINUATION flood) |
| `MaxStreamResetsPer10Seconds` | 1000 | Stops the Rapid Reset attack (open a stream, cancel it, repeat) |
| `MaxControlFramesPer10Seconds` | 10000 | Stops floods of PING, SETTINGS, PRIORITY, WINDOW_UPDATE and empty DATA frames |

A connection that exceeds an abuse limit is closed with `GOAWAY ENHANCE_YOUR_CALM`. Streams that were reset by the client keep counting
against `MaxConcurrentStreams` until their handler has actually finished, so cancelling does not buy a client extra work.
The request headers, the size limits (`MaxHeaders`, `MaxHeaderSizeBytes`) and the rate limiter of the [security options](security.md) apply to
HTTP/2 requests exactly as to HTTP/1.1 ones.

## Testing it

`curl --http2-prior-knowledge http://localhost:8080/` talks to a server with `AllowCleartextHttp2`, and `curl --http2 -k https://localhost:8443/`
negotiates it over TLS. In .NET, set `Version = HttpVersion.Version20` and `VersionPolicy = HttpVersionPolicy.RequestVersionExact` on the request.
