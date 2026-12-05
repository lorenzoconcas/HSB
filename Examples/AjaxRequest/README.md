# AjaxRequest

One handler for `GET` and `POST` on `/ajax` that answers only to requests made by scripts. `req.IsAjaxRequest` looks
for the `X-Requested-With: XMLHttpRequest` header; other requests get `405`.

```bash
dotnet run          # open http://localhost:8080
curl -i http://localhost:8080/ajax                                         # 405
curl -i -H 'X-Requested-With: XMLHttpRequest' http://localhost:8080/ajax   # 200
```

The page in `index.html` makes two calls: one with jQuery (loaded from its CDN), which adds the header and gets the
reply, and one with `fetch`, which does not add it and is refused: look at the browser console. Any client can send
the header, so it is a hint about the caller and not a protection.

**Run it only on your own machine:** `StaticFolderPath = "./"` serves the whole current folder, source code included.
A real application keeps its public files in a folder of their own, such as `wwwroot`.
