---
title: Risoluzione dei problemi
section: Guides
order: 200
description: Sintomi, cause e rimedi per i problemi più frequenti.
---

# Risoluzione dei problemi {#troubleshooting}

## Vedere cosa registra il server {#see-what-the-server-logs}

```csharp
config.Log.Enabled = true;     // registra in console richieste, route, rifiuti ed errori
```

Senza, HSB stampa solo le informazioni di avvio, e i dettagli dell'eccezione di un handler non vengono inviati al client (una pagina `500` con un messaggio generico).

## Sintomi {#symptoms}

| Sintomo | Causa probabile e rimedio |
|---|---|
| Il client riceve una **risposta vuota** o «connection closed» | L'handler è terminato senza inviare una risposta, o un middleware non ha chiamato `next()` e non ha inviato nulla. Ogni ramo di un handler deve chiamare un metodo `Send*` |
| **`400 Missing Host header`** | Una richiesta HTTP/1.1 senza `Host`. Ogni client vero lo invia; aggiungilo alle richieste scritte a mano |
| **`400`** su una richiesta che «sembra giusta» | Il parser è rigoroso: spazi prima di `:`, line folding obsoleto, `Content-Length: +5`, un `Content-Length` non numerico, `Content-Length` insieme a `Transfer-Encoding`, caratteri di controllo. Vedi [Comportamento HTTP](../reference/http-behavior.md) |
| **`413 Payload Too Large`** | Il body supera `Http.MaxBodySizeBytes` (64 MB). Per gli upload alzalo insieme a `Upload.MaxFileSizeBytes` |
| **`414` / `431`** | Riga di richiesta oltre 8 KB, o header oltre 64 KB / 100 campi. Se serve davvero, alza `Http.MaxRequestLineSizeBytes`, `MaxHeaderSizeBytes`, `MaxHeaders` |
| **`501`** su una POST | Un `Transfer-Encoding` diverso dal semplice `chunked` (per esempio `gzip, chunked`) non è supportato |
| **`505`** | Una versione HTTP che HSB non parla. Parla HTTP/1.0 e 1.1, e HTTP/2 se [attivato](http2.md) |
| **`403` con un messaggio CORS** | `Origin` non è in `Cors.AllowedOrigins`, o il metodo / header non è consentito ([CORS](cors.md)) |
| **Handshake WebSocket `403`** | L'`Origin` del browser non è accettata. Configura `AllowedOrigins`, o servi la pagina dalla stessa origine ([WebSocket](websockets.md#which-origins-may-connect)) |
| **WebSocket `401`** | L'endpoint ha `[RequireAuth]`; i browser non possono inviare un header `Authorization` su un WebSocket |
| **`429`** | Rate limit (l'header `Retry-After` dice quando riprovare), troppi upload contemporanei, o un tetto di connessioni WebSocket |
| **`404` per un file che esiste** | `StaticFolderPath` è relativo alla directory di lavoro del processo, oppure il percorso contiene `..` |
| **`address already in use`** | La porta è occupata da un altro processo. `Port = 0` ne sceglie una a caso |
| **Manca il cookie di sessione** | `req.GetSession()` è stato chiamato dopo l'invio della risposta, o mai ([Sessioni](sessions.md)) |
| **`res.Json("text")` non compila** | Una stringa che è già JSON si invia con `res.JsonText(text)` |
| **Una route funziona con curl ma non dal browser** | CORS (il browser blocca la risposta), contenuto misto (una pagina `https` che chiama `http`), o un service worker |
| **`Request.ClientIp` è sempre lo stesso indirizzo** | Sei dietro un reverse proxy ([Hosting](hosting.md)) |
| **Lo streaming arriva tutto insieme** | Un proxy bufferizza la risposta; disattiva il buffering per quella route |
| **`A stopped server cannot be started again`** | Un `Server` fermato non si può riavviare. Crea una nuova istanza |
| **`401` per un token che un altro server accetta** | Ogni `Configuration` ha le proprie identità. Registrale su entrambe, oppure condividile: `second.Credentials = first.Credentials;` ([Autenticazione](authentication.md#things-to-know)) |

## Segnalare un problema {#reporting-a-problem}

Includi la versione di HSB (`Server` la registra all'avvio), la richiesta come inviata (output di `curl -v`), gli header della risposta e ciò che
il server ha registrato con `config.Log.Enabled = true`. Per mandare i messaggi al tuo sistema di log, imposta `config.Log.Sink`:

@sample log-sink

I problemi di sicurezza vanno segnalati in privato, vedi [`SECURITY.md`](https://github.com/lorenzoconcas/HSB/blob/main/SECURITY.md).
