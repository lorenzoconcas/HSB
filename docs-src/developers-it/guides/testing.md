---
title: Testare l'applicazione
section: Guides
order: 170
description: Avviare un server vero dentro un test, chiamarlo con HttpClient e fermarlo in modo pulito.
---

# Testare l'applicazione {#testing-your-application}

Dato che un `Server` si può avviare e fermare da codice, il test migliore per una route è una richiesta vera a un server vero su una porta libera.

@sample testing

L'helper sceglie una porta libera:

@sample testing-free-port

## Suggerimenti {#tips}

* **Usa un server nuovo per ogni classe di test**, ciascuno con una porta libera (i test girano in parallelo). La porta può essere occupata tra
  la scelta e il bind: se `StartAsync` lancia una `SocketException`, scegli un'altra porta e riprova.
* **`StartAsync` ritorna quando il socket è in ascolto**, quindi la prima richiesta non può arrivare troppo presto. `Dispose()` / `Stop()`
  chiudono subito le connessioni keep-alive inattive e i WebSocket; `StopAsync(timeout)` aspetta le richieste in corso.
* **Un server fermato non si può riavviare**: crea un nuovo `Server`.
* **Stato condiviso**: sessioni e identità appartengono a ciascun server, ma le classi `[Controller]` scoperte automaticamente vengono
  registrate su ogni server del processo. Nei controller di test usa percorsi distinti.
* **Le richieste grezze** servono a provare i casi limite (intestazioni malformate, pipelining, `Expect`): apri un `TcpClient` e scrivi tu i byte.
  Anche i test di HSB fanno così, vedi `Tests/HSB.Tests` nel repository per helper pronti (`TestServer`, `HttpTestClient`, `RawWsClient`).
* Imposta `config.HideBranding = true` per tenere pulito l'output dei test, e `config.Log.Enabled = true` per vedere cosa registra il server.
