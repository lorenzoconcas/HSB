---
title: Static files and compression
section: Guides
order: 100
description: Serving a folder of files with caching validators, ranges and optional compression.
---

# Static files and compression

Set `StaticFolderPath` and HSB serves the files in it whenever no route matches the request.

@sample static-files

* `GET /` serves `index.html` of the folder if it exists (otherwise the HSB home page).
* The path is resolved **inside** the folder: `..` segments (also percent-encoded) and absolute paths are refused, so `/../secret.txt` is a `404`.
* The content type comes from the file extension.
* Files and the home page answer `GET` and `HEAD` only; any other method gets a `405` with `Allow: GET, HEAD`, unless a route
  handles it.
* A relative `StaticFolderPath` is relative to the **current directory of the process**, not to your executable.
* Directory listings are not served, unless the development file server below is on.

Names with spaces or accented letters are requested percent-encoded, as browsers do (`/my%20file.txt`). A path that encodes a
letter, a digit, `-._~` or a slash is answered `404`: it would be a second spelling of the same file, one that a check on
`req.Path` in a middleware would not recognise.

## Development file server

`config.ListFiles = true`, or the `--listFiles` command line argument, makes HSB behave like `python -m http.server`:

* files are served from `StaticFolderPath`, or from the current directory if it is not set;
* a folder answers with its `index.html` or `index.htm`, and with the list of its content when it has neither;
* a folder requested without the trailing slash is redirected to it, so relative links work;
* registered routes come first.

> [!WARNING]
> It shows and serves **every** file under the folder, hidden ones such as `.env` included. It is a development tool: never use it in
> production.

## Validators, conditional requests and ranges

Every file sent by `SendFile` (static folder or your own handler) carries `ETag`, `Last-Modified` and `Accept-Ranges: bytes`, and understands:

| Request header | Answer |
|---|---|
| `If-None-Match`, `If-Modified-Since` | `304 Not Modified`, no body, when the client already has the current version |
| `Range: bytes=0-99`, `bytes=100-`, `bytes=-500` | `206 Partial Content` with `Content-Range` (video seeking, resumable downloads) |
| A range outside the file | `416 Range Not Satisfiable` with `Content-Range: bytes */size` |
| `If-Range` | The range is applied only if the validator still matches |

Several ranges in one header are ignored (the whole file is sent), which the HTTP specification allows.

`StaticCacheControl` adds a `Cache-Control` value to these responses. A good starting point is `public, max-age=3600` for assets with
versioned names, or `no-cache` to make browsers revalidate (cheap with the `ETag`).

## Compression

Off by default. When enabled, bodies of at least `MinSizeBytes` (1 KB) with a text-like type (`text/*`, JSON, JavaScript, XML, SVG, NDJSON)
are compressed with Brotli or gzip, whichever the client prefers in `Accept-Encoding`:

```csharp
config.Compression.Enabled = true;
```

* Responses that could be compressed carry `Vary: Accept-Encoding`; static files get a separate `ETag` per encoding (`"...-br"`, `"...-gzip"`).
* Static files larger than `MaxStaticFileBytes` (1 MB), ranges, streams and bodies that do not shrink are sent as they are.
* Compression costs CPU. For static assets it is usually better to let a CDN or reverse proxy do it, or to ship pre-compressed files.

> [!WARNING]
> **BREACH.** Compressing a page that contains both a secret (CSRF token, session data) and text the attacker can influence lets
> them recover the secret from the compressed size. Use compression for public content, or keep secrets out of compressed responses.

## Embedded resources

With `ServeEmbeddedResource` and an `EmbeddedResourcePrefix`, files embedded in your assembly are served as the last fallback before `404`.
This is how a single-file application can carry its own web interface.
