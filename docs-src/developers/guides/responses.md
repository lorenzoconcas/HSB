---
title: Responses
section: Guides
order: 40
description: Sending text, JSON, files, redirects, cookies and headers, and the rules every response follows.
---

# Responses

A handler answers with exactly one `Send*` call.

@sample response-kinds

| Method | Sends |
|---|---|
| `Send(string, mime, status)` | A text body (UTF-8). The default type is `text/plain` |
| `Json(object, status)` / `SendJson` | An object serialized with `System.Text.Json` |
| `SendHtmlContent(html)`, `SendHtmlFile(path)` | HTML |
| `SendFile(path)` | A file, with `ETag`, `Last-Modified`, `Range` and conditional requests handled |
| `SendFile(bytes, mime)` | A byte array with a content type |
| `Redirect(url, status)` | A redirect (301, 302, 303, 307 or 308) |
| `SendCode(status)`, `E400()`, `E401()`, `E404()`, `E500()` | A status with no body |
| `InitStream` / `AddStreamChunk` / `EndStream` | A [streamed](streaming.md) body |

## Headers and cookies

`SetHeader(name, value)` and `RemoveHeader` change the response before it is sent. `Configuration.AddCustomGlobalHeader` adds a header to
every response. Cookies are written with `AddCookie`:

@sample response-cookies

Header names and values are checked: a value with a line break (`\r`, `\n`) or a NUL throws `ArgumentException`. Never copy request input
into a header without validating it, but a mistake cannot split the response.

## Rules

* **Exactly one response.** If a handler returns without sending, the connection is closed and the client sees an empty reply.
* **Declared length.** Every response states its length (or is chunked), so the connection can be reused by the next request.
* **`HEAD`.** A `HEAD` request is answered by the `GET` handler with the same headers and no body; you do not write anything for it.
* **Raw bytes.** `Response.Send(byte[])` writes bytes exactly as given, with no status line or headers, and closes the connection afterwards.
  Use `SendFile(bytes, mime)` to send a body.
* **Status text.** All registered status codes are sent with their standard reason phrase.
* **Compression.** With `Compression.Enabled`, text-like bodies of at least 1 KB are compressed when the client accepts it, see
  [Static files and compression](static-files.md).

## JSON

`Json(object)` serializes with indentation and public fields by default. For compact output, which is faster and smaller, use
`Json(obj, status, includeFields: false, writeIndented: false)` or your own `JsonSerializerOptions`:

```csharp
res.Json(order, new JsonSerializerOptions(JsonSerializerDefaults.Web), 200);
```

> [!NOTE]
> `res.Json("a string")` does not compile because it matches two overloads. Send text with `res.Send(text, "application/json")`.
