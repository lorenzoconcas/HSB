# JSONResponse

`res.Json` serialises an object and sets the content type:

```csharp
c.Get("/", (Request req, Response res) =>
{
    Dictionary<string, string> obj = new() { { "key1", "value1" }, { "key2", "value2" } };
    res.Json(obj);
});
```

```bash
dotnet run
curl http://localhost:8080/
```

Any serialisable object works, anonymous ones included: `res.Json(new { message = "ok" })`. A status code can follow:
`res.Json(new { error = "not found" }, 404)`.
