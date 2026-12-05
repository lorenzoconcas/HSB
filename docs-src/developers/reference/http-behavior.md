---
title: HTTP behaviour
section: Reference
order: 20
description: What HSB accepts, what it refuses and with which status, the limits and timeouts, and what is not supported.
---

# HTTP behaviour

## Protocol support

| | |
|---|---|
| HTTP/1.1 | Yes: persistent connections, pipelining, chunked transfer, `Expect: 100-continue`, `HEAD`, ranges, conditional requests |
| HTTP/1.0 | Yes; the connection closes after the response unless the client sends `Connection: keep-alive` |
| HTTP/2 | **Yes, opt-in** (`config.Http.Versions`, see [HTTP/2](../guides/http2.md)): ALPN over TLS, h2c with prior knowledge if allowed |
| HTTP/3 | **Yes, opt-in** (`HttpVersions.Http3`, see [HTTP/3](../guides/http3.md)): QUIC on the HTTPS port (UDP), needs TLS and QUIC support in .NET (Linux with libmsquic, Windows 11 / Server 2022; not macOS) |
| WebSocket (RFC 6455) | Yes, version 13, text and binary, fragmentation, ping/pong, close codes |
| Methods | `GET POST PUT DELETE PATCH HEAD OPTIONS TRACE CONNECT` and `QUERY` ([RFC 10008](https://www.rfc-editor.org/rfc/rfc10008.html)); anything else `400` |
| TLS | TLS 1.2 and 1.3 through .NET; see [TLS](../guides/tls.md) |

## What the parser refuses

The request head is checked before any of your code runs. These are answered by HSB and, except where noted, the connection is closed.

| Condition | Status |
|---|---|
| Malformed request line, header without `:`, whitespace before the colon, line folding, control characters in a value, a bare line feed | `400` |
| `HTTP/1.1` without a `Host` header | `400` |
| Unknown HTTP version | `505` |
| Request line longer than `MaxRequestLineSizeBytes` (8 KB) | `414` |
| More than `MaxHeaders` (100) fields, or a head over `MaxHeaderSizeBytes` (64 KB) | `431` |
| A repeated `Host`, `Content-Length`, `Connection`, `Upgrade`, `Transfer-Encoding` or `Sec-WebSocket-*` header | `400` (other repeated headers are joined with `, `) |
| `Content-Length` that is not plain digits (`+5`, `-1`, `5 5`, `0x5`), or together with `Transfer-Encoding` | `400` |
| `Transfer-Encoding` other than exactly `chunked` | `501` |
| `Expect` other than `100-continue` | `417` |
| Body larger than `MaxBodySizeBytes` (64 MB), or than the limit of a [`[StreamBody]`](../guides/uploads.md#streaming-the-body) route, by `Content-Length` or while reading | `413` |
| A chunk-size line longer than 8 KB, more than 100 trailer lines, a malformed chunk | `400` |
| Headers not complete within `HeaderReadTimeoutSeconds` (15 s, **in total**) | `408` |
| Query, path, cookies beyond the `Security.Validation` limits; backslash or encoded `..` in the path | `400` / `414` |
| `Host` not in `Security.Validation.AllowedHosts` | `403` |

## Limits and timeouts

| What | Default | Option |
|---|---|---|
| Concurrent connections | 4096 (more are closed at once) | `Http.MaxConcurrentConnections` |
| Requests per connection | 1000 | `Http.MaxRequestsPerConnection` |
| Idle time between requests on a connection | 30 s | `Http.KeepAliveTimeoutSeconds` |
| Time to receive the request head | 15 s in total | `Http.HeaderReadTimeoutSeconds` |
| Time between reads of a body | 300 s | `Http.BodyReadTimeoutSeconds` |
| Time a client may accept no data of a response (then the connection, or the HTTP/2 or HTTP/3 stream, is dropped) | 30 s | `Http.WriteTimeoutSeconds` (WebSockets: `WebSockets.IdleTimeoutMilliseconds`) |
| Request body | 64 MB | `Http.MaxBodySizeBytes` |
| Request line / head / header count | 8 KB / 64 KB / 100 | `Http.MaxRequestLineSizeBytes`, `MaxHeaderSizeBytes`, `MaxHeaders` |
| Multipart parts / file / field | 1000 / 2 GB / 1 MB | `Upload.*` |
| Stored sessions | 100,000 | `SessionManager.MaxSessions` |

## Responses

* Every response states its length with `Content-Length`, or uses `Transfer-Encoding: chunked` for streams. `1xx`, `204` and `304` carry no `Content-Length`.
* `Date` and `Last-Modified` (the current time for generated content, the file time for files) are always sent; `Server` is empty unless `CustomServerName` is set.
* `Connection: close` is sent when the connection will not be reused (and `Connection: keep-alive` to an HTTP/1.0 client that asked for it).
* Cookies are written as `Set-Cookie`, one header per cookie. Header values with CR, LF or NUL are refused.
* Status lines use the registered reason phrase for each code.
* `HEAD` responses carry the `GET` headers and no body.
* Error pages (`4xx`, `5xx`) are small HTML pages; `5xx` never contains exception details unless `config.Log.Enabled` is on.
* A WebSocket upgrade answers `101` with the `Sec-WebSocket-Accept` computed from the client's key, and the first allowed subprotocol if one is negotiated.

## Pipelining and persistent connections

Requests are processed one at a time per connection and answered in order. A client may send the next request before reading the previous response;
bytes that arrive early are kept for the next request. The connection is closed after the response when:

* the client sent `Connection: close`, or is HTTP/1.0 without `keep-alive`
* the request was a WebSocket upgrade, or had a malformed head, a rejected body, or was stopped by a middleware without a response
* the handler wrote raw bytes with `Response.Send(byte[])`
* `MaxRequestsPerConnection` was reached, the idle timeout expired, or the server is stopping

## Not supported

* The HTTP/1.1 `Upgrade: h2c` mechanism, server push, HTTP/2 and HTTP/3 priorities, `CONNECT`, 0-RTT and QPACK dynamic tables
* Request `Transfer-Encoding` other than `chunked`; request `Content-Encoding` is passed through undecoded
* Trailer fields (they are read and ignored)
* Multiple byte ranges in one request (the whole file is sent)
* Digest authentication, NTLM, and built-in JWT validation
* Forwarded-header handling (`X-Forwarded-For`, `Forwarded`): `ClientIp` is always the TCP peer
