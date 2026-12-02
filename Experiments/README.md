# Experiments

Prototypes and tools that are **not** part of the shipped library. They are not run by CI.

| Folder | What it is |
|--------|------------|
| `StressTest/` | Realistic server (health, JSON, uploads, streaming, WebSocket) used by `Scripts/benchmark.sh` and the k6 scripts in `Scripts/stresser/` |
| `TLSImpl/` | Notes and prototypes for the custom TLS stack, the starting point for the finished implementation planned for 0.2 |
| `CORS/`, `Requestio/`, `WebSockets/` | Small manual test beds for CORS, raw requests and WebSocket clients; superseded by the automated tests in `Tests/HSB.Tests` for everything they covered |
