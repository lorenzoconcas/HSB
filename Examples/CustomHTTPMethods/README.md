# CustomHTTPMethods

Routes are not limited to `GET` and `POST`. This one answers `TRACE`:

```csharp
c.Trace("/", (Response res) =>
{
    res.SendHtmlContent("<h1>Hello from TRACE</h1>");
});
```

```bash
dotnet run
curl -X TRACE http://localhost:8080/
```

A `GET` on the same path does not reach the handler: it shows HSB's built-in home page.
