---
title: OpenAPI and Swagger
section: Guides
order: 160
description: The API description HSB generates from your routes, and how to enrich it.
---

# OpenAPI and Swagger

HSB can read your routes at start-up and build an OpenAPI 3.2 document. It is **off by default**, because the document lists every route
of the server. Turn it on with one line:

```csharp
config.OpenApi.Mode = HSB.OpenApi.Mode.SwaggerOnly;
```

The document is then served at **`/openapi.json`** and a Swagger UI page at **`/api`**. With `Full` a copy is also written to `openapi.json`
in the working directory (a failure to write that file only logs a warning). In a JSON configuration: `"openApi": { "mode": "swaggerOnly" }`.

@sample openapi-info

| `Mode` | Effect |
|---|---|
| `Full` | Document, Swagger page and the file |
| `SwaggerOnly` | Document and Swagger page, no file |
| `FileOnly` | Only the file |
| `Disabled` (default) | Nothing, and the routes `/openapi.json` and `/api` are free for you |

## Enrich the document

Attributes on controller methods add a summary, a description, parameters and documented responses; `[ApiTag]` on the class groups operations.

@sample openapi-attributes

`[ApiResponse(200, "The order", typeof(Order))]` describes the JSON body of a response (use `typeof(Order[])` or `typeof(List<Order>)` for
a list). Without a type the response has only its description. The same attributes work on the lambda of a minimal route.

Route parameters (`/:id`) are written as `{id}` and declared as required path parameters automatically. Several methods on the same path
(`GET /orders` and `POST /orders`) share one path item.

### Documented responses

@styles documented

## Request bodies

Parameters marked [`[NamedParameter(..., body: true)]`](routing.md#values-as-parameters) are described as the properties of a JSON
request body, with the required ones marked, so Swagger UI offers the body ready to fill in. A handler that parses `req.Body` itself
has no body in the document: HSB cannot know its shape.

## Authorization in Swagger UI

Nothing to configure: routes with [`[RequireAuth]`](authentication.md) are described from what you already wrote.

* **Authorize** offers the schemes those routes accept and that are enabled in `config.Authentication`: Bearer, Basic, and the API key
  with the header name you chose. Swagger UI then sends the credentials with "Try it out".
* Only protected routes show a lock. Their description lists the allowed roles, and `401` (and `403` when there are roles) is
  documented.
* `AuthType.Custom` cannot be described, because only your validator knows what it reads. A session cookie needs no button: the
  browser sends it on its own.
* The document is built when the server is created: set `config.Authentication` before that.

## Advice

* The document describes **your routes**, including the ones you would rather not publish. Leave `Mode = Disabled` on a public server, or protect
  `/openapi.json` and the Swagger path with a [middleware](middleware.md) that checks credentials.
* Request and response bodies are only described when you annotate them (`[ApiResponse]`, `[ApiResponseModel]`); routes you do not annotate
  show `No summary provided`.
* Use the document to generate clients (`openapi-generator`, NSwag) or to test with Swagger UI.
