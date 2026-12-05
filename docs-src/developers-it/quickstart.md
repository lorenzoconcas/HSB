---
title: Avvio rapido
section: Start here
order: 10
description: Installa HSB, avvia un server e aggiungi le prime route.
---

# Avvio rapido {#quick-start}

## Requisiti {#requirements}

* SDK .NET 10
* Il runtime ASP.NET Core sulle macchine che eseguono il programma (è compreso nell'SDK)

## Aggiungere HSB a un progetto {#get-hsb-and-reference-it}

HSB è un [pacchetto NuGet](https://www.nuget.org/packages/HSB). Finché è in beta vanno richieste le versioni preliminari:

```bash
dotnet new console -o MyApp
cd MyApp
dotnet add package HSB --prerelease
```

Per lavorare invece dai sorgenti, per provare modifiche non ancora rilasciate o per modificare HSB, clona il repository e referenzia il progetto:

```bash
git clone https://github.com/lorenzoconcas/HSB.git
dotnet add reference ../HSB/HSB/HSB.csproj       # dalla cartella del tuo progetto
```

## Il primo server {#a-first-server}

@sample quickstart-hello

Avvialo con `dotnet run` e apri `http://localhost:8080/`. `Start()` blocca finché il server non viene fermato; per avviare HSB dentro un
altro programma (un test, un'applicazione desktop) usa invece `StartAsync()` e `Stop()`, vedi [Testare l'applicazione](guides/testing.md).

> [!TIP]
> `Port = 0` non significa «una porta qualsiasi libera»: HSB sceglie una porta a caso tra 1024 e 65535 e ti dice quale. Per i test
> scegli tu una porta libera (vedi [Test](guides/testing.md)).

## La stessa route in due stili {#the-same-route-in-two-styles}

Le route si possono scrivere come **minimal routes** sulla `Configuration`, oppure come metodi di un **controller**. Scegli lo stile che
preferisci: gli esempi con questo selettore, qui e nelle guide, seguono la tua scelta.

@styles hello

I controller vengono trovati da soli: basta che la classe sia nel tuo progetto. `GET /hello?name=Ada` risponde `Hello, Ada`.

Gli esempi omettono le righe `using`. Queste coprono quasi tutti i casi:

```csharp
using HSB;
using HSB.Routing;                  // [Controller], [Get], [NamedParameter]
using HSB.Auth;                     // [RequireAuth], AuthType
using HSB.Components.WebSockets;    // WebSocketConnection
using HSB.OpenApi.Attributes;       // [ApiSummary], [ApiResponse]
```

## Cosa hai senza configurare nulla {#what-you-get-without-configuring-anything}

* HTTP/1.1 con connessioni persistenti, pipelining ed `Expect: 100-continue`
* Un parser delle richieste rigoroso, con limiti di dimensione e di tempo
* Header di sicurezza (`nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy`) e validazione delle richieste
* File statici da `StaticFolderPath`, quando la imposti, con `ETag`, `Range` e richieste condizionali

## Passi successivi {#next-steps}

1. [Come funziona HSB](concepts.md): il percorso di una richiesta e il vocabolario usato ovunque.
2. [Routing](guides/routing.md) e [Controller](guides/routing.md#controllers) per la tua prima API.
3. [Configurazione](guides/configuration.md) per cambiare porte, limiti e comportamento.
4. [Sicurezza](guides/security.md) e la [checklist di produzione](recommendations/production-checklist.md) prima del deploy.
