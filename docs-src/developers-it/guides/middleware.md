---
title: Middleware
section: Guides
order: 50
description: Codice che avvolge ogni richiesta: tempi, id di richiesta, modalità manutenzione, controlli personalizzati.
---

# Middleware {#middleware}

Un middleware avvolge ogni richiesta, ed è il modo in cui si estende HSB. Viene eseguito nell'ordine di registrazione, prima del rate limiter
integrato, degli header di sicurezza e del routing.

@sample middleware-timing

Tutto ciò che segue `await next()` viene eseguito quando il resto della pipeline, handler compreso, ha finito. Un middleware che non chiama
`next()` termina la richiesta: deve inviare lui la risposta.

@sample middleware-short-circuit

## Passare dati all'handler {#passing-data-to-the-handler}

`ctx.Items` (e `ctx.Request.SetItem` / `TryGetItem`) sono lo spazio della singola richiesta:

@sample middleware-items

## Sapere quale handler risponderà {#knowing-which-handler-will-answer}

La route viene scelta prima che i middleware partano: `ctx.Handler` è il suo metodo (per un controller `[Ws]`, il metodo WebSocket), quindi un
middleware può agire in base agli attributi che metti sugli handler.

@sample middleware-attribute

@sample middleware-handler

## Cosa usare per cosa {#what-to-use-for-what}

| Esigenza | Usa |
|---|---|
| Log, tempi, id di richiesta, header su ogni risposta | Un middleware |
| Rifiutare una categoria di richieste (user agent, un header, una finestra di manutenzione) | Un middleware che non chiama `next()` |
| Consentire o bandire indirizzi IP | `BlockMode` e `PermanentIpList` ([sicurezza](security.md)), applicati prima di ogni middleware |
| Proteggere una route | [`[RequireAuth]`](authentication.md) |
| Regole cross-origin | [`Cors`](cors.md) |

I middleware vengono eseguiti per ogni richiesta, comprese quelle che finiscono in `404`, ma non per i frame WebSocket dopo l'handshake.
