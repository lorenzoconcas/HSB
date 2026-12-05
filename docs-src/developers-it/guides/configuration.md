---
title: Configurazione
section: Guides
order: 10
description: Configurare HSB da codice o da un file JSON, e dove si trova ogni gruppo di opzioni.
---

# Configurazione {#configuration}

Tutto si imposta su un oggetto `Configuration` prima dell'avvio del server. Modificarlo dopo non ha effetto sul server in esecuzione,
tranne che per route e middleware, che vengono recepiti quando li registri.

## Da codice {#in-code}

@sample config-code

I gruppi di opzioni:

| Proprietà | Cosa controlla | Riferimento |
|---|---|---|
| `Port`, `Address`, `ListeningMode` | Dove il server ascolta | [Opzioni di configurazione](../reference/configuration.md) |
| `Http` | Limiti, timeout, keep-alive | [Opzioni HTTP](../reference/configuration.md#http) |
| `Upload` | Limiti multipart e cartella temporanea | [Opzioni di upload](../reference/configuration.md#upload) |
| `Security` | Header di risposta, validazione delle richieste, rate limiting | [Sicurezza](security.md) |
| `WebSockets` | Limiti WebSocket e controllo dell'origine | [WebSocket](websockets.md) |
| `Compression` | gzip / Brotli | [File statici](static-files.md) |
| `Ssl` | TLS | [TLS](tls.md) |
| `OpenApi` | Il documento OpenAPI e la pagina Swagger | [OpenAPI](openapi.md) |
| `Cors` | Politica cross-origin | [CORS](cors.md) |
| `Log` | Log | [Risoluzione dei problemi](troubleshooting.md) |

## Da un file JSON {#from-a-json-file}

@sample config-json

`SaveToJson` scrive ogni opzione con il suo valore attuale, ed è un buon punto di partenza. Il caricamento segue poche regole:

* **Ogni chiave è facoltativa.** Ciò che il file non menziona mantiene il valore predefinito, quindi un file può essere breve come `{ "port": 9090 }`.
* **Le chiavi non distinguono maiuscole e minuscole**: `port`, `Port` e `PORT` sono la stessa chiave. Le chiavi sconosciute vengono ignorate.
* **Le dimensioni** nei gruppi `http` e `upload` accettano anche le forme brevi (`"maxBodySize": "2MB"`), e funzionano sia `maxBodySize` sia
  `MaxBodySizeBytes`.
* **Le chiavi rinominate nella 0.5** vengono ancora lette: `Debug` (ora `Log`), `SslSettings` (`Ssl`), `GlobalCors` (`Cors`), `WebSocketOptions` (`WebSockets`).
* **Un valore errato lancia `InvalidDataException`** indicando la proprietà che non va; non termina il processo.

```json
{
  "port": 9090,
  "staticFolderPath": "./www",
  "http": { "maxBodySize": "8MB", "keepAliveTimeout": 30 },
  "compression": { "enabled": true },
  "security": { "rateLimit": { "enabled": true, "permitLimit": 300 } }
}
```

> [!WARNING]
> `SaveToJson` scrive anche `Ssl.CertificatePassword`. Non mettere il file nel repository se contiene una password; costruisci invece la
> configurazione da codice, leggendo dal tuo archivio dei segreti o dalle variabili d'ambiente. HSB non legge da sé alcuna variabile d'ambiente.

## Header globali {#global-headers}

* `config.AddCustomGlobalHeader("X-Name", "value")` aggiunge un header a ogni risposta; `AddCustomGlobalCookie` fa lo stesso con un cookie.

## Più server in un processo {#several-servers-in-one-process}

Ogni `Server` ha la propria `Configuration`, i propri socket e le proprie route. Anche le sessioni (`Sessions`) e le identità (`Authentication`,
`Credentials`) appartengono alla configurazione. Le classi `[Controller]` scoperte automaticamente sono condivise per scelta: ogni controller
trovato negli assembly caricati viene registrato su ogni server.
