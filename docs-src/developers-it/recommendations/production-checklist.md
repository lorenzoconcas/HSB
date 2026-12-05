---
title: Checklist di produzione
section: Recommendations
order: 10
description: Cosa controllare prima che un'applicazione HSB sia raggiungibile da internet.
---

# Checklist di produzione {#production-checklist}

Spunta queste voci prima di andare online. Quelle marcate **obbligatorio** costano poco e prevengono gli incidenti più comuni.

## Rete e TLS {#network-and-tls}

- [ ] **Obbligatorio:** HTTPS ovunque, in HSB ([TLS](../guides/tls.md)) o su un reverse proxy ([Hosting](../guides/hosting.md))
- [ ] HSB ascolta solo sull'interfaccia usata dal proxy (`Address = "127.0.0.1"`)
- [ ] HSTS attivo quando HTTPS funziona per tutto il sito (`Security.Headers.AddStrictTransportSecurityHeader`)
- [ ] `Security.Validation.AllowedHosts` elenca i tuoi nomi pubblici

## Limiti {#limits}

- [ ] **Obbligatorio:** `Http.MaxBodySizeBytes` è ciò che serve davvero alla tua API (il default è 64 MB per richiesta, tenuti in memoria)
- [ ] `Http.MaxConcurrentConnections` e `MaxRequestsPerConnection` sono adatti alla macchina
- [ ] Route di upload: `Upload.MaxFileSizeBytes`, `MaxConcurrentUploads` e una route autenticata
- [ ] WebSocket: `AllowedOrigins` (o il default «stessa origine»), `MaxConnectionsPerIp`, `MaxMessagesPerSecond`, limiti di dimensione dei messaggi
- [ ] Rate limiting sul proxy, o in HSB se i client si collegano direttamente ([Sicurezza](../guides/security.md#rate-limiting))

## Autenticazione e segreti {#authentication-and-secrets}

- [ ] **Obbligatorio:** ogni route non pubblica ha `[RequireAuth]` (controlla l'elenco su `/openapi.json` in un ambiente di test)
- [ ] Token, chiavi e password vengono da un archivio di segreti o dall'ambiente, non dal sorgente né da file `SaveToJson`
- [ ] Le route di login hanno il rate limiting (non c'è blocco integrato)
- [ ] Le route che modificano stato e si basano sui cookie hanno una protezione CSRF

## Fughe di informazioni {#information-leakage}

- [ ] **Obbligatorio:** `config.Log.Enabled` è **false** (mostra ai client i dettagli delle eccezioni)
- [ ] `OpenApi.Mode` è lasciato su `Disabled`, oppure `/openapi.json` e `/api` sono protetti, se l'API non è pubblica
- [ ] `CustomServerName` è vuoto o generico; le pagine di errore non mostrano versioni
- [ ] La cartella statica contiene solo file che intendi pubblicare (niente `.git`, `.env`, backup); gli upload stanno altrove

## Esercizio {#operations}

- [ ] Il processo gira con un utente senza privilegi e la `WorkingDirectory` giusta (percorsi relativi!)
- [ ] `SIGTERM` ferma il server in modo pulito ([Hosting](../guides/hosting.md#stop-cleanly)) e l'orchestratore aspetta abbastanza
- [ ] Una route leggera `/health` è monitorata
- [ ] I log sono raccolti da qualche parte (HSB scrive in console, e su file se imposti `Log.LogPath`) e contengono id di richiesta, non segreti
- [ ] Tieni d'occhio `Server.OpenConnections` o il conteggio delle connessioni del proxy
- [ ] .NET e HSB sono aggiornati; leggi le novità prima di aggiornare ([Aggiornare](../reference/upgrading.md))

## Provalo {#test-it}

- [ ] Un test di carico con i tuoi handler veri (`Scripts/benchmark.sh` è un punto di partenza) mostra latenza stabile e nessuna richiesta fallita
- [ ] Un riavvio sotto carico non perde richieste (ferma il server mentre gira il test)
- [ ] Hai provato le richieste malformate che i tuoi client non dovrebbero mai inviare (`curl --path-as-is /../etc/passwd`, un body sovradimensionato, un client lento)
