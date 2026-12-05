---
title: HSB per sviluppatori
section: Start here
order: 0
description: Guide, riferimento e raccomandazioni per creare, proteggere ed eseguire applicazioni con HSB.
---

<div class="hero">

# HSB per sviluppatori {#hsb-for-developers}

Un server HTTP e WebSocket piccolo ed esplicito per C#. Queste pagine spiegano come funziona, come costruirci sopra, cosa fa ogni
impostazione e cosa consigliamo per la produzione.

<div class="cta">
<a class="btn primary" href="quickstart.md">Avvio rapido</a>
<a class="btn" href="concepts.md">Come funziona HSB</a>
<a class="btn" href="../api/index.md">Riferimento API</a>
</div>
</div>

## Dove andare {#where-to-go}

<div class="cards">
<a class="card" href="quickstart.md"><b>Avvio rapido</b><span>Un server funzionante in cinque minuti.</span></a>
<a class="card" href="guides/routing.md"><b>Routing</b><span>Minimal routes, controller e parametri di route.</span></a>
<a class="card" href="guides/websockets.md"><b>WebSocket</b><span>Endpoint, broadcast, limiti e controllo dell'origine.</span></a>
<a class="card" href="guides/authentication.md"><b>Autenticazione</b><span>Bearer, Basic, chiavi API, ruoli.</span></a>
<a class="card" href="guides/security.md"><b>Sicurezza</b><span>Cosa è attivo di default e cosa attivare.</span></a>
<a class="card" href="reference/configuration.md"><b>Opzioni di configurazione</b><span>Ogni opzione con il suo valore predefinito.</span></a>
<a class="card" href="reference/http-behavior.md"><b>Comportamento HTTP</b><span>Limiti, codici di stato, keep-alive, cosa non è supportato.</span></a>
<a class="card" href="recommendations/production-checklist.md"><b>Checklist di produzione</b><span>Prima di esporlo su internet.</span></a>
</div>

## Cos'è HSB, e cosa non è {#what-hsb-is-and-is-not}

HSB (*HttpServerBoxed*) implementa HTTP/1.1 e WebSocket direttamente sui socket. Non nasconde il protocollo: ricevi una
`Request` e una `Response`, e decidi tu cosa farne.

| È adatto a | Non è adatto a |
|---|---|
| Server incorporati e strumenti che espongono un endpoint HTTP | Grandi applicazioni che richiedono un ecosistema completo (identità, dati, template) |
| API JSON piccole e medie, servizi WebSocket e in streaming | Un fronte esposto ai browser su internet senza reverse proxy davanti (inoltre HTTP/3 non è disponibile su macOS) |
| Imparare come funziona un server web, con codice leggibile | Carichi di lavoro che richiedono un runtime supportato da un fornitore |

> [!NOTE]
> HSB è **pre-1.0**: la 0.5 ha chiuso l'API che la 1.0 congelerà ([regole di compatibilità](reference/compatibility.md)). Fino ad allora una release può ancora modificarla: fissa una release con tag e leggi le
> [novità](https://github.com/lorenzoconcas/HSB/blob/main/VERSIONS_ita.md) prima di aggiornare.
