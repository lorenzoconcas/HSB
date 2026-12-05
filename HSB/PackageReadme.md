# HSB

HSB (*Http Server Boxed*) is a small, explicit HTTP and WebSocket server for C# on .NET 10: attribute-based
controllers and minimal API mappings, streaming, HTTP/2, HTTP/3, TLS and security settings.

```bash
dotnet add package HSB --prerelease
```

```csharp
using HSB;

var config = new Configuration { Port = 8080 };
config.Get("/", (Response res) => res.Send("Hello from HSB"));
new Server(config).Start();
```

* [Project page](https://lorenzoconcas.github.io/HSB/)
* [Developer guide](https://lorenzoconcas.github.io/HSB/developers/) (also [in Italian](https://lorenzoconcas.github.io/HSB/developers/it/))
* [Examples](https://github.com/lorenzoconcas/HSB/tree/main/Examples)
* [Changelog](https://github.com/lorenzoconcas/HSB/blob/main/VERSIONS.md)

HSB needs the ASP.NET Core runtime. It is released under the
[Mozilla Public License 2.0](https://github.com/lorenzoconcas/HSB/blob/main/LICENSE.md): your application stays yours;
changes to the files of HSB stay open under the same license.
