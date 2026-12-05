---
title: CORS
section: Guides
order: 130
description: Consenti ai browser di altre origini di chiamare la tua API, con il preflight gestito per te.
---

# CORS {#cors}

I browser impediscono a una pagina di leggere le risposte di un'altra origine, a meno che il server non lo consenta. Imposta una sola politica per tutto il server:

@sample cors

Come la applica HSB:

| Richiesta | Risultato |
|---|---|
| Nessun header `Origin` (pagine della stessa origine, curl, altri server) | Non è una richiesta cross-origin: sempre consentita, senza header CORS |
| `Origin` nell'elenco consentito | Consentita; la risposta riceve `Access-Control-Allow-Origin: <quell'origine>`, `Vary: Origin` e `Access-Control-Expose-Headers` |
| `Origin` non in elenco | `403 CORS not allowed`; il browser blocca la chiamata |
| Preflight (`OPTIONS` con `Access-Control-Request-Method`) | HSB risponde `204` con `Access-Control-Allow-Methods`, `-Headers` e `Access-Control-Max-Age: 600`; non serve una route |
| Metodo o header non in elenco | `403` |

* Un **elenco vuoto significa «tutto»**: `new Cors()` consente qualsiasi origine, metodo e header, e risponde `Access-Control-Allow-Origin: *`. La voce `"*"` fa lo stesso.
* I nomi degli header si confrontano ignorando le maiuscole (i browser li inviano in minuscolo); origini e metodi devono corrispondere esattamente.
* Le credenziali (`Access-Control-Allow-Credentials`) non vengono inviate. I browser comunque non consentono `*` insieme alle credenziali; elenca origini esplicite.
* La stessa politica è usata dal [controllo dell'origine dei WebSocket](websockets.md#which-origins-may-connect).

> [!TIP]
> Se pagina e API sono sulla stessa origine (HSB serve entrambe), CORS non serve affatto. Lascia `Cors` non impostato.

CORS protegge i browser degli utenti, non è un controllo di accesso per la tua API: curl lo ignora. Per quello usa l'[autenticazione](authentication.md).
