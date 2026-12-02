---
title: Hosting and deployment
section: Guides
order: 180
description: Run HSB as a service, in Docker or behind nginx, and stop it cleanly.
---

# Hosting and deployment

## Stop cleanly

`server.Start()` blocks until `Stop()` is called. Docker and systemd send `SIGTERM`; give the server time to finish requests in progress:

@sample hosting-sigterm

`Stop` closes the listeners, drops idle persistent connections and WebSockets, lets running requests finish (their responses say
`Connection: close`) and force-closes whatever is left after the drain timeout.

## Behind a reverse proxy

Most deployments put nginx, Caddy, Traefik or a cloud load balancer in front. It terminates TLS, serves certificates, can compress and cache,
and gives you one public entry point.

```nginx
map $http_upgrade $connection_upgrade {
    default upgrade;
    ''      close;
}

server {
    listen 443 ssl;
    server_name api.example.com;

    location / {
        proxy_pass http://127.0.0.1:8080;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $remote_addr;
        proxy_set_header X-Forwarded-Proto $scheme;

        # WebSockets
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection $connection_upgrade;
        proxy_read_timeout 120s;      # longer than WebSocketOptions.HeartbeatIntervalMilliseconds

        # streamed responses (NDJSON, logs)
        proxy_buffering off;
    }
}
```

What changes when HSB is behind a proxy:

| Topic | Effect |
|---|---|
| `Request.ClientIp` | The proxy's address. HSB does **not** read `X-Forwarded-For`: read it yourself in a middleware, and only trust it when the request really comes from your proxy |
| Rate limiting, IP filter | Work on the proxy's address too. Rate limit at the proxy instead |
| `Security.Validation.AllowedHosts` | The `Host` is whatever the proxy forwards: set `proxy_set_header Host $host` and list your public name |
| Session cookie `Secure` flag | Added only when the connection to HSB is TLS: behind a TLS-terminating proxy, set `Secure` yourself on cookies you create |
| HTTPS redirects | Do them in the proxy. `UpgradeUnsecureRequests` is for when HSB itself serves TLS |
| WebSocket origin | The `Origin` is the browser's, the `Host` forwarded by the proxy must match it for the same-origin default to work |

Bind HSB to the loopback or a private interface so that it is reachable only through the proxy (`Address = "127.0.0.1"`).

## Docker

```dockerfile
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish MyApp/MyApp.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "MyApp.dll"]
```

Listen on `Address = ""` (any) inside a container, and publish the port with `docker run -p 8080:8080`. Handle `SIGTERM` as shown above so
`docker stop` does not wait for the kill timeout.

## systemd

```ini
[Unit]
Description=My HSB application
After=network.target

[Service]
WorkingDirectory=/opt/myapp
ExecStart=/usr/bin/dotnet /opt/myapp/MyApp.dll
Restart=on-failure
User=myapp
# ports below 1024 need this, or put a proxy in front
AmbientCapabilities=CAP_NET_BIND_SERVICE
TimeoutStopSec=20

[Install]
WantedBy=multi-user.target
```

`WorkingDirectory` matters: a relative `StaticFolderPath`, `TempPath` and the generated `openapi.json` are relative to it.

## Health checks

Expose a cheap route (`config.Get("/health", ...)` returning `200`) and point your orchestrator at it. Keep it free of authentication and of
calls to slow dependencies unless you want the instance restarted when they fail.
