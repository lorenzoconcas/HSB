---
title: Comportamento HTTP
section: Reference
order: 20
description: Cosa HSB accetta, cosa rifiuta e con quale stato, i limiti e i timeout, e cosa non è supportato.
---

# Comportamento HTTP {#http-behaviour}

## Protocolli supportati {#protocol-support}

| | |
|---|---|
| HTTP/1.1 | Sì: connessioni persistenti, pipelining, trasferimento chunked, `Expect: 100-continue`, `HEAD`, range, richieste condizionali |
| HTTP/1.0 | Sì; la connessione si chiude dopo la risposta, a meno che il client invii `Connection: keep-alive` |
| HTTP/2 | **Sì, su richiesta** (`config.Http.Versions`, vedi [HTTP/2](../guides/http2.md)): ALPN su TLS, h2c con prior knowledge se consentito |
| HTTP/3 | **Sì, su richiesta** (`HttpVersions.Http3`, vedi [HTTP/3](../guides/http3.md)): QUIC sulla porta HTTPS (UDP), richiede TLS e il supporto QUIC di .NET (Linux con libmsquic, Windows 11 / Server 2022; non macOS) |
| WebSocket (RFC 6455) | Sì, versione 13, testo e binario, frammentazione, ping/pong, codici di chiusura |
| Metodi | `GET POST PUT DELETE PATCH HEAD OPTIONS TRACE CONNECT` e `QUERY` ([RFC 10008](https://www.rfc-editor.org/rfc/rfc10008.html)); qualsiasi altro `400` |
| TLS | TLS 1.2 e 1.3 tramite .NET; vedi [TLS](../guides/tls.md) |

## Cosa rifiuta il parser {#what-the-parser-refuses}

L'intestazione della richiesta viene controllata prima che parta il tuo codice. A questi casi risponde HSB e, salvo dove indicato, la connessione viene chiusa.

| Condizione | Stato |
|---|---|
| Riga di richiesta malformata, header senza `:`, spazi prima dei due punti, line folding, caratteri di controllo in un valore, un line feed isolato | `400` |
| `HTTP/1.1` senza header `Host` | `400` |
| Versione HTTP sconosciuta | `505` |
| Riga di richiesta più lunga di `MaxRequestLineSizeBytes` (8 KB) | `414` |
| Più di `MaxHeaders` (100) campi, o un'intestazione oltre `MaxHeaderSizeBytes` (64 KB) | `431` |
| Un header `Host`, `Content-Length`, `Connection`, `Upgrade`, `Transfer-Encoding` o `Sec-WebSocket-*` ripetuto | `400` (gli altri header ripetuti vengono uniti con `, `) |
| `Content-Length` non fatto di sole cifre (`+5`, `-1`, `5 5`, `0x5`), o insieme a `Transfer-Encoding` | `400` |
| `Transfer-Encoding` diverso esattamente da `chunked` | `501` |
| `Expect` diverso da `100-continue` | `417` |
| Body più grande di `MaxBodySizeBytes` (64 MB), o del limite di una route [`[StreamBody]`](../guides/uploads.md#streaming-the-body), da `Content-Length` o durante la lettura | `413` |
| Una riga con la dimensione del chunk oltre 8 KB, più di 100 righe di trailer, un chunk malformato | `400` |
| Header non completi entro `HeaderReadTimeoutSeconds` (15 s, **in totale**) | `408` |
| Query, percorso, cookie oltre i limiti di `Security.Validation`; backslash o `..` codificati nel percorso | `400` / `414` |
| `Host` non presente in `Security.Validation.AllowedHosts` | `403` |

## Limiti e timeout {#limits-and-timeouts}

| Cosa | Default | Opzione |
|---|---|---|
| Connessioni contemporanee | 4096 (quelle in più sono chiuse subito) | `Http.MaxConcurrentConnections` |
| Richieste per connessione | 1000 | `Http.MaxRequestsPerConnection` |
| Inattività tra le richieste su una connessione | 30 s | `Http.KeepAliveTimeoutSeconds` |
| Tempo per ricevere l'intestazione | 15 s in totale | `Http.HeaderReadTimeoutSeconds` |
| Tempo tra due letture di un body | 300 s | `Http.BodyReadTimeoutSeconds` |
| Tempo in cui un client può non accettare dati di una risposta (poi la connessione, o lo stream HTTP/2 o HTTP/3, viene chiuso) | 30 s | `Http.WriteTimeoutSeconds` (WebSocket: `WebSockets.IdleTimeoutMilliseconds`) |
| Body della richiesta | 64 MB | `Http.MaxBodySizeBytes` |
| Riga di richiesta / intestazione / numero di header | 8 KB / 64 KB / 100 | `Http.MaxRequestLineSizeBytes`, `MaxHeaderSizeBytes`, `MaxHeaders` |
| Parti multipart / file / campo | 1000 / 2 GB / 1 MB | `Upload.*` |
| Sessioni conservate | 100.000 | `SessionManager.MaxSessions` |

## Risposte {#responses}

* Ogni risposta dichiara la lunghezza con `Content-Length`, o usa `Transfer-Encoding: chunked` per gli stream. `1xx`, `204` e `304` non portano `Content-Length`.
* `Date` e `Last-Modified` (l'ora corrente per i contenuti generati, quella del file per i file) vengono sempre inviati; `Server` è vuoto se `CustomServerName` non è impostato.
* `Connection: close` viene inviato quando la connessione non sarà riusata (e `Connection: keep-alive` a un client HTTP/1.0 che l'ha chiesto).
* I cookie sono scritti come `Set-Cookie`, un header per cookie. I valori di header con CR, LF o NUL sono rifiutati.
* Le righe di stato usano la frase registrata per ciascun codice.
* Le risposte `HEAD` portano gli header del `GET` e nessun body.
* Le pagine di errore (`4xx`, `5xx`) sono piccole pagine HTML; le `5xx` non contengono mai dettagli dell'eccezione se `config.Log.Enabled` non è attivo.
* Un upgrade a WebSocket risponde `101` con il `Sec-WebSocket-Accept` calcolato dalla chiave del client, e il primo sottoprotocollo consentito se ne viene negoziato uno.

## Pipelining e connessioni persistenti {#pipelining-and-persistent-connections}

Le richieste si elaborano una alla volta per connessione e ricevono risposta in ordine. Un client può inviare la richiesta successiva prima di
leggere la risposta precedente; i byte arrivati in anticipo vengono tenuti per la richiesta seguente. La connessione si chiude dopo la risposta quando:

* il client ha inviato `Connection: close`, o è HTTP/1.0 senza `keep-alive`
* la richiesta era un upgrade a WebSocket, aveva un'intestazione malformata, un body rifiutato, o è stata fermata da un middleware senza risposta
* l'handler ha scritto byte grezzi con `Response.Send(byte[])`
* è stato raggiunto `MaxRequestsPerConnection`, è scaduto il timeout di inattività, o il server si sta fermando

## Non supportato {#not-supported}

* Il meccanismo HTTP/1.1 `Upgrade: h2c`, server push, priorità di HTTP/2 e HTTP/3, `CONNECT`, 0-RTT e le tabelle dinamiche QPACK
* `Transfer-Encoding` della richiesta diverso da `chunked`; il `Content-Encoding` della richiesta passa senza essere decodificato
* I campi trailer (vengono letti e ignorati)
* Più range di byte in una richiesta (viene inviato l'intero file)
* Autenticazione Digest, NTLM e validazione JWT integrata
* La gestione degli header di inoltro (`X-Forwarded-For`, `Forwarded`): `ClientIp` è sempre la controparte TCP
