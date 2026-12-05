---
title: Sicurezza
section: Guides
order: 140
description: Cosa HSB protegge di default, cosa devi attivare e cosa resta responsabilità tua.
---

# Sicurezza {#security}

## Attivo di default {#on-by-default}

| Protezione | Dettagli |
|---|---|
| Parser delle richieste rigoroso | Rifiuta intestazioni malformate, trucchi con `Transfer-Encoding`, `Content-Length` duplicati, line feed isolati, versioni non valide; vedi [Comportamento HTTP](../reference/http-behavior.md) |
| Limiti | Intestazione 64 KB, 100 header, body 64 MB, 4096 connessioni contemporanee, 15 s per inviare gli header, 1000 richieste per connessione |
| Difesa dai client lenti | La scadenza degli header è un tempo totale; le connessioni persistenti inattive vengono chiuse dopo 30 s |
| Header di risposta | `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer` |
| Validazione delle richieste | Percorso ≤ 2048 caratteri, query ≤ 4096 caratteri e 128 parametri, ≤ 64 cookie, niente backslash o `..` codificati nel percorso |
| File statici sicuri | Risolti dentro la cartella; nessun elenco delle directory |
| Errori sicuri | Le pagine `5xx` non mostrano il testo dell'eccezione a meno che `config.Log.Enabled` sia attivo; i messaggi sono codificati in HTML |
| Header injection | Un valore di header che contiene un a capo lancia un'eccezione invece di essere inviato |
| Cross-site WebSocket hijacking | Solo stessa origine, a meno che tu non configuri le origini |
| Sessioni | Id casuali di 128 bit, `HttpOnly`, `SameSite=Lax`, archivio limitato |

## Attiva ciò che serve al tuo deploy {#turn-on-what-your-deployment-needs}

@sample security

### Rate limiting {#rate-limiting}

Un token bucket per IP del client: `PermitLimit` richieste si ricaricano ogni `RefillPeriodSeconds`, con `BurstLimit` come capienza. Oltre il limite
la risposta è `429` con `Retry-After` e, se `AddResponseHeaders` è attivo, gli header `X-RateLimit-*`. È **disattivato** di default perché i numeri
giusti dipendono dalla tua applicazione, e la chiave è l'indirizzo remoto TCP: dietro un reverse proxy tutti gli utenti condividono l'indirizzo del
proxy, quindi limita anche sul proxy, oppure non limitare affatto in HSB.

### Validazione dell'host {#host-validation}

`Security.Validation.AllowedHosts` rifiuta le richieste il cui `Host` non è in elenco (`403`). Difende dagli attacchi sull'header Host
(avvelenamento del reset password, cache poisoning) quando la tua applicazione costruisce link a partire da quell'header.

### HSTS {#hsts}

`AddStrictTransportSecurityHeader` dice ai browser di usare solo HTTPS per un anno. Attivalo quando tutto il sito funziona in HTTPS, perché è difficile tornare indietro.

## Cosa resta compito tuo {#what-stays-your-job}

* **Validare l'input.** HSB analizza le richieste, non conosce i tuoi dati. Controlla dimensioni, formati e intervalli, e usa query parametrizzate.
* **Codificare l'output.** L'HTML costruito da testo dell'utente va codificato; le risposte JSON devono dichiarare `application/json`.
* **Autorizzazione.** `[RequireAuth]` prova chi è il chiamante e un ruolo; decidere cosa *questo* chiamante può vedere è logica applicativa.
* **CSRF.** I browser inviano i cookie anche nelle richieste cross-site (`SameSite=Lax` copre i casi comuni). Per le route che modificano stato e
  si basano sui cookie, richiedi un token o un header personalizzato.
* **Segreti.** Non scrivere token o password nei log, e non metterli negli URL.
* **Dipendenze e macchina.** Tieni .NET aggiornato ed esegui il processo con un utente senza privilegi.

Vedi la [checklist di produzione](../recommendations/production-checklist.md).
