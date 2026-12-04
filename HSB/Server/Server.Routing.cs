using System.Collections.Concurrent;
using HSB.Components.WebSockets;
using HSB.Constants;
using HSB.Constants.TLS;
using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using HSB.Auth;
using HSB.Components.Attributes;
using HSB.DefaultPages;
using HSB.Exceptions;
using HSB.Components;
using HSB.Http;
using HSB.Routing;
using HSB.Utils;
using HttpMethod = HSB.Constants.HttpMethod;
using Index = HSB.DefaultPages.Index;

namespace HSB;

// Request dispatch: WebSockets, routes and static files.
public partial class Server
{
    /// <summary>Finds the route for the request; a HEAD request without its own route is served by the GET route.</summary>
    private RouteEntry? FindRoute(Request req) =>
        _routeTable.Match(req.Method, req.Url, req.Parameters) ??
        (req.Method == HttpMethod.Head ? _routeTable.Match(HttpMethod.Get, req.Url, req.Parameters) : null);

    /// <summary>The <see cref="StreamBody"/> attribute of the route a request head addresses, if it has one.</summary>
    private StreamBody? FindStreamBody(byte[] head)
    {
        var lineEnd = head.AsSpan().IndexOf("\r\n"u8);
        var requestLine = Encoding.UTF8.GetString(head, 0, Math.Max(0, lineEnd)).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return requestLine.Length == 3 ? FindStreamBody(requestLine[0], requestLine[1]) : null;
    }

    private StreamBody? FindStreamBody(string method, string target)
    {
        var url = target.Split('?', 2)[0];
        return _routeTable.Match(HttpUtils.GetMethod(method), url.Length == 0 ? "/" : url, null)?.Action.StreamBody;
    }


    private async Task ProcessRequestAsync(Request req, Response res)
    {
        try
        {
            if (!req.ValidRequest)
            {
                _config.Debug.WARNING($"{req.Method} '{req.Url}' {req.InvalidStatusCode} ({req.InvalidReason})");
                new Error(res, _config, req.InvalidReason, req.InvalidStatusCode).Throw();
                return;
            }

            // resolved before the middleware runs, so that it can see which handler is going to answer
            var route = req.IsWebSocket() ? null : FindRoute(req);
            var handler = req.IsWebSocket() ? _config.WebSocketRouter.Match(req.Url)?.HandlerMethod : route?.Action.Method;
            await _requestPipeline(new RequestContext(req, res, _config) {Route = route, Handler = handler});
        }
        catch (Exception) when (req.StreamedBody?.Failure != null)
        {
            // The handler was reading the body when the client broke its side of the deal: answer with that status.
            var failure = req.StreamedBody.Failure;
            _config.Debug.WARNING($"{req.Method} '{req.Url}' {failure.StatusCode} ({failure.Message})");
            new Error(res, _config, failure.Message, failure.StatusCode).Throw();
        }
        catch (Exception e)
        {
            _config.Debug.ERROR($"{req.Method} '{req.Url}' 500 (Internal Server Error)\n{e}");
            new Error(res, _config, e.ToString(), HttpCodes.INTERNAL_SERVER_ERROR).Throw();
        }
    }

    private async ValueTask ProcessRequestCoreAsync(RequestContext context)
    {
        var req = context.Request;
        var res = context.Response;

        if (ListFilesRequested)
        {
            if (!PathUtils.SafeRequestOrBan(_config, req, res))
            {
                new FileList(req, res, _config).Get();
            }

            return;
        }

        if (_config.GlobalCors != null && !_config.GlobalCors.IsRequestAllowed(req))
        {
            _config.Debug.WARNING($"{req.Method} '{req.Url}' {HttpCodes.FORBIDDEN} (CORS not allowed)");
            new Error(res, _config, "CORS not allowed", HttpCodes.FORBIDDEN).Throw();
            return;
        }

        // CORS preflight: answered here, before routing, so no route has to declare OPTIONS handlers.
        if (_config.GlobalCors != null && Cors.IsPreflight(req))
        {
            _config.GlobalCors.WritePreflightHeaders(req, res);
            res.SendCode(HttpCodes.NO_CONTENT);
            return;
        }

        if (req.IsWebSocket())
        {
            var endpoint = _config.WebSocketRouter.Match(req.Url);
            if (endpoint == null)
            {
                _config.Debug.WARNING($"WebSocket '{req.Url}' {HttpCodes.NOT_FOUND} (Route not found)");
                new Error(res, _config, "WebSocket route not found", HttpCodes.NOT_FOUND).Throw();
                return;
            }

            // [Ws] controller methods are protected like HTTP routes
            if (endpoint.HandlerMethod != null && !Authenticator.Allows(req, res, endpoint.HandlerMethod))
            {
                return;
            }

            var connection = new WebSocketConnection(req, res, _config, endpoint);
            var ipSlotReserved = false;

            try
            {
                // Limit checks, per-IP reservation and registration are one atomic step, so parallel
                // handshakes cannot all pass the checks and overshoot the configured limits.
                var admission = 0;
                lock (_webSocketAdmissionLock)
                {
                    if (_config.WebSocketRouter.ConnectionCount >= _config.WebSocketOptions.MaxConnectionsTotal)
                    {
                        admission = 1;
                    }
                    else if (endpoint.ConnectionCount >= _config.WebSocketOptions.MaxConnectionsPerEndpoint)
                    {
                        admission = 2;
                    }
                    else if (_config.WebSocketOptions.MaxConnectionsPerIp > 0 &&
                             !TryReserveWebSocketConnectionSlot(connection.RemoteIp,
                                 _config.WebSocketOptions.MaxConnectionsPerIp))
                    {
                        admission = 3;
                    }
                    else
                    {
                        ipSlotReserved = _config.WebSocketOptions.MaxConnectionsPerIp > 0;
                        endpoint.Add(connection);
                    }
                }

                if (admission != 0)
                {
                    var (status, label, text) = admission switch
                    {
                        1 => (HttpCodes.SERVICE_UNAVAILABLE, "Global connection limit reached",
                            "WebSocket global connection limit reached"),
                        2 => (HttpCodes.TOO_MANY_REQUESTS, "Endpoint connection limit reached",
                            "WebSocket endpoint connection limit reached"),
                        _ => (HttpCodes.TOO_MANY_REQUESTS, "IP connection limit reached",
                            "WebSocket IP connection limit reached")
                    };
                    _config.Debug.WARNING($"WebSocket '{req.Url}' {status} ({label})");
                    new Error(res, _config, text, status).Throw();
                    return;
                }
                _config.Debug.INFO(
                    $"[WS][CONNECT] id={connection.Id} ip={connection.RemoteIp} path={connection.Path}");
                await connection.Runtime.ProcessAsync(() => endpoint.ConfigureAsync(connection));
            }
            finally
            {
                if (ipSlotReserved)
                {
                    ReleaseWebSocketConnectionSlot(connection.RemoteIp);
                }

                var duration = DateTime.UtcNow - connection.ConnectedAtUtc;
                _config.Debug.INFO(
                    $"[WS][DISCONNECT] id={connection.Id} ip={connection.RemoteIp} path={connection.Path} durationMs={duration.TotalMilliseconds:0}");
                endpoint.Remove(connection);
            }

            return;
        }

        if ((context.Route ?? FindRoute(req)) is { } route)
        {
            var action = route.Action;

            // authentication first: a caller that is refused learns nothing about the parameters
            if (!Authenticator.Allows(req, res, action.Method))
            {
                return;
            }

            if (action.Controller != null)
            {
                _config.Debug.INFO($"HTTP Request | {req.Method} {req.Url}");
            }

            object?[] arguments;
            try
            {
                arguments = action.Bind(req, res, _config);
            }
            catch (BindingException e)
            {
                _config.Debug.WARNING($"{req.Method} '{req.Url}' {HttpCodes.BAD_REQUEST} ({e.Message})");
                new Error(res, _config, e.Message, HttpCodes.BAD_REQUEST).Throw();
                return;
            }

            await action.InvokeAsync(arguments, req, res);
            return;
        }

        if (req.Url == "/")
        {
            if (File.Exists(_config.StaticFolderPath + "/index.html"))
            {
                _config.Debug.INFO($"{req.Method} '{req.Url}' 200");
                res.SendHtmlFile(_config.StaticFolderPath + "/index.html");
            }
            else
            {
                _config.Debug.INFO($"{req.Method} '{req.Url}' 200 (Default Index Page)");
                new Index(res, _config).Get();
            }

            return;
        }

        if (PathUtils.SafeRequestOrBan(_config, req, res))
        {
            return;
        }

        if (_config.StaticFolderPath != ""
            && PathUtils.TryResolveUnderRoot(_config.StaticFolderPath, req.Url, out var staticFilePath)
            && File.Exists(staticFilePath))
        {
            _config.Debug.INFO($"{req.Method} '{req.Url}' 200 (Static file)");
            res.SendFile(staticFilePath);
        }
        else if (_config.ServeEmbeddedResource &&
                 ResourceUtils.IsEmbeddedResource(req.Url, _config.EmbeddedResourcePrefix))
        {
            _config.Debug.INFO($"{req.Method} '{req.Url}' 200 (Embedded resource)");
            var resource = ResourceUtils.LoadResource<object>(req.Url, _config.EmbeddedResourcePrefix) ??
                           throw new Exception("Resource not found");
            res.SendObject(resource, req.Url);
        }
        else
        {
            _config.Debug.INFO($"{req.Method} '{req.Url}' 404 (Resource not found)");
            new Error(res, _config, "Page not found", HttpCodes.NOT_FOUND).Throw();
        }
    }

    internal List<Map> GetRoutes()
    {
        return routes;
    }
}
