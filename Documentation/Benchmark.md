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

## Reference result

`GET /health`, 64 virtual users, 10 s, one new TCP connection per request:

| | |
|---|---|
| Machine | Apple M1 Pro, 10 cores, macOS (Darwin 27.2.0 arm64) |
| Runtime | .NET 10.0.100, Release build, commit `221005a` |
| Throughput | about 2,400-2,600 requests/s |
| Latency | median 9 ms, p95 30 ms, max 77 ms |
| Failed requests | about 0.3% (connection resets, see below) |

The raw files are in [`benchmarks/`](./benchmarks/). These figures replace the earlier "about 18k req/s" claim, which came
from an unrecorded setup and could not be reproduced.

## What limits the number

HSB answers every request with `Connection: Close`, so each request costs a TCP handshake and leaves a socket in
`TIME_WAIT` on the client. macOS has about 16,000 ephemeral ports and keeps them for ~15 s, so a load generator that opens
more than ~500-1000 connections per second eventually reuses ports that are still closing and sees *connection reset by
peer*. `ab -n 20000 -c 64` aborts for the same reason after roughly 12,000 requests. The server logs no error in that case:
this is the client/OS limit of the connection-per-request model, not a server fault. HTTP/1.1 keep-alive is not implemented yet;
it is the main lever for higher numbers and is tracked for a future release.

Compared with the previous release line (commit `d9f87bc`, before the 0.1.0-alpha security work) throughput is the same,
about 2,630 requests/s, while the share of failed checks dropped from 28% to 0.3%.

## Reading results from other machines

Numbers depend on CPU, OS, kernel socket settings, .NET version and the load generator, so compare only runs that have the
same `.env.json` apart from the commit. Do not quote a figure without its environment file.
