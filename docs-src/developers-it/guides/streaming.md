---
title: Risposte in streaming
section: Guides
order: 80
description: Risposte chunked per log, avanzamento e flussi NDJSON.
---

# Risposte in streaming {#streaming-responses}

Una risposta in streaming invia il body a pezzi mentre l'handler è ancora in esecuzione. HSB usa il trasferimento chunked, così il client può
leggere ogni pezzo appena arriva.

@sample streaming-ndjson

1. `InitStream(contentType)` invia la riga di stato e gli header.
2. `AddStreamChunk(text)` invia un pezzo, tutte le volte che vuoi.
3. `EndStream()` invia il chunk finale. **Chiamalo sempre**: senza, il client resta in attesa di altri dati e la connessione non si può riusare.

`application/x-ndjson` (un oggetto JSON per riga) è un formato facile da consumare da `fetch` con uno stream reader, adatto a log, rapporti
di avanzamento e lavori lunghi. Si usa con un normale `GET`:

```bash
curl -N http://localhost:8080/events
```

## Dettagli {#details}

* Se il client si disconnette, le chiamate successive ad `AddStreamChunk` vengono ignorate in silenzio: non controllare nulla, concludi il ciclo.
* Un body in streaming **non viene compresso** e non supporta i range.
* Una richiesta `HEAD` a una route in streaming riceve solo gli header.
* Dietro un reverse proxy, disattiva il buffering della risposta per quella route (`proxy_buffering off;` in nginx), altrimenti i pezzi arrivano tutti insieme.
* Per un canale di notifiche che richiede anche messaggi **dal** client, usa un [WebSocket](websockets.md).

## Esempio: segnalare l'avanzamento {#example-reporting-progress}

@styles progress
