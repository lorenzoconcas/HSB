---
title: HTTP/2
section: Guides
order: 155
description: Attivare HTTP/2, come viene scelta la versione, cosa cambia per i tuoi handler e i suoi limiti.
---

# HTTP/2 {#http2}

HTTP/2 permette a un client di inviare molte richieste insieme su una sola connessione, con header compressi. I tuoi handler non cambiano:
`Request` e `Response` hanno lo stesso aspetto qualunque versione parli il client, e un server può servire entrambe sulla stessa porta.

HTTP/2 è **disattivato di default**. Si attiva nella configurazione:

```csharp
var config = new Configuration { Port = 8080 };
config.Http.Versions = HttpVersions.Http11 | HttpVersions.Http2;
config.Ssl = new SslConfiguration("cert.p12", "password");   // i browser usano HTTP/2 solo su TLS
```

## Come viene scelta la versione {#how-the-version-is-chosen}

* **Su TLS** client e server si accordano con ALPN, durante l'handshake TLS. Un client che non parla HTTP/2 riceve semplicemente HTTP/1.1
  dalla stessa porta.
* **Senza TLS** i browser non usano mai HTTP/2. HSB può comunque accettarlo da strumenti e proxy che aprono la connessione con il preambolo
  HTTP/2 («prior knowledge», detto anche h2c) se imposti `config.Http.AllowCleartextHttp2 = true`. Lascialo spento se non ti serve:
  un client di una rete non fidata non ne ricava nulla.
* `HttpVersions.Http11` non si può togliere; è il ripiego che ogni client comprende.

## Cosa cambia per il tuo codice {#what-changes-for-your-code}

Nulla nell'API, ma è utile sapere alcune cose:

* **Il body della richiesta viene bufferizzato per intero prima che parta il tuo handler** (fino a `Http.MaxBodySizeBytes`, in totale per la
  connessione). I body oltre il limite ricevono `413`. Per leggere un body mentre sta ancora arrivando, marca la route
  [`[StreamBody]`](uploads.md#streaming-the-body).
* **I nomi degli header sono minuscoli** e quelli vietati da HTTP/2 (`Connection`, `Keep-Alive`, `Transfer-Encoding`, `Upgrade`) non vengono
  inviati; HSB li toglie per te. Il tuo codice può continuare a impostare `Content-Type`, cookie, header CORS e così via.
* **Risposte in streaming, Server-Sent Events, compressione, range e file statici** funzionano come su HTTP/1.1.
* Le connessioni **WebSocket** usano ancora HTTP/1.1 (il browser apre una connessione separata).
* Una richiesta può essere **annullata dal client** in qualsiasi momento. Scrivere su una risposta annullata lancia `IOException`, che termina il tuo handler.
* `CONNECT`, server push e priorità HTTP/2 non sono supportati. Vedi anche [HTTP/3](http3.md).

## Limiti e protezioni {#limits-and-protection}

Ogni impostazione è in `config.Http.Http2` e nelle [opzioni di configurazione](../reference/configuration.md).

| Impostazione | Default | Perché |
|---|---|---|
| `MaxConcurrentStreams` | 100 | Richieste che un client può avere in corso; quelle in più sono rifiutate con `REFUSED_STREAM` |
| `InitialStreamWindowSizeBytes` / `ConnectionWindowSizeBytes` | 1 MiB / 4 MiB | Flow control: quanto un client può inviare prima che HSB confermi |
| `MaxFrameSizeBytes` | 16384 | Frame più grande accettato |
| `MaxHeaderBlockBytes` | 128 KiB | Interrompe un blocco di header che non finisce mai (CONTINUATION flood) |
| `MaxStreamResetsPer10Seconds` | 1000 | Ferma l'attacco Rapid Reset (apri uno stream, annullalo, ripeti) |
| `MaxControlFramesPer10Seconds` | 10000 | Ferma i flood di PING, SETTINGS, PRIORITY, WINDOW_UPDATE e frame DATA vuoti |

Una connessione che supera un limite anti-abuso viene chiusa con `GOAWAY ENHANCE_YOUR_CALM`. Gli stream annullati dal client continuano a contare
per `MaxConcurrentStreams` finché il loro handler non è davvero terminato, quindi annullare non regala al client altro lavoro.
Header di richiesta, limiti di dimensione (`MaxHeaders`, `MaxHeaderSizeBytes`) e rate limiter delle [opzioni di sicurezza](security.md) si
applicano alle richieste HTTP/2 esattamente come a quelle HTTP/1.1.

## Provarlo {#testing-it}

`curl --http2-prior-knowledge http://localhost:8080/` parla con un server con `AllowCleartextHttp2`, e `curl --http2 -k https://localhost:8443/`
lo negozia su TLS. In .NET imposta sulla richiesta `Version = HttpVersion.Version20` e `VersionPolicy = HttpVersionPolicy.RequestVersionExact`.
