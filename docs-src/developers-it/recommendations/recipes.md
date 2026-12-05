---
title: Ricette
section: Recommendations
order: 20
description: Piccole soluzioni collaudate a esigenze comuni: errori in JSON, IP del client dietro un proxy, avanzamento via WebSocket.
---

# Ricette {#recipes}

Ogni ricetta qui sotto è compilata ed esercitata dalla suite di test del repository.

## Un unico formato JSON per ogni errore {#one-json-error-format-for-every-failure}

Un'eccezione non gestita diventa una pagina `500`. Un middleware può trasformarla in JSON con un id che scrivi anche nei log, senza far
trapelare l'eccezione al client:

@sample recipe-errors

Per gli errori previsti (non trovato, input non valido) restituisci tu lo stato con `res.Json(new { error = "..." }, 404)`, così i client vedono la stessa forma.

## Il vero IP del client dietro un proxy {#the-real-client-ip-behind-a-proxy}

Il `ClientIp` di HSB è il proxy. Leggi `X-Forwarded-For` solo quando la richiesta arriva davvero da un proxy gestito da te, e conserva il
risultato negli items della richiesta:

@sample recipe-forwarded

Nel tuo codice usa il valore preso da `Items`. Nota che il rate limiter e il filtro IP di HSB continuano a usare l'indirizzo TCP.

## Avanzamento e notifiche via WebSocket {#progress-and-notifications-over-websocket}

`config.WebSocket(...)` restituisce l'endpoint, e l'endpoint può fare broadcast da qualsiasi punto (un job in background, un timer, un'altra richiesta):

@sample recipe-progress

## Proteggere un download {#protect-a-download}

Metti `[RequireAuth]` su un metodo di controller e invia il file con `SendFile`: la gestione di `ETag`, `Range` e richieste condizionali dei
[file statici](../guides/static-files.md) vale anche per lui, quindi i download grandi si possono riprendere.

@sample recipe-download

## Checklist per il codice nuovo {#checklist-for-new-code}

* Ogni ramo dell'handler invia esattamente una risposta?
* Ogni valore preso dalla richiesta è validato prima di finire in un percorso, in una query, in una pagina HTML o in un header?
* La route è protetta, e richiede un ruolo?
* Qual è il body più grande che accetta, e quel limite è configurato?
