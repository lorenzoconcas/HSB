using FileDrop.Users;
using HSB;
using HSB.Auth;
using HSB.Routing;

namespace FileDrop.Api;

/// <summary>Tells every open page that the list has changed, so it can read it again.</summary>
[Controller("/api")]
public class EventsController
{
    private const string Path = "/api/events";

    // nothing to do for each connection: it only listens. The handshake needs the session, like any route
    [Ws("/events")]
    [RequireAuth(AuthType.Custom, Roles = [Roles.Admin, Roles.Guest])]
    public void Listen() { }

    /// <summary>Call it after answering the request that changed the files: a slow listener does not delay it.</summary>
    public static Task FilesChanged(Configuration config) =>
        config.GetWebSocketEndpoint(Path)?.BroadcastAsync("""{"type":"files-changed"}""") ?? Task.CompletedTask;
}
