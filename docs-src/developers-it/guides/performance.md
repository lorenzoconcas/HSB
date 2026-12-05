---
title: Prestazioni
section: Guides
order: 190
description: Cosa ha misurato HSB su un portatile, cosa costa tempo e come misurare la tua applicazione.
---

# Prestazioni {#performance-tuning}

## Cosa aspettarsi {#what-to-expect}

`GET /health` (un piccolo oggetto JSON), 64 client contemporanei, un Apple M1 Pro, .NET 10, server e generatore di carico sulla stessa macchina:

| | Richieste/s | Latenza mediana / p95 |
|---|---|---|
| Nuova connessione per ogni richiesta | circa 2.400 | 9 ms / 30 ms |
| HTTP/1.1 keep-alive | circa 6.400 | 3 ms / 33 ms |
| Keep-alive, sessioni create solo quando usate | **circa 64.000** | 0,8 ms / 1,9 ms |
| `GET /users` (un elenco JSON), keep-alive | circa 37.000 | 1,8 ms / 2,7 ms |

Metodo e risultati grezzi sono nel repository (`Scripts/benchmark.sh`, `Documentation/benchmarks`). I tuoi numeri dipendono dal tuo hardware e dai
tuoi handler: misura la tua applicazione con lo stesso script.

## Cosa conta {#what-matters}

1. **Connessioni persistenti** (default). Ogni nuova connessione costa un handshake TCP (e TLS). Assicurati che client e proxy riusino le
   connessioni (`proxy_http_version 1.1;` e un header `Connection` vuoto in nginx).
2. **Non toccare la sessione** se non serve. `req.GetSession()` crea una voce nella memoria del server e un cookie.
3. **JSON compatto.** `Json(object)` di default indenta; passa `writeIndented: false` o le tue opzioni ([Risposte](responses.md#json)).
4. **Non bloccare.** Un handler che aspetta (database, chiamata HTTP) dovrebbe essere `async` con `await`, così i thread tornano al pool.
5. **Metti in cache i file statici** con `StaticCacheControl` e affidati all'`ETag`; comprimi in un proxy/CDN anziché a ogni richiesta.
6. **La compressione** (`Compression.Enabled`) scambia CPU con banda, utile su collegamenti lenti e risposte testuali grandi; lasciala spenta per
   risposte minuscole e contenuti già compressi.
7. **I body sono bufferizzati in memoria.** Un body fino a `Http.MaxBodySizeBytes` viene letto prima che parta l'handler, per ogni richiesta: con
   molti upload contemporanei la memoria è `connessioni × dimensione del body`. Abbassa il limite a ciò che ti serve.

## Misurare {#measuring}

```bash
./Scripts/benchmark.sh /health 64 10s        # compila Experiments/StressTest, esegue k6, salva il risultato con l'ambiente
```

Modifica `Experiments/StressTest` per chiamare il tuo handler, o punta k6 su un'istanza in esecuzione. Guarda il p95 e il tasso di richieste
fallite, non solo la media. `dotnet-trace collect --profile dotnet-sampled-thread-time -p <pid>` mostra dove va il tempo di CPU.

## Limiti che ti proteggono sotto carico {#limits-that-protect-you-under-load}

`Http.MaxConcurrentConnections` (4096), `Http.MaxRequestsPerConnection` (1000), `Http.KeepAliveTimeoutSeconds` (30 s di inattività), il rate
limiting e i tetti dei WebSocket limitano tutti le risorse che un client può prendere: abbassali a ciò che la tua macchina può servire.
