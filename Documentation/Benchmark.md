# Benchmarks

HSB ships a reproducible benchmark: [`Scripts/benchmark.sh`](../Scripts/benchmark.sh). It builds `Experiments/StressTest`
in Release, starts it on a private port (`HSB_BENCH_PORT`, default 18080), runs a fixed [k6](https://k6.io) load and stores
the result next to the exact environment (git commit, whether the tree was dirty, OS, CPU, .NET and k6 versions) in
[`benchmarks/`](./benchmarks/).

```bash
./Scripts/benchmark.sh [endpoint] [vus] [duration]
./Scripts/benchmark.sh /health 64 10s
```

Requires `dotnet`, `k6` and `curl`. Any endpoint of `Experiments/StressTest` can be measured (`/health`, `/users`,
`/orders-small`, ...). Every run writes `<timestamp>_<endpoint>.env.json` and `.summary.json`; commit them to keep a history.

## Reference results

`GET /health`, 64 virtual users, 10 s, Apple M1 Pro (10 cores), macOS (Darwin 27.2.0 arm64), .NET 10.0.100, Release build.
The raw files, including the exact commit, are in [`benchmarks/`](./benchmarks/).

| | HTTP/1.1 keep-alive (commit `c9a1154`) | One connection per request (commit `221005a`) |
|---|---|---|
| Throughput | **about 6,400 requests/s** | about 2,400 requests/s |
| Latency (median / p95 / max) | 3.3 ms / 33 ms / 110 ms | 9 ms / 30 ms / 77 ms |
| Failed requests | 0% | about 0.3% (connection resets) |

These figures replace the earlier "about 18k req/s" claim, which came from an unrecorded setup and could not be reproduced.

## What limited the number before keep-alive

Until 0.1.0 HSB answered every request with `Connection: Close`, so each request cost a TCP handshake and left a socket in
`TIME_WAIT` on the client. macOS has about 16,000 ephemeral ports and keeps them for ~15 s, so a load generator opening more
than ~500-1000 connections per second eventually reused ports that were still closing and saw *connection reset by peer*
(`ab -n 20000 -c 64` aborted for the same reason after roughly 12,000 requests). The server logged no error: it was the
client/OS limit of the connection-per-request model. With HTTP/1.1 keep-alive (enabled by default, see
`Http.EnableKeepAlive`, `Http.MaxRequestsPerConnection` and `Http.KeepAliveTimeoutSeconds`) the load generator reuses its
connections and neither the resets nor the handshake cost occur.

Compared with the release line before the 0.1.0-alpha security work (commit `d9f87bc`) the one-connection-per-request
throughput was the same, about 2,630 requests/s, while the share of failed checks dropped from 28% to 0.3%.

## Reading results from other machines

Numbers depend on CPU, OS, kernel socket settings, .NET version and the load generator, so compare only runs that have the
same `.env.json` apart from the commit. Do not quote a figure without its environment file.
