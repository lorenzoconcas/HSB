# HSB examples

Every folder is a small program that references the library in `../HSB`. Run one from its own folder, because some of
them use paths relative to it:

```bash
cd Examples/HelloWorld
dotnet run
```

Unless its page says otherwise, an example listens on port `8080` of every network interface: other machines of your
network can reach it. Set `Address = "127.0.0.1"` to keep it to your own.

With the default settings HSB also serves an API page at `/api` and writes `openapi.json` in the current folder; set
`config.OpenApi.Mode` to change that.

## Where to start

| Example | Shows |
|---|---|
| [Empty](Empty/) | The smallest server: one line |
| [HelloWorld](HelloWorld/) | A configuration and a first route |
| [HelloWorldServlet](HelloWorldServlet/) | The same inside a `Program` class, asking only for the response |
| [JSONResponse](JSONResponse/) | Answering with JSON |
| [FormHandling](FormHandling/) | Reading a submitted HTML form |
| [AjaxRequest](AjaxRequest/) | Serving a page and recognising the requests its scripts make |
| [CustomHTTPMethods](CustomHTTPMethods/) | A route for a less common method, `TRACE` |
| [StreamingResponse](StreamingResponse/) | An answer sent piece by piece |
| [ControllerExample](ControllerExample/) | Controllers, route and query parameters, Swagger |
| [TokenAuthentication](TokenAuthentication/) | Bearer tokens and roles with `[RequireAuth]` |
| [SSL](SSL/) | HTTPS with a development certificate |
| [FileListing](FileListing/) | A development file server |
| [LaunchableExample](LaunchableExample/) | A server built as a library and started by the launcher |

## Complete applications

| Example | Shows |
|---|---|
| [FileDrop](FileDrop/) | Session login, roles, streaming uploads, live updates over WebSocket, a SQLite user store |
| [BackofficeDemo](BackofficeDemo/) | A larger application with a Vue frontend: bearer authentication, middleware, security settings |

The [developer guide](https://lorenzoconcas.github.io/HSB/developers/) explains the features used here.
