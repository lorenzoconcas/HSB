---
title: Requests
section: Guides
order: 30
description: Reading the method, URL, query, headers, cookies, forms and JSON bodies from a Request.
---

# Requests

A `Request` is built once the whole head and body have been read and validated. It is read-only: you never modify the request,
you answer it.

@sample request-basics

| Member | What it holds |
|---|---|
| `Method` | `HttpMethod.Get`, `Post`, ... |
| `Path` | The path without the query string (`/inspect`) |
| `QueryString`, `RawTarget` | The part after `?`, and the request target exactly as sent |
| `Parameters` | Query string values and, for controllers, `:route` values (URL-decoded). Last value wins when a name repeats |
| `Headers` | Case-insensitive; repeated headers are joined with `, ` (except those that must not repeat, which are refused) |
| `Cookies` | The cookies the client sent (name to value) |
| `Body`, `RawBody` | The body as UTF-8 text, and the bytes |
| `ClientIp`, `ClientPort`, `IsTls` | The peer address of the **TCP connection** and whether it came over TLS |
| `Items` | Per-request storage shared with middleware |

## Query values, headers and cookies

Values from the query string can arrive as typed parameters, with defaults:

@styles query

Headers and cookies are read from the `Request`:

@styles headers

## Bodies

JSON, form and multipart bodies are all available once the handler runs:

@sample request-body

* `req.IsJson()` checks the `Content-Type`; deserialize `req.Body` with `System.Text.Json`.
* `req.GetFormData()` parses `application/x-www-form-urlencoded`:

@sample request-form

* `req.GetMultiPartFormData()` returns the parts of a `multipart/form-data` upload, see [Uploads](uploads.md).
* A body larger than `Http.MaxBodySizeBytes` never reaches your handler: the client gets `413`.
* To process a body while it arrives, see [Streaming the body](uploads.md#streaming-the-body).

## Good to know

> [!IMPORTANT]
> `ClientIp` is the address of whoever opened the TCP connection. Behind a reverse proxy that is the proxy, not the user: HSB does not
> read `X-Forwarded-For`. Rate limiting and the IP filter see the proxy's address too. See [Hosting](hosting.md).

* The query string is limited by `Security.Validation` (4096 characters and 128 parameters by default), cookies to 64 per request.
* A request that fails parsing or validation is answered before your handler is called, see [HTTP behaviour](../reference/http-behavior.md).
* The authenticated caller, when there is one, is `req.GetAuthContext()` ([Authentication](authentication.md)).
