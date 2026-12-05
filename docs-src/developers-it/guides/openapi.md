---
title: OpenAPI e Swagger
section: Guides
order: 160
description: La descrizione delle API che HSB genera dalle tue route, e come arricchirla.
---

# OpenAPI e Swagger {#openapi-and-swagger}

All'avvio HSB può leggere le tue route e costruire un documento OpenAPI 3.2. È **spento di default**, perché il documento elenca tutte le
route del server. Si accende con una riga:

```csharp
config.OpenApi.Mode = HSB.OpenApi.Mode.SwaggerOnly;
```

Il documento è allora servito su **`/openapi.json`** e una pagina Swagger UI su **`/api`**. Con `Full` ne viene anche scritta una copia in
`openapi.json` nella directory di lavoro (se la scrittura del file fallisce viene solo registrato un avviso). In una configurazione JSON:
`"openApi": { "mode": "swaggerOnly" }`.

@sample openapi-info

| `Mode` | Effetto |
|---|---|
| `Full` | Documento, pagina Swagger e file |
| `SwaggerOnly` | Documento e pagina Swagger, niente file |
| `FileOnly` | Solo il file |
| `Disabled` (default) | Nulla, e le route `/openapi.json` e `/api` sono libere per te |

## Arricchire il documento {#enrich-the-document}

Gli attributi sui metodi dei controller aggiungono riepilogo, descrizione, parametri e risposte documentate; `[ApiTag]` sulla classe raggruppa le operazioni.

@sample openapi-attributes

`[ApiResponse(200, "The order", typeof(Order))]` descrive il body JSON di una risposta (usa `typeof(Order[])` o `typeof(List<Order>)` per un
elenco). Senza un tipo la risposta ha solo la descrizione. Gli stessi attributi funzionano sulla lambda di una minimal route.

I parametri di route (`/:id`) vengono scritti come `{id}` e dichiarati automaticamente parametri di percorso obbligatori. Più metodi sullo
stesso percorso (`GET /orders` e `POST /orders`) condividono un unico path item.

### Risposte documentate {#documented-responses}

@styles documented

## Body delle richieste {#request-bodies}

I parametri marcati [`[NamedParameter(..., body: true)]`](routing.md#values-as-parameters) sono descritti come proprietà di un body JSON, con
quelli obbligatori indicati, così Swagger UI propone il body pronto da compilare. Un handler che analizza da sé `req.Body` non ha un body nel
documento: HSB non può conoscerne la forma.

## Autorizzazione in Swagger UI {#authorization-in-swagger-ui}

Non c'è nulla da configurare: le route con [`[RequireAuth]`](authentication.md) vengono descritte da ciò che hai già scritto.

* **Authorize** propone gli schemi che quelle route accettano e che sono attivi in `config.Authentication`: Bearer, Basic, e la chiave API con
  il nome di header che hai scelto. Swagger UI invia poi le credenziali con «Try it out».
* Solo le route protette mostrano il lucchetto. La loro descrizione elenca i ruoli consentiti, e viene documentato il `401` (e il `403` quando ci sono ruoli).
* `AuthType.Custom` non si può descrivere, perché solo il tuo validatore sa cosa legge. Un cookie di sessione non ha bisogno di un pulsante: il
  browser lo invia da sé.
* Il documento viene costruito alla creazione del server: imposta `config.Authentication` prima.

## Consigli {#advice}

* Il documento descrive **le tue route**, comprese quelle che preferiresti non pubblicare. Su un server pubblico lascia `Mode = Disabled`,
  oppure proteggi `/openapi.json` e il percorso di Swagger con un [middleware](middleware.md) che controlla le credenziali.
* I body di richiesta e risposta sono descritti solo se li annoti (`[ApiResponse]`, `[ApiResponseModel]`); le route non annotate mostrano
  `No summary provided`.
* Usa il documento per generare client (`openapi-generator`, NSwag) o per provare con Swagger UI.
