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
