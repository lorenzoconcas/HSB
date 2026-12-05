# FormHandling

`GET /` sends an HTML form; `POST /form` reads what was submitted.

```bash
dotnet run          # open http://localhost:8080
curl -d 'name=Ada&surname=Lovelace' http://localhost:8080/form
```

* `req.IsFormUpload()` tells whether the body is a form; the example answers `400` otherwise.
* `req.GetFormData()` returns the fields, read with `form.Get("name")`.

**Do not copy the reply as it is:** it puts the submitted text straight into the HTML, so a visitor can inject markup
and scripts. In a real application encode it first, for example with `System.Net.WebUtility.HtmlEncode`.
