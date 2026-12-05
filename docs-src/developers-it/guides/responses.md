---
title: Risposte
section: Guides
order: 40
description: Inviare testo, JSON, file, redirect, cookie e header, e le regole che ogni risposta segue.
---

# Risposte {#responses}

Un handler risponde con esattamente una chiamata `Send*`.

@sample response-kinds

| Metodo | Invia |
|---|---|
| `Send(string, mime, status)` | Un body di testo (UTF-8). Il tipo predefinito è `text/plain` |
| `Json(object, status)` | Un oggetto serializzato con `System.Text.Json` |
| `JsonText(string, status)` | Testo che è già JSON |
| `SendHtmlContent(html)`, `SendHtmlFile(path)` | HTML |
| `SendFile(path)` | Un file, con gestione di `ETag`, `Last-Modified`, `Range` e richieste condizionali |
| `SendFile(bytes, mime)` | Un array di byte con il suo content type |
| `Redirect(url, status)` | Un redirect (301, 302, 303, 307 o 308) |
| `SendCode(status)` | Uno stato senza body |
| `InitStream` / `AddStreamChunk` / `EndStream` | Un body [in streaming](streaming.md) |

## Redirect, pagine e download {#redirects-pages-and-downloads}

@styles redirect

## Header e cookie {#headers-and-cookies}

`SetHeader(name, value)` e `RemoveHeader` modificano la risposta prima dell'invio. `Configuration.AddCustomGlobalHeader` aggiunge un header
a ogni risposta. I cookie si scrivono con `AddCookie`:

@sample response-cookies

Nomi e valori degli header vengono controllati: un valore con un a capo (`\r`, `\n`) o un NUL lancia `ArgumentException`. Non copiare mai
input della richiesta in un header senza validarlo, ma un errore non può spezzare la risposta.

## Regole {#rules}

* **Esattamente una risposta.** Se un handler termina senza inviare nulla, la connessione viene chiusa e il client vede una risposta vuota.
* **Lunghezza dichiarata.** Ogni risposta indica la propria lunghezza (o è chunked), così la connessione si può riusare per la richiesta successiva.
* **`HEAD`.** Una richiesta `HEAD` riceve risposta dall'handler `GET` con gli stessi header e senza body; non devi scrivere nulla in più.
* **Byte grezzi.** `Response.SendRaw(byte[])` scrive i byte esattamente come sono, senza riga di stato né header, e poi chiude la connessione.
  Per inviare un body usa `SendFile(bytes, mime)`.
* **Testo di stato.** Tutti i codici di stato registrati vengono inviati con la loro frase standard.
* **Compressione.** Con `Compression.Enabled`, i body testuali di almeno 1 KB vengono compressi quando il client lo accetta, vedi
  [File statici e compressione](static-files.md).

## JSON {#json}

`Json(object)` di default serializza con indentazione e campi pubblici. Per un output compatto, più veloce e più piccolo, passa le tue
`JsonSerializerOptions`:

@sample response-json-options

Una stringa che è già JSON si invia con `JsonText`. `Json("text")` non compila: codificherebbe la stringa una seconda volta; se è proprio
quello che vuoi, scrivi `Json((object) "text")`.
