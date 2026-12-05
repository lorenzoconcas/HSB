# ControllerExample

Routes written as methods of a class marked `[Controller("/controller")]`. HSB finds the controller on its own and
fills the `Request` and `Response` fields of a new instance for every request.

```bash
dotnet run
curl http://localhost:8080/controller
curl http://localhost:8080/controller/sub/7
curl http://localhost:8080/controller/sub/7/ter/ada
curl 'http://localhost:8080/controller/param?id=3'
curl -X POST http://localhost:8080/controller
curl -X PUT http://localhost:8080/controller/custom
```

| Feature | Where |
|---|---|
| `[Get]`, `[Post]` and the general `[Route(path, method)]` | `Controller.cs` |
| `[NamedParameter("id", true)]`: a required value taken from the path (`:id`) or the query string, converted to `int` | `GetById`, `GetByParamId` |
| `[ApiTag]`, `[ApiSummary]`, `[ApiResponse]` and friends, which describe the API | `Controller.cs` |
| Swagger page and its address | `Program.cs` |
| CORS open to every origin | `Program.cs` |

The Swagger page is at <http://localhost:8080/swagger/index.html>. With `Mode.Full` the description is also written to
`openapi.json`.
