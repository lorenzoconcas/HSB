---
title: Hosting e deploy
section: Guides
order: 180
description: Eseguire HSB come servizio, in Docker o dietro nginx, e fermarlo in modo pulito.
---

# Hosting e deploy {#hosting-and-deployment}

## Fermare in modo pulito {#stop-cleanly}

`server.Start()` blocca finché non viene chiamato `Stop()`. Docker e systemd inviano `SIGTERM`; dai al server il tempo di finire le richieste in corso:

@sample hosting-sigterm

`Stop` chiude i listener, lascia cadere le connessioni persistenti inattive e i WebSocket, fa terminare le richieste in esecuzione (le loro
risposte dicono `Connection: close`) e chiude di forza ciò che resta dopo il timeout di svuotamento.

## Dietro un reverse proxy {#behind-a-reverse-proxy}

La maggior parte dei deploy mette davanti nginx, Caddy, Traefik o un load balancer cloud. Termina il TLS, gestisce i certificati, può comprimere
e fare cache, e ti dà un unico punto di ingresso pubblico.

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

        # WebSocket
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection $connection_upgrade;
        proxy_read_timeout 120s;      # più lungo di WebSockets.HeartbeatIntervalMilliseconds

        # risposte in streaming (NDJSON, log)
        proxy_buffering off;
    }
}
```

Cosa cambia quando HSB sta dietro un proxy:

| Argomento | Effetto |
|---|---|
| `Request.ClientIp` | È l'indirizzo del proxy. HSB **non** legge `X-Forwarded-For`: leggilo tu in un middleware, e fidati solo quando la richiesta arriva davvero dal tuo proxy |
| Rate limiting, filtro IP | Anche questi lavorano sull'indirizzo del proxy. Meglio limitare sul proxy |
| `Security.Validation.AllowedHosts` | L'`Host` è quello che il proxy inoltra: imposta `proxy_set_header Host $host` ed elenca il tuo nome pubblico |
| Flag `Secure` del cookie di sessione | Aggiunto solo quando la connessione verso HSB è TLS: dietro un proxy che termina il TLS, imposta tu `Secure` sui cookie che crei |
| Redirect a HTTPS | Falli nel proxy. `UpgradeUnsecureRequests` serve quando è HSB a servire TLS |
| Origine dei WebSocket | `Origin` è quella del browser, e l'`Host` inoltrato dal proxy deve corrispondere perché il default «stessa origine» funzioni |

Lega HSB al loopback o a un'interfaccia privata, così è raggiungibile solo attraverso il proxy (`Address = "127.0.0.1"`).

## Docker {#docker}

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

Dentro un container ascolta su `Address = ""` (qualsiasi), e pubblica la porta con `docker run -p 8080:8080`. Gestisci `SIGTERM` come mostrato
sopra, così `docker stop` non deve aspettare il timeout di kill.

## systemd {#systemd}

```ini
[Unit]
Description=La mia applicazione HSB
After=network.target

[Service]
WorkingDirectory=/opt/myapp
ExecStart=/usr/bin/dotnet /opt/myapp/MyApp.dll
Restart=on-failure
User=myapp
# necessario per le porte sotto 1024, oppure metti un proxy davanti
AmbientCapabilities=CAP_NET_BIND_SERVICE
TimeoutStopSec=20

[Install]
WantedBy=multi-user.target
```

`WorkingDirectory` conta: `StaticFolderPath` e `TempPath` relativi, e l'`openapi.json` generato, sono relativi a quella.

## Controlli di salute {#health-checks}

Esponi una route leggera (`config.Get("/health", ...)` che restituisce `200`) e puntaci il tuo orchestratore. Tienila senza autenticazione e senza
chiamate a dipendenze lente, a meno che tu non voglia il riavvio dell'istanza quando falliscono.
