---
title: Testing your application
section: Guides
order: 170
description: Start a real server inside a test, call it with HttpClient and stop it cleanly.
---

# Testing your application

Because a `Server` can be started and stopped from code, the best test for a route is a real request to a real server on a free port.

@sample testing

The helper picks a free port:

@sample testing-free-port

## Tips

* **Use a fresh server per test class**, with a free port each (tests run in parallel). The port can be taken between choosing it and
  binding it: if `StartAsync` throws a `SocketException`, pick another port and retry.
* **`StartAsync` returns once the socket is listening**, so the first request cannot arrive too early. `Dispose()` / `Stop()` close idle
  keep-alive connections and WebSockets at once; `StopAsync(timeout)` waits for requests in progress.
* **A stopped server cannot be restarted**: create a new `Server`.
* **Shared state**: `AuthenticationManager.Instance`, `AuthenticationSettings.Instance`, `SessionManager.GetInstance()` and the discovered
  `[Controller]` classes are shared by every server in the process. Use distinct tokens and paths in parallel tests.
* **Raw requests** are useful to test edge cases (malformed heads, pipelining, `Expect`): open a `TcpClient` and write the bytes yourself.
  HSB's own tests do this, see `Tests/HSB.Tests` in the repository for ready-made helpers (`TestServer`, `HttpTestClient`, `RawWsClient`).
* Set `config.HideBranding = true` to keep the test output clean, and `config.Debug.Enabled = true` to see what the server logs.
