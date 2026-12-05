# FormHandling

`GET /` sends an HTML form; `POST /form` reads what was submitted.

```bash
dotnet run          # open http://localhost:8080
curl -d 'name=Ada&surname=Lovelace' http://localhost:8080/form
```

* `req.IsFormUpload()` tells whether the body is a form; the example answers `400` otherwise.
* `req.GetFormData()` returns the fields, read with `form.Get("name")`.

What a visitor typed goes into the page only after `System.Net.WebUtility.HtmlEncode`: without it, anyone could inject
markup and scripts.
