---
title: Uploads
section: Guides
order: 90
description: Receiving multipart/form-data uploads safely, and the limits that apply.
---

# Uploads

`multipart/form-data` requests are parsed for you. Fields and files are available through `req.GetMultiPartFormData()`.

@sample upload

| Member | |
|---|---|
| `form.GetFiles()` | The file parts |
| `form.GetParts()` | All parts, fields included |
| `file.FileName` | The name **the client sent**. Treat it as untrusted text |
| `file.ContentType`, `file.Length` | The declared type and the size |
| `file.GetBytes()` | The content in memory |
| `file.SaveToDisk(folder)` | Writes the file into `folder` using only the last segment of the client's name (`../../x` and absolute paths cannot escape) |

`SaveToDisk` needs the folder to exist. When the client's name is unusable (empty, `..`) a generated name `file_<hex>.<ext>` is used.

## Streaming the body

Normally HSB receives the whole body before calling your code (multipart files go to temporary files). For large or open-ended bodies mark
the route `[StreamBody]` and read `req.BodyStream` yourself:

@sample stream-body

* Middleware, `[RequireAuth]` and the other checks run **before** the body is received; a client that sent `Expect: 100-continue` is told to
  go ahead only when you first read.
* `MaxBytes` is the limit of the route; without it `Http.MaxBodySizeBytes` applies. Past the limit the client gets `413`.
* Read asynchronously, once. `req.Body` and `req.RawBody` throw on these requests, and multipart bodies arrive raw, not parsed.
* A client that stalls for `Http.BodyReadTimeoutSeconds`, or disconnects half way, makes the read throw `IOException`. A truncated body is
  never reported as complete. If you let the exception through, HSB answers with the matching status (`408`, `413` or `400`).
* If you answer without reading everything, the response is delivered and the connection is then closed.
* `Upload.MaxConcurrentUploads` and the other `Upload` limits do not apply: they belong to multipart parsing. Limit concurrency yourself
  if the route needs it.
* **HTTP/2 and HTTP/3:** the body is streamed too. The client only gets more flow-control credit as you read, so a slow handler slows the
  upload instead of filling memory. On HTTP/3 QUIC's own windows do this; on HTTP/2 at most `Http2.InitialStreamWindowSizeBytes` per request and `Http2.ConnectionWindowSizeBytes` per connection are
  buffered. Streams of one connection share the latter, so several uploads left unread hold the others back.

### Example: a file sent as the body

The client sends the file itself (`curl -T photo.jpg http://localhost:8080/incoming/photo.jpg`), without multipart:

@styles raw-upload

## Limits

| Option | Default | Notes |
|---|---|---|
| `Http.MaxBodySizeBytes` | 64 MB | **The whole request.** A larger upload is refused with `413` before it is read |
| `Upload.MaxFileSizeBytes` | 2 GB | One file |
| `Upload.MaxFormFieldSizeBytes` | 1 MB | One text field |
| `Upload.MaxParts` | 1000 | Fields plus files (`413` beyond it) |
| `Upload.MaxConcurrentUploads` | 10 | More at the same time get `429` |
| `Upload.TimeoutSeconds` | 300 | |
| `Upload.RejectInvalidMimeType` | true | Refuses a part whose declared `Content-Type` is not a valid media type |
| `Upload.TempPath` | `./temp` | Uploaded data is stored here while the request runs; the files are deleted afterwards |

> [!IMPORTANT]
> To accept files larger than 64 MB raise **both** `Http.MaxBodySizeBytes` and `Upload.MaxFileSizeBytes`.

## Doing it safely

* **Never use `FileName` to build a path yourself.** Use `SaveToDisk`, or generate your own name and keep the original only as metadata.
* **Check the content, not only the extension.** `ContentType` is whatever the client claims.
* **Store uploads outside the static folder**, otherwise anyone can request a file they uploaded (for example an HTML file with a script).
* **Limit who can upload**: put `[RequireAuth]` on the route and tune `MaxConcurrentUploads` and `MaxBodySizeBytes` for your disk and memory.
* **Scan or re-encode** files you will show to other people (images, documents).
