# HelloWorld

A configuration and one route, written in the style of Express:

```csharp
c.Get("/", (Request req, Response res) =>
{
    res.SendHtmlContent("<h1>Hello world</h1>");
});

new Server(c).Start(true);
```

```bash
dotnet run          # http://localhost:8080
curl http://localhost:8080/
```

* `Address = ""` listens on every interface.
* Ports below 1024, such as 80, usually need administrator rights: hence 8080.
* `Start(true)` is meant to open a browser too, but the address it builds is malformed and on macOS no page reaches
  the server: open it yourself.
* `Start` blocks until the server is stopped (Ctrl+C here).
