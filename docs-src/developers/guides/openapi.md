---
title: OpenAPI and Swagger
section: Guides
order: 160
description: The API description HSB generates from your routes, and how to enrich it.
---

# OpenAPI and Swagger

At start-up HSB reads your routes and builds an OpenAPI 3.2 document. It is served at **`/openapi.json`**, a Swagger UI page is served at
**`/api`**, and a copy is written to `openapi.json` in the working directory (a failure to write that file only logs a warning).

@sample openapi-info

| `Mode` | Effect |
|---|---|
| `Full` (default) | Document, Swagger page and the file |
| `SwaggerOnly` | Document and Swagger page, no file |
| `FileOnly` | Only the file |
| `Disabled` | Nothing, and the routes `/openapi.json` and `/api` are free for you |

## Enrich the document

Attributes on controller methods add a summary, a description, parameters and documented responses; `[ApiTag]` on the class groups operations.

@sample openapi-attributes

`[ApiResponse(200, "The order", typeof(Order))]` describes the JSON body of a response (use `typeof(Order[])` or `typeof(List<Order>)` for
a list). Without a type the response has only its description. The same attributes work on the lambda of a minimal route.

Route parameters (`/:id`) are written as `{id}` and declared as required path parameters automatically. Several methods on the same path
(`GET /orders` and `POST /orders`) share one path item.

## Advice

* The document describes **your routes**, including the ones you would rather not publish. Set `Mode = Disabled` on a public server, or protect
  `/openapi.json` and the Swagger path with a [middleware](middleware.md) that checks credentials.
* Request and response bodies are only described when you annotate them (`[ApiResponse]`, `[ApiResponseModel]`); routes you do not annotate
  show `No summary provided`.
* Use the document to generate clients (`openapi-generator`, NSwag) or to test with Swagger UI.
