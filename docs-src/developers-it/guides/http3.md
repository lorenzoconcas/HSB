---
title: HTTP/3
section: Guides
order: 156
description: HTTP/3 su QUIC: cosa serve, come attivarlo, come lo trovano i browser e i suoi limiti.
---

# HTTP/3 {#http3}

HTTP/3 è HTTP su QUIC, un trasporto basato su UDP che elimina il blocco in testa alla coda di TCP e apre le connessioni più in fretta. Come per
[HTTP/2](http2.md), i tuoi handler non cambiano: la stessa `Request` e la stessa `Response` funzionano con ogni versione.

HTTP/3 è **disattivato di default**. Richiede tre cose:

1. **TLS.** QUIC è sempre cifrato, quindi il server ha bisogno di un certificato (vedi [TLS](tls.md)).
2. **Supporto QUIC di .NET sulla tua piattaforma.** Linux richiede il pacchetto `libmsquic`, Windows richiede Windows 11 o Server 2022 o
   successivi, macOS richiede il pacchetto Homebrew (vedi [sotto](#macos)). Se la piattaforma non ha QUIC, HSB registra un avviso all'avvio e
   funziona senza HTTP/3; non fallisce mai l'avvio per questo.
3. **UDP aperto.** Il server ascolta sul numero di porta HTTPS, in UDP (`SslPort`, o `Port` con `SinglePort`). Apri quella porta UDP anche nel firewall.

```csharp
var config = new Configuration { Port = 8080 };
config.Ssl = new SslConfiguration("cert.p12", "password");   // HTTPS su SslPort (8443), HTTP/3 su UDP 8443
config.Http.Versions = HttpVersions.Http11 | HttpVersions.Http2 | HttpVersions.Http3;
```

`server.Http3Port` è la porta UDP mentre HTTP/3 è in funzione, e 0 altrimenti: usala per controllare che sia partito davvero.

## macOS {#macos}

.NET supporta QUIC su macOS solo in parte, tramite una libreria che installi tu. Usalo per lo sviluppo, e fai il deploy su Linux o Windows.

```bash
brew install libmsquic
DYLD_FALLBACK_LIBRARY_PATH="$(brew --prefix)/lib" dotnet run
```

La variabile serve a ogni avvio dell'applicazione, e su macOS i client devono collegarsi per nome host (`https://localhost:8443/`), non per
indirizzo IP: un handshake senza SNI fallisce. Su macOS HSB carica il certificato con la chiave privata esportabile, che QUIC lì richiede.

## Come lo trovano i client {#how-clients-find-it}

I browser non partono con HTTP/3: si collegano prima con HTTP/1.1 o HTTP/2. HSB aggiunge allora alle risposte inviate su TLS un header
`Alt-Svc: h3=":8443"; ma=86400`, che dice al browser che lo stesso sito è disponibile in HTTP/3, e il browser passa a quello per le richieste
successive. `config.Http.Http3.AdvertiseAltSvc` disattiva l'header e `AltSvcMaxAgeSeconds` imposta per quanto i client se ne ricordano.
Prova con un client che lo parla direttamente: `curl --http3-only -k https://localhost:8443/`, oppure in .NET imposta `Version = HttpVersion.Version30`
e `VersionPolicy = HttpVersionPolicy.RequestVersionExact`.

## Limiti e comportamento {#limits-and-behaviour}

| Impostazione (`config.Http.Http3`) | Default | Significato |
|---|---|---|
| `MaxConcurrentStreams` | 100 | Richieste in corso per connessione; QUIC fa aspettare le altre |
| `IdleTimeoutSeconds` | 60 | Una connessione inattiva viene chiusa |
| `MaxStreamAbortsPer10Seconds` | 1000 | Un client che continua ad abortire richieste (lo schema Rapid Reset) viene disconnesso con `H3_EXCESSIVE_LOAD` |
| `AdvertiseAltSvc`, `AltSvcMaxAgeSeconds` | true, 86400 | L'annuncio `Alt-Svc` |

* La **compressione degli header (QPACK)** è usata senza tabella dinamica. La controparte non può riferirne una, il che semplifica
  l'implementazione ed elimina una classe di attacchi; gli header sono comunque compressi con Huffman e i campi comuni usano la tabella statica.
* Come su HTTP/2, **il body della richiesta viene bufferizzato per intero** prima che parta l'handler (fino a `Http.MaxBodySizeBytes`), a meno
  che la route non lo [legga in streaming](uploads.md#streaming-the-body). La validazione delle richieste e tutti i limiti (`MaxHeaders`,
  `MaxHeaderSizeBytes`, rate limiting) sono gli stessi di HTTP/1.1, e gli header specifici della connessione vengono tolti dalle risposte.
* I **WebSocket** usano ancora HTTP/1.1. Server push, priorità e `CONNECT` non sono supportati.
* **`req.GetSocket()`** lancia un'eccezione sulle richieste HTTP/2 e HTTP/3: non arrivano su un socket proprio.
