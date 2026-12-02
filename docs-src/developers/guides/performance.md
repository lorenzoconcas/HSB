---
title: Performance tuning
section: Guides
order: 190
description: What HSB measured on a laptop, what costs time, and how to measure your own application.
---

# Performance tuning

## What to expect

`GET /health` (a small JSON object), 64 concurrent clients, an Apple M1 Pro, .NET 10, same machine for server and load generator:

| | Requests/s | Median / p95 latency |
|---|---|---|
| New connection per request | about 2,400 | 9 ms / 30 ms |
| HTTP/1.1 keep-alive | about 6,400 | 3 ms / 33 ms |
| Keep-alive, sessions created only when used | **about 64,000** | 0.8 ms / 1.9 ms |
| `GET /users` (a JSON list), keep-alive | about 37,000 | 1.8 ms / 2.7 ms |

The method and the raw results are in the repository (`Scripts/benchmark.sh`, `Documentation/benchmarks`). Your numbers depend on your hardware and your handlers:
measure with the same script against your application.

## What matters

1. **Persistent connections** (default). Every new connection costs a TCP (and TLS) handshake. Make sure clients and proxies reuse connections
   (`proxy_http_version 1.1;` and an empty `Connection` header in nginx).
2. **Do not touch the session** unless you need it. `req.GetSession()` creates an entry in the server's memory and a cookie.
3. **Compact JSON.** `Json(object)` indents by default; pass `writeIndented: false` or your own options ([Responses](responses.md#json)).
4. **Do not block.** A handler that waits (database, HTTP call) should be `async` and `await`, so threads return to the pool.
5. **Cache static files** with `StaticCacheControl` and rely on the `ETag`; compress at a proxy/CDN rather than per request.
6. **Compression** (`Compression.Enabled`) trades CPU for bandwidth, useful on slow links and large text responses; leave it off for tiny
   responses and for payloads that are already compressed.
7. **Bodies are buffered in memory.** A request body up to `Http.MaxBodySizeBytes` is read before your handler runs, per request: with many
   concurrent uploads memory is `connections × body size`. Lower the limit to what you need.

## Measuring

```bash
./Scripts/benchmark.sh /health 64 10s        # builds Experiments/StressTest, runs k6, stores the result with the environment
```

Edit `Experiments/StressTest` to call your own handler, or point k6 at a running instance. Watch p95 and the failed-request rate, not only the average.
`dotnet-trace collect --profile dotnet-sampled-thread-time -p <pid>` shows where CPU time goes.

## Limits that protect you under load

`Http.MaxConcurrentConnections` (4096), `Http.MaxRequestsPerConnection` (1000), `Http.KeepAliveTimeoutSeconds` (30 s of idle time), rate limiting and
the WebSocket caps all bound the resources a client can take: lower them to what your machine can serve.
