---
title: Production checklist
section: Recommendations
order: 10
description: What to check before an HSB application is reachable from the internet.
---

# Production checklist

Tick these off before you go live. The ones marked **must** are cheap and prevent the most common incidents.

## Network and TLS

- [ ] **Must:** HTTPS everywhere, either in HSB ([TLS](../guides/tls.md)) or at a reverse proxy ([Hosting](../guides/hosting.md))
- [ ] **Must:** `SslHandler.Native` (never the experimental `Hsb` handler)
- [ ] HSB listens only on the interface the proxy uses (`Address = "127.0.0.1"`)
- [ ] HSTS enabled once HTTPS works for the whole site (`Security.Headers.AddStrictTransportSecurityHeader`)
- [ ] `Security.Validation.AllowedHosts` lists your public names

## Limits

- [ ] **Must:** `Http.MaxBodySizeBytes` is what your API really needs (the default is 64 MB per request, held in memory)
- [ ] `Http.MaxConcurrentConnections` and `MaxRequestsPerConnection` fit the machine
- [ ] Upload route: `Upload.MaxFileSizeBytes`, `MaxConcurrentUploads` and an authenticated route
- [ ] WebSocket: `AllowedOrigins` (or the same-origin default), `MaxConnectionsPerIp`, `MaxMessagesPerSecond`, message size limits
- [ ] Rate limiting at the proxy, or in HSB if clients connect directly ([Security](../guides/security.md#rate-limiting))

## Authentication and secrets

- [ ] **Must:** every non-public route has `[RequireAuth]` (check the list at `/openapi.json` in a test environment)
- [ ] Tokens, keys and passwords come from a secrets store or the environment, not from source code or `SaveToJson` files
- [ ] Login routes are rate limited (no built-in lockout)
- [ ] State-changing routes that rely on cookies have CSRF protection

## Information leakage

- [ ] **Must:** `config.Debug.Enabled` is **false** (it shows exception details to clients)
- [ ] `OpenApiSettings.Mode = Disabled`, or `/openapi.json` and `/api` are protected, if the API is not public
- [ ] `CustomServerName` is empty or generic; error pages do not show versions
- [ ] The static folder contains only files you intend to publish (no `.git`, `.env`, backups); uploads are stored elsewhere

## Operations

- [ ] The process runs as an unprivileged user with the right `WorkingDirectory` (relative paths!)
- [ ] `SIGTERM` stops the server cleanly ([Hosting](../guides/hosting.md#stop-cleanly)) and your orchestrator waits long enough
- [ ] A cheap `/health` route is monitored
- [ ] Logs are collected somewhere (HSB writes to the console, and to a file if you set `Debug.logPath`) and contain request ids, not secrets
- [ ] You watch `Server.OpenConnections` or the proxy's connection count
- [ ] .NET and HSB are updated; you read the changelog before upgrading ([Upgrading](../reference/upgrading.md))

## Test it

- [ ] A load test with your real handlers (`Scripts/benchmark.sh` is a starting point) shows stable latency and no failed requests
- [ ] A restart under load drops no requests (stop the server while the load test runs)
- [ ] You tried the malformed requests your clients should never send (`curl --path-as-is /../etc/passwd`, an oversized body, a slow client)
