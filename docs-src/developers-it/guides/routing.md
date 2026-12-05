---
title: Routing
section: Guides
order: 20
description: Minimal routes, controller, parametri di route e come viene scelto un percorso.
---

# Routing {#routing}

HSB offre due modi di definire le route, che si possono mescolare liberamente nella stessa applicazione.

## Minimal routes {#minimal-routes}

Una chiamata per route sulla `Configuration`: `Get`, `Post`, `Put`, `Delete`, `Patch`, `Head`, `Options`, `Trace`, `Connect` e
[`Query`](https://www.rfc-editor.org/rfc/rfc10008.html).

@sample routing-minimal

Un handler è un delegato i cui parametri sono di solito `Request` e `Response`, in qualsiasi ordine.
Può essere `async` (restituisci `Task`, mai `async void`). Può anche ricevere la `Configuration`, e valori
[`[NamedParameter]`](#values-as-parameters) presi dalla route, dalla query string o dal body. I percorsi possono avere
[segmenti `:nome`](#route-parameters), come nei controller:

@sample routing-parameters

## Controller {#controllers}

Un controller è una normale classe marcata `[Controller("/prefisso")]` con un metodo per route. Ogni controller trovato negli assembly
caricati viene registrato alla creazione del server.

Per sceglierli tu, per esempio quando un processo esegue più server, disattiva la scoperta automatica e nominali:

```csharp
config.DiscoverControllers = false;
config.AddController<UsersController>();
```

`[Controller("/x", AutoDiscover = false)]` esclude un controller dalla scoperta, ed `enabled: false` lo disattiva del tutto.

@sample controller-basic

| Attributo | Significato |
|---|---|
| `[Controller("/path")]` | Prefisso di tutte le route della classe |
| `[Get("/p")]`, `[Post]`, `[Put]`, `[Delete]`, `[Patch]`, `[Head]`, `[Options]`, `[Query]` | La route di un metodo |
| `[Route("/p", HttpMethod.X)]` | Lo stesso, con il metodo esplicito |
| `[Ws("/p")]` | Un [endpoint WebSocket](websockets.md) |
| `[RequireAuth(...)]` | [Autenticazione e ruoli](authentication.md) |

### Iniezione nei campi {#field-injection}

I campi di tipo `Request` e `Response`, anche ereditati, vengono valorizzati prima che il tuo metodo parta:

@sample controller-injection

### Valori come parametri {#values-as-parameters}

`[NamedParameter]` prende un valore della route o della query, oppure con `body: true` una proprietà di un body JSON, come parametro tipizzato:

@sample controller-values

* I valori di route e query possono essere stringhe, numeri, `bool`, enum, `Guid`, date e orari, e le rispettive forme nullable. Vengono sempre letti
  con la cultura invariante. Le proprietà del body possono essere di qualsiasi tipo che `System.Text.Json` sappia valorizzare.
* Un valore incompatibile, o un body che non è un oggetto JSON, riceve `400` prima che il tuo metodo parta.
* Un valore mancante lascia al parametro il suo default C#; con `required: true` è un `400`.
* `[RequireAuth]` e gli altri intercettori vengono eseguiti prima, quindi un chiamante respinto non scopre nulla sui parametri.

> [!NOTE]
> Per **ogni richiesta viene creata una nuova istanza del controller**, che richiede un costruttore pubblico senza parametri e viene poi
> rilasciata se è `IDisposable` o `IAsyncDisposable`. I campi non sono condivisi tra le richieste; tieni lo stato condiviso in membri `static`
> o in un tuo servizio.

### Controlli all'avvio {#checked-at-start-up}

Il server rifiuta di avviarsi, con una `InvalidOperationException` che nomina il metodo, se un controller o un handler non potrebbe mai
funzionare: un tipo di parametro non supportato, `async void` o un valore di ritorno, un metodo di route `static`, nessun costruttore pubblico
senza parametri, due route di controller con lo stesso metodo e percorso, o una route `[StreamBody]` che vuole valori dal body.

## Una risorsa completa {#a-complete-resource}

Elenco, lettura, creazione, modifica e cancellazione, con i valori che arrivano già tipizzati:

@styles crud

Un id che non è un numero, o un `text` mancante, riceve `400` prima che parta il tuo codice.

## Parametri di route {#route-parameters}

In entrambi i tipi di route un segmento `:nome` corrisponde a un segmento non vuoto del percorso e il suo valore finisce, decodificato dal
percent-encoding, in `req.Parameters["nome"]`, insieme ai parametri della query string (`/api/users/7?verbose=1` dà `id` e `verbose`). Una barra
codificata resta `%2F`. Il valore è ciò che il client ha inviato: controllalo prima di usarlo in un percorso di file o in una query.

## Come viene scelto un percorso {#how-a-path-is-matched}

1. Una route con il percorso scritto per intero vince su una con segmenti `:nome` (`/users/me` prima di `/users/:id`); tra quelle con segmenti
   da riempire vince quella che ha un segmento letterale più a sinistra.
2. Il metodo deve corrispondere. Una richiesta `HEAD` senza una route `Head` è servita dalla route `Get`, senza body.
3. I percorsi distinguono maiuscole e minuscole, e la barra finale non fa differenza. Il prefisso di un controller e il percorso della route
   vengono uniti con esattamente una barra, comunque tu li scriva.
4. Se nulla corrisponde: la home per `/`, poi i [file statici](static-files.md), poi le risorse incorporate, poi `404`.

## Insidie {#pitfalls}

* Una stringa che è già JSON si invia con `res.JsonText(json)`; `res.Json(...)` serializza oggetti.
* Tra due minimal routes con lo stesso metodo e percorso, o tra una minimal route e una route di controller, vince la minimal registrata per
  prima; il server registra un avviso. I nomi non distinguono le route: `/items/:id` e `/items/:name` sono lo stesso percorso.
* Gli handler devono inviare esattamente una risposta. Vedi [Come funziona HSB](../concepts.md#rules-to-keep-in-mind).
