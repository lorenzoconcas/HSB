---
title: Come funziona HSB
section: Start here
order: 20
description: I componenti di HSB e il percorso di una richiesta, dal socket al tuo handler e ritorno.
---

# Come funziona HSB {#how-hsb-works}

## I componenti {#the-pieces}

| Componente | Cos'è |
|---|---|
| `Configuration` | Tutto ciò che imposti prima dell'avvio del server: porta, limiti, route, middleware, TLS. Le route si registrano su di essa (`config.Get(...)`) |
| `Server` | Possiede i socket. `Start()` blocca, `StartAsync()` ritorna appena è in ascolto, `Stop()` lo chiude in modo pulito |
| `Request` | Una richiesta HTTP già analizzata: metodo, URL, header, query, cookie, body, indirizzo del client |
| `Response` | La via di ritorno verso il client. Chiami esattamente uno dei suoi metodi `Send*` |
| Middleware | Funzioni registrate con `config.Use(...)` che avvolgono ogni richiesta |

## Il percorso di una richiesta {#the-life-of-a-request}

1. **Accettazione.** Le connessioni oltre `Http.MaxConcurrentConnections` (4096 di default) vengono chiuse subito.
2. **TLS**, se configurato, una volta per connessione.
3. **Lettura dell'intestazione.** Tutti i byte degli header devono arrivare entro `Http.HeaderReadTimeoutSeconds` in totale (un client lento
   non può centellinarli all'infinito). Il parser è rigoroso: una sintassi errata riceve `400`, un target troppo lungo `414`, header troppo
   numerosi o troppo grandi `431`, un `Transfer-Encoding` non supportato `501`, una versione HTTP sconosciuta `505`.
4. **Lettura del body.** Sono supportati `Content-Length` e `chunked`; l'intero body viene letto prima che il tuo handler parta e deve stare
   entro `Http.MaxBodySizeBytes` (altrimenti `413`). Un client che ha inviato `Expect: 100-continue` riceve prima la risposta intermedia.
5. **Costruzione della `Request`.** Query string, cookie e header di autenticazione vengono analizzati, e si applicano le regole di `Security.Validation`.
6. **Filtro IP**, se `BlockMode` è impostato.
7. **Middleware.** I tuoi middleware `Use(...)` nell'ordine di registrazione, poi il rate limiter integrato (se attivo), poi gli header di
   sicurezza.
8. **Smistamento**, in quest'ordine:
   1. Il controllo CORS e la risposta a un preflight CORS
   2. Gli upgrade a WebSocket
   3. La route: minimal routes e controller (una richiesta `HEAD` senza una route propria usa quella `GET`)
   4. `[RequireAuth]`, poi **il tuo handler**
   5. Se nessuna route corrisponde: la home predefinita per `/`, poi i file statici, poi le risorse incorporate, poi `404`
9. **Risposta.** La risposta dichiara la propria lunghezza (o usa il trasferimento chunked) così la connessione si può riusare. Le connessioni
   persistenti servono la richiesta successiva con gli stessi passi, e le richieste in pipeline ricevono risposta in ordine.

## Regole da tenere a mente {#rules-to-keep-in-mind}

* **Invia esattamente una risposta.** Un handler che termina senza inviare nulla chiude la connessione (il client vede una risposta
  vuota); inviarne due è un bug.
* **Gli handler possono essere `async`.** Restituisci un `Task` e usa `await` liberamente. Anche un handler bloccante funziona, ma occupa
  un thread del pool finché resta bloccato.
* **Per ogni richiesta viene creata una nuova istanza del controller**, che ha bisogno di un costruttore pubblico senza parametri. Tieni lo
  stato in membri `static` o in un servizio creato da te.
* **Usa `Request.Items` per i dati della singola richiesta** condivisi tra middleware e handler.
* **Leggi le sessioni prima di rispondere.** `Request.GetSession()` crea il cookie di sessione al primo uso, e questo deve avvenire prima
  che gli header vengano scritti. Vedi [Sessioni](guides/sessions.md).

## Errori e risposte anticipate {#errors-and-early-answers}

Tutto ciò che il server rifiuta prima che parta il tuo codice riceve risposta da HSB stesso con una piccola pagina HTML (`400`, `403`, `404`,
`413`, `414`, `429`, `431`, `500`, ...). Un'eccezione lanciata da un handler diventa un `500` con un messaggio generico; i dettagli vengono
registrati nel log, e mostrati al client solo quando `config.Log.Enabled` è attivo. L'elenco completo è in [Comportamento HTTP](reference/http-behavior.md).
