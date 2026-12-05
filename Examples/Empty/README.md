# Empty

The smallest HSB program:

```csharp
using HSB;

new Server().Start();
```

```bash
dotnet run          # http://localhost:8080
```

Without any configuration the server listens on port 8080 of every interface and has no routes of its own: `/` shows
HSB's built-in home page, and `/api` the API page. Use it as the starting point of a new project.
