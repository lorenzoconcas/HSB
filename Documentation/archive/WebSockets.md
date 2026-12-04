# WebSockets

HSB maps WebSockets as endpoint handlers. A WebSocket route can be registered directly on
`Configuration` or declared inside a controller with `[Ws]`.

## Configuration style

```cs
using HSB;

var config = new Configuration();

config.WebSocket("/ws", socket =>
{
    socket.OnOpen(() => socket.Send("connected"));

    socket.OnMessage(msg =>
    {
        socket.Send("echo:" + msg.Text);
    });

    socket.OnClose(() =>
    {
        Console.WriteLine("closed");
    });
});
```

## Controller style

```cs
using HSB.Components.Controller;
using HSB.Components.WebSockets;

[Controller("/realtime")]
public class RealtimeController
{
    [Ws("/chat")]
    public void Chat(WebSocketConnection socket)
    {
        socket.OnOpen(() => socket.Send("connected"));

        socket.OnMessage(msg =>
        {
            socket.Send("echo:" + msg.Text);
        });
    }
}
```

Controller paths are combined with the WebSocket path. The example above maps
`/realtime/chat`.

## Async handlers

```cs
config.WebSocket("/events", socket =>
{
    socket.OnMessage(async msg =>
    {
        await socket.SendAsync("received:" + msg.Text);
    });
});
```

The setup delegate itself can also be async:

```cs
config.WebSocket("/ws", async socket =>
{
    await Task.Yield();

    socket.OnMessage(async msg =>
    {
        await socket.SendAsync("echo:" + msg.Text);
    });
});
```

## WebSocketConnection

`WebSocketConnection` exposes the connection state, request context and lifecycle hooks:

| Member | Description |
| ------ | ----------- |
| `Id` | Unique connection id |
| `Path` | Requested WebSocket path |
| `Request` / `Response` | HSB request and response objects |
| `Headers` | Request headers snapshot |
| `Query` | Query string parameters snapshot |
| `IsOpen` | Whether the connection is open |
| `Send(...)` / `SendAsync(...)` | Send text or binary data |
| `Close()` / `CloseAsync()` | Close the connection |
| `OnOpen(...)` | Register open handlers |
| `OnMessage(...)` | Register message handlers |
| `OnClose(...)` | Register close handlers |
| `OnError(...)` | Register error handlers |
| `Broadcast(...)` | Send to all connections on the same route |
| `BroadcastExceptSelf(...)` | Send to all other connections on the same route |

## WebSocketMessage

Incoming messages are wrapped in `WebSocketMessage`:

| Member | Description |
| ------ | ----------- |
| `Text` | UTF-8 text for text frames |
| `Raw` | Raw payload bytes |
| `IsText` | True for text frames |
| `IsBinary` | True for binary frames |


## Admission, limits and origin

All of these are `Configuration.WebSocketOptions` properties.

| Option | Default | Effect |
|--------|---------|--------|
| `AllowedOrigins` | none | Browser `Origin` values that may connect (`*` allows any) |
| `AllowAnyOrigin` | `false` | With no `AllowedOrigins` and no global CORS policy, only same-origin browser handshakes are accepted; set to `true` to accept any origin |
| `ValidateOriginWithCors` | `true` | Also check `Origin` against `Configuration.GlobalCors` when one is set |
| `RequireOriginHeader` | `false` | Refuse handshakes without `Origin` (non-browser clients) |
| `MaxConnectionsTotal` / `MaxConnectionsPerEndpoint` / `MaxConnectionsPerIp` | 10000 / 1000 / unlimited | Connection caps, checked and reserved atomically (`503` / `429`) |
| `MaxMessagesPerSecond` | 200 | Data frames per connection per second; exceeding it closes with 1008 (`0` disables) |
| `MaxControlFramesPerSecond` | 20 | Ping/pong/close frames per connection per second; exceeding it closes with 1008 (`0` disables) |
| `MaxFramePayloadBytes` / `MaxMessagePayloadBytes` | 64 KB / 256 KB | Larger frames or messages close with 1009 |

Notes:

* Clients that send no `Origin` header (non-browser clients) are not affected by the origin policy.
* The handshake must be a `GET`; text messages must be valid UTF-8 (otherwise close code 1007); client frames must be masked.
* `[RequireAuth]` on a `[Ws]` controller method is enforced before the connection is upgraded (`401`/`403` instead of `101`).
* Reads are asynchronous: an idle connection does not occupy a thread.
