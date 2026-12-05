# HelloWorldServlet

[HelloWorld](../HelloWorld/) written with an explicit `Program` class and `Main` method instead of top-level
statements. The handler asks only for what it uses:

```csharp
c.Get("/", (Response res) =>
{
    res.SendHtmlContent("<h1>Hello world</h1>");
});
```

```bash
dotnet run          # http://localhost:8080
```

A handler can declare the `Request`, the `Response`, both or neither, and HSB passes them in.
