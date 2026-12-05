---
title: Richieste
section: Guides
order: 30
description: Leggere metodo, URL, query, header, cookie, form e body JSON da una Request.
---

# Richieste {#requests}

Una `Request` viene costruita dopo che l'intera intestazione e il body sono stati letti e validati. È in sola lettura: la richiesta non si
modifica, le si risponde.

@sample request-basics

| Membro | Cosa contiene |
|---|---|
| `Method` | `HttpMethod.Get`, `Post`, ... |
| `Path` | Il percorso senza la query string (`/inspect`) |
| `QueryString`, `RawTarget` | La parte dopo `?`, e il target della richiesta esattamente come inviato |
| `Parameters` | Valori della query string e, per i controller, i valori `:route` (decodificati). Se un nome si ripete vince l'ultimo |
| `Headers` | Senza distinzione tra maiuscole e minuscole; gli header ripetuti sono uniti con `, ` (tranne quelli che non si possono ripetere, che vengono rifiutati) |
| `Cookies` | I cookie inviati dal client (nome → valore) |
| `Body`, `RawBody` | Il body come testo UTF-8, e i byte |
| `ClientIp`, `ClientPort`, `IsTls` | L'indirizzo remoto della **connessione TCP** e se è arrivata su TLS |
| `Items` | Spazio della singola richiesta, condiviso con i middleware |

## Valori della query, header e cookie {#query-values-headers-and-cookies}

I valori della query string possono arrivare come parametri tipizzati, con i default:

@styles query

Header e cookie si leggono dalla `Request`:

@styles headers

## Body {#bodies}

I body JSON, form e multipart sono tutti disponibili quando l'handler viene eseguito:

@sample request-body

* `req.IsJson()` controlla il `Content-Type`; deserializza `req.Body` con `System.Text.Json`.
* `req.GetFormData()` analizza `application/x-www-form-urlencoded`:

@sample request-form

* `req.GetMultiPartFormData()` restituisce le parti di un upload `multipart/form-data`, vedi [Upload](uploads.md).
* Un body più grande di `Http.MaxBodySizeBytes` non raggiunge mai il tuo handler: il client riceve `413`.
* Per elaborare un body mentre arriva, vedi [Leggere il body in streaming](uploads.md#streaming-the-body).

## Buono a sapersi {#good-to-know}

> [!IMPORTANT]
> `ClientIp` è l'indirizzo di chi ha aperto la connessione TCP. Dietro un reverse proxy è il proxy, non l'utente: HSB non legge
> `X-Forwarded-For`. Anche il rate limiting e il filtro IP vedono l'indirizzo del proxy. Vedi [Hosting](hosting.md).

* La query string è limitata da `Security.Validation` (di default 4096 caratteri e 128 parametri), i cookie a 64 per richiesta.
* Una richiesta che non supera l'analisi o la validazione riceve risposta prima che il tuo handler venga chiamato, vedi [Comportamento HTTP](../reference/http-behavior.md).
* Il chiamante autenticato, quando c'è, è `req.GetAuthContext()` ([Autenticazione](authentication.md)).
