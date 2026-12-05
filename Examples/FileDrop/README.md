# FileDrop

A drop box for the files of your network: log in from a browser, drag files onto the page, and every other open page
sees them arrive. It is a small but complete application, meant to be read.

## Run it

```bash
cd Examples/FileDrop
dotnet run                                   # http://127.0.0.1:8090, this machine only
dotnet run -- --lan                          # reachable by the other devices of the network
dotnet run -- --port 9000 --data ./drop      # another port, another place for users and files
```

There are no built-in accounts: **the first user to register is the administrator**, the following ones are guests.
Register yours before using `--lan`.

| Role | List and download | Upload and delete |
|---|---|---|
| `admin` | yes | yes |
| `guest` | yes | no |

## What it shows

| Feature | Where |
|---|---|
| Login kept in a session: `[RequireAuth(AuthType.Custom)]` and a custom validator | `SessionLogin.cs` |
| A new session id at login, session destroyed at logout | `Api/AuthController.cs` |
| Roles on single routes | `Api/FilesController.cs` |
| Uploads streamed to disk with `[StreamBody]`, up to 5 GB | `Api/FilesController.cs` |
| A WebSocket that requires the session, and messages sent to it from ordinary routes | `Api/EventsController.cs` |
| A middleware of your own, applied to the routes marked with an attribute | `LoginThrottle.cs` |
| Salted password hashes and SQL parameters | `Users/` |
| A page that uses all of it, without frameworks | `wwwroot/` |

## API

Bodies are JSON, except the content of the files. Errors have a fitting status and, from these routes,
`{ "error": "..." }`.

| Method and path | Who | Success | Refused with |
|---|---|---|---|
| `POST /auth/register` `{username, password}` | anyone | `201` `{username, role}` | `400` empty name or password under 8 characters, `409` name taken (ignoring case), `429` |
| `POST /auth/login` `{username, password}` | anyone | `200` `{username, role}` and the session cookie | `401`, `429` |
| `GET /auth/me` | logged in | `200` `{username, role}` | `401` |
| `POST /auth/logout` | anyone | `204` | |
| `GET /api/files` | `admin`, `guest` | `200` `[{name, size, modified}]`, newest first | `401` |
| `GET /api/files/:name` | `admin`, `guest` | the file, as an attachment | `401`, `404` |
| `PUT /api/files/:name`, the body is the file | `admin` | `201` `{name}` | `400` name not allowed, `401`, `403`, `409` name taken, `413` too large |
| `DELETE /api/files/:name` | `admin` | `204` | `401`, `403`, `404` |
| `WS /api/events` | `admin`, `guest` | `{"type":"files-changed"}` after every change | `401` |

The Swagger page is at `/api`.

From a terminal, `curl` keeps the session in a cookie file:

```bash
curl -H 'Content-Type: application/json' -d '{"username":"ada","password":"correct horse"}' http://127.0.0.1:8090/auth/register
curl -c jar -H 'Content-Type: application/json' -d '{"username":"ada","password":"correct horse"}' http://127.0.0.1:8090/auth/login
curl -b jar -T photo.jpg http://127.0.0.1:8090/api/files/photo.jpg
curl -b jar http://127.0.0.1:8090/api/files
curl -b jar -c jar -X POST http://127.0.0.1:8090/auth/logout
```

## How it works

**Why a session and not a bearer token.** A download link and the WebSocket of a browser cannot add an
`Authorization` header; a cookie is sent on its own. HSB marks it `HttpOnly` and `SameSite=Lax`.

**Checking who calls.** `[RequireAuth(AuthType.Custom)]` calls `CustomContextValidator`, which reads the user name
from the session and the role from the database. It looks for the cookie first, so anonymous requests do not create
sessions. `[RequireAuth]` without a type accepts only bearer tokens. Hiding the buttons in the page protects nothing:
the roles on the routes do.

**Logging in and out.** `req.RegenerateSession()` gives the session a new id once the password has been checked, so an
id planted before the login is useless. `req.DestroySession()` ends it, and the old cookie is refused from then on.

**Uploading.** The body of `PUT` is the file itself, read from `req.BodyStream` while it arrives. It goes to a hidden
temporary file that is renamed only when complete, so interrupted uploads never appear and existing files are never
overwritten. Names containing path separators or starting with a dot are refused, and downloads are always
attachments.

**Live updates.** Each page keeps a WebSocket open. After a change, the route answers and then calls
`config.GetWebSocketEndpoint("/api/events")` and `BroadcastAsync`. The task returned is already running: await it.
The message carries no data; the page reads the list again through the protected route.

**Controllers and shared objects.** A controller is created for every request, so the user store and the file store
are set up once in `Program.cs` and reached through `App`. Controller fields receive only the `Request` and the
`Response`; the `Configuration` is asked for as a method parameter.

## Limits

This is an example, not a product.

* Sessions are kept in memory: restarting the server logs everybody out.
* `--lan` serves plain HTTP, so passwords cross the network unencrypted. Configure TLS before relying on it (see
  [SSL](../SSL/)).
* A role is read at every request, but a WebSocket already open stays open after a role change or a logout. It only
  ever says that something changed.
* There is no page to manage users. Users and files are in `data/` next to the program
  (`bin/Debug/net10.0/data` with `dotnet run`); delete it to start again.
* The throttle counts attempts per address and per minute, in memory.
