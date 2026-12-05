# TokenAuthentication

A route that only a bearer token with the `admin` role can reach.

```bash
dotnet run          # open http://localhost:8080 and log in with admin / password123

curl -H 'Content-Type: application/json' -d '{"username":"admin","password":"password123"}' http://localhost:8080/login
curl -i http://localhost:8080/admin                                              # 401
curl -i -H 'Authorization: Bearer demo-admin-token' http://localhost:8080/admin  # 200
```

* `Program.cs` enables bearer authentication and registers one user and one token in `config.Credentials`.
* `POST /login` checks name and password with `req.Credentials.ValidateBasic` and answers with the token.
* `[RequireAuth(Roles = ["admin"])]` protects `/admin`; `req.GetAuthContext()` says who is calling.

It is deliberately minimal: the password and the token are fixed in the source, and the token is registered with
`lifetime: Timeout.InfiniteTimeSpan`. A real application creates a token for each login and lets it expire
(24 hours by default, see `config.Credentials.BearerTokenLifetime`). For logins kept in a session cookie see [FileDrop](../FileDrop/).
