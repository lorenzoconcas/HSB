---
title: WebSocket
section: Guides
order: 70
description: Endpoint WebSocket, broadcast, autenticazione, controllo dell'origine e i limiti che proteggono una connessione.
---

# WebSocket {#websockets}

Un endpoint è un percorso più un handler che registra le callback sulla nuova `WebSocketConnection`.

## Un endpoint minimo {#a-minimal-endpoint}

@sample ws-minimal

| Callback | Quando |
|---|---|
| `OnOpen` | Dopo che l'handshake è stato accettato |
| `OnMessage` | Per ogni messaggio completo, di testo o binario (i frammenti vengono ricomposti per te) |
| `OnClose` | Una sola volta, quando la connessione termina per qualsiasi motivo |
| `OnError` | Quando il runtime intercetta un errore sulla connessione |

Ogni callback esiste come `Action` e come `Func<Task>` `async`; `Send` ha la gemella `async`, `SendAsync`.

## In un controller {#in-a-controller}

`[Ws]` funziona come `[Get]`. La route è il prefisso del controller più il percorso (`/realtime/chat`).

@sample ws-controller

`Broadcast(...)` invia a tutte le connessioni dello stesso endpoint, `BroadcastExceptSelf(...)` a tutte le altre.

> [!TIP]
> `socket.Request` e `socket.Response` ti danno la richiesta di handshake: header, query string e cookie.
> `socket.Query` e `socket.Headers` sono scorciatoie.

## Inviare da fuori una connessione {#sending-from-outside}

Spesso la notizia non arriva da un socket: è stato caricato un file, è finito un lavoro. `config.WebSocket(...)` restituisce l'endpoint; per
un controller `[Ws]` chiedilo con `config.GetWebSocketEndpoint(path)`, dove il percorso è quello completo, prefisso compreso:

@sample ws-outside

`BroadcastAsync` invia a tutte le connessioni aperte dell'endpoint e scarta quelle che falliscono. Rispondere prima, come sopra, evita che un
ascoltatore lento ritardi chi ha chiamato.

## Una stanza, in entrambi gli stili {#a-room-in-either-style}

Tutti i connessi a `/room/live` ricevono ciò che chiunque scrive:

@styles room

## Autenticazione {#authentication}

`[RequireAuth]`, su un metodo `[Ws]` o sull'handler passato a `config.WebSocket(...)`, viene applicato **durante l'handshake**: un client anonimo riceve `401` (o `403` se manca il ruolo) invece di un socket.

@sample ws-auth

I browser non possono impostare un header `Authorization` su un WebSocket. Per i client browser autentica con un cookie, oppure attiva un
[validatore personalizzato](authentication.md#custom-validation) che legge dalla query string un token di breve durata e monouso
(`socket.Query` / `req.Parameters`); non mettere segreti di lunga durata in un URL, finiscono nei log.

## Quali origini possono collegarsi {#which-origins-may-connect}

I browser inviano sempre un header `Origin` nell'handshake WebSocket, e una pagina di *qualsiasi* sito può aprire un socket verso il tuo server
usando i cookie del visitatore (cross-site WebSocket hijacking). HSB chiude questa porta di default:

* Senza `AllowedOrigins` e senza una politica [CORS](cors.md) globale, un handshake da browser è accettato solo dalla **stessa origine**
  (host e porta di `Origin` uguali all'header `Host`).
* `AllowedOrigins` elenca le origini consentite; `ValidateOriginWithCors` (attivo di default) applica anche `Cors`.
* I client che non inviano `Origin` (app native, script) non sono toccati dalla politica sull'origine.

@sample ws-origins

`AllowAnyOrigin = true` ripristina «chiunque», ragionevole solo per socket che non usano cookie né altre credenziali implicite.

## Limiti {#limits}

| Opzione | Default | Effetto al superamento |
|---|---|---|
| `MaxFramePayloadBytes` / `MaxMessagePayloadBytes` | 64 KB / 256 KB | Chiusura `1009` |
| `MaxMessagesPerSecond` | 200 | Chiusura `1008` |
| `MaxControlFramesPerSecond` | 20 | Chiusura `1008` (flood di ping) |
| `MaxConnectionsPerEndpoint` / `MaxConnectionsTotal` | 1000 / 10000 | Handshake rifiutato (`429` / `503`) |
| `MaxConnectionsPerIp` | illimitato | Handshake rifiutato (`429`) |
| `IdleTimeoutMilliseconds`, `HeartbeatIntervalMilliseconds` | 60 s, 15 s | Il server invia ping ai client inattivi e chiude quelli muti |

Gli errori di protocollo chiudono con `1002` (frame del client non mascherato, opcode errato, ...) e l'UTF-8 non valido in un messaggio di testo con `1007`.
L'handshake deve essere un `GET` con `Sec-WebSocket-Version: 13`.

## Consigli {#advice}

* **Invia da un solo punto.** `Send` scrive direttamente sul socket e blocca finché i dati non sono accettati; un client che non legge mai
  può bloccare `Broadcast`. Tieni i messaggi piccoli e limita `MaxConnectionsPerEndpoint`.
* **Non fidarti dei messaggi.** Valida dimensione e forma di ciò che arriva, come per qualsiasi body.
* **Preferisci le callback `async`** quando chiami servizi lenti, così il ciclo della connessione non resta fermo.
* **Dietro un proxy**, inoltra gli header `Upgrade` e `Connection` e alza il timeout di lettura del proxy oltre `HeartbeatIntervalMilliseconds`,
  vedi [Hosting](hosting.md).
