// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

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
using HSB.Routing;
using HSB.DefaultPages;
using HSB.Components;
using HSB.Http;
using HSB.Utils;
using HttpMethod = HSB.Constants.HttpMethod;
using Index = HSB.DefaultPages.Index;

namespace HSB;

// Request dispatch: WebSockets, routes and static files.
public partial class Server
{
    /// <summary>Finds the route for the request; a HEAD request without its own route is served by the GET route.</summary>
    private RouteEntry? FindRoute(Request req) =>
        _routeTable.Match(req.Method, req.Path, req.RouteValues) ??
        (req.Method == HttpMethod.Head ? _routeTable.Match(HttpMethod.Get, req.Path, req.RouteValues) : null);

    /// <summary>The <see cref="StreamBodyAttribute"/> attribute of the route a request head addresses, if it has one.</summary>
    private StreamBodyAttribute? FindStreamBody(byte[] head)
    {
        var lineEnd = head.AsSpan().IndexOf("\r\n"u8);
        var requestLine = Encoding.UTF8.GetString(head, 0, Math.Max(0, lineEnd)).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return requestLine.Length == 3 ? FindStreamBody(requestLine[0], requestLine[1]) : null;
    }

    private StreamBodyAttribute? FindStreamBody(string method, string target)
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
                _config.Log.Warning($"{req.Method} '{req.Path}' {req.InvalidStatusCode} ({req.InvalidReason})");
                new Error(res, _config, req.InvalidReason, req.InvalidStatusCode).Throw();
                return;
            }

            // resolved before the middleware runs, so that it can see which handler is going to answer
            var route = req.IsWebSocket() ? null : FindRoute(req);
            var handler = req.IsWebSocket() ? _config.WebSocketRouter.Match(req.Path)?.HandlerMethod : route?.Action.Method;
            await _requestPipeline(new RequestContext(req, res, _config) {Route = route, Handler = handler});
        }
        catch (Exception) when (req.StreamedBody?.Failure != null)
        {
            // The handler was reading the body when the client broke its side of the deal: answer with that status.
            var failure = req.StreamedBody.Failure;
            _config.Log.Warning($"{req.Method} '{req.Path}' {failure.StatusCode} ({failure.Message})");
            new Error(res, _config, failure.Message, failure.StatusCode).Throw();
        }
        catch (Exception e)
        {
            _config.Log.Error($"{req.Method} '{req.Path}' 500 (Internal Server Error)\n{e}");
            new Error(res, _config, e.ToString(), HttpCodes.INTERNAL_SERVER_ERROR).Throw();
        }
    }

    private async ValueTask ProcessRequestCoreAsync(RequestContext context)
    {
        var req = context.Request;
        var res = context.Response;

        if (_config.Cors != null && !_config.Cors.IsRequestAllowed(req))
        {
            _config.Log.Warning($"{req.Method} '{req.Path}' {HttpCodes.FORBIDDEN} (CORS not allowed)");
            new Error(res, _config, "CORS not allowed", HttpCodes.FORBIDDEN).Throw();
            return;
        }

        // CORS preflight: answered here, before routing, so no route has to declare OPTIONS handlers.
        if (_config.Cors != null && Cors.IsPreflight(req))
        {
            _config.Cors.WritePreflightHeaders(req, res);
            res.SendCode(HttpCodes.NO_CONTENT);
            return;
        }

        if (req.IsWebSocket())
        {
            var endpoint = _config.WebSocketRouter.Match(req.Path);
            if (endpoint == null)
            {
                _config.Log.Warning($"WebSocket '{req.Path}' {HttpCodes.NOT_FOUND} (Route not found)");
                new Error(res, _config, "WebSocket route not found", HttpCodes.NOT_FOUND).Throw();
                return;
            }

            // WebSocket handlers are protected like HTTP routes
            if (!Authenticator.Allows(req, res, endpoint.HandlerMethod))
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
                    if (_config.WebSocketRouter.ConnectionCount >= _config.WebSockets.MaxConnectionsTotal)
                    {
                        admission = 1;
                    }
                    else if (endpoint.ConnectionCount >= _config.WebSockets.MaxConnectionsPerEndpoint)
                    {
                        admission = 2;
                    }
                    else if (_config.WebSockets.MaxConnectionsPerIp > 0 &&
                             !TryReserveWebSocketConnectionSlot(connection.RemoteIp,
                                 _config.WebSockets.MaxConnectionsPerIp))
                    {
                        admission = 3;
                    }
                    else
                    {
                        ipSlotReserved = _config.WebSockets.MaxConnectionsPerIp > 0;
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
                    _config.Log.Warning($"WebSocket '{req.Path}' {status} ({label})");
                    new Error(res, _config, text, status).Throw();
                    return;
                }
                _config.Log.Info(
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
                _config.Log.Info(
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
                _config.Log.Info($"HTTP Request | {req.Method} {req.Path}");
            }

            object?[] arguments;
            try
            {
                arguments = action.Bind(req, res, _config);
            }
            catch (BindingException e)
            {
                _config.Log.Warning($"{req.Method} '{req.Path}' {HttpCodes.BAD_REQUEST} ({e.Message})");
                new Error(res, _config, e.Message, HttpCodes.BAD_REQUEST).Throw();
                return;
            }

            await action.InvokeAsync(arguments, req, res);
            return;
        }

        // the development file server takes over from the static files; registered routes have already had their turn
        if (ListFilesRequested && req.Method is HttpMethod.Get or HttpMethod.Head)
        {
            if (!PathUtils.SafeRequestOrBan(_config, req, res))
            {
                new FileList(req, res, _config).Get();
            }

            return;
        }

        if (req.Path == "/")
        {
            if (RefuseUnlessReading(req, res))
            {
                return;
            }

            // an empty folder means no static files: it must not become "/index.html" at the root of the disk
            if (_config.StaticFolderPath != "" && File.Exists(_config.StaticFolderPath + "/index.html"))
            {
                _config.Log.Info($"{req.Method} '{req.Path}' 200");
                res.SendFile(_config.StaticFolderPath + "/index.html");
            }
            else
            {
                _config.Log.Info($"{req.Method} '{req.Path}' 200 (Default Index Page)");
                new Index(res, _config).Get();
            }

            return;
        }

        if (PathUtils.SafeRequestOrBan(_config, req, res))
        {
            return;
        }

        if (_config.StaticFolderPath != ""
            && PathUtils.TryDecodeFilePath(req.Path, out var fileName)
            && PathUtils.TryResolveUnderRoot(_config.StaticFolderPath, fileName, out var staticFilePath)
            && File.Exists(staticFilePath))
        {
            if (RefuseUnlessReading(req, res))
            {
                return;
            }

            _config.Log.Info($"{req.Method} '{req.Path}' 200 (Static file)");
            res.SendFile(staticFilePath);
        }
        else if (_config.ServeEmbeddedResource &&
                 ResourceUtils.IsEmbeddedResource(req.Path, _config.EmbeddedResourcePrefix))
        {
            if (RefuseUnlessReading(req, res))
            {
                return;
            }

            _config.Log.Info($"{req.Method} '{req.Path}' 200 (Embedded resource)");
            var resource = ResourceUtils.LoadResource<object>(req.Path, _config.EmbeddedResourcePrefix) ??
                           throw new Exception("Resource not found");
            res.SendObject(resource, req.Path);
        }
        else
        {
            _config.Log.Info($"{req.Method} '{req.Path}' 404 (Resource not found)");
            new Error(res, _config, "Page not found", HttpCodes.NOT_FOUND).Throw();
        }
    }

    /// <summary>Files and the home page can only be read: any other method gets a <c>405</c>, and true is returned.</summary>
    private bool RefuseUnlessReading(Request req, Response res)
    {
        if (req.Method is HttpMethod.Get or HttpMethod.Head)
        {
            return false;
        }

        _config.Log.Warning($"{req.Method} '{req.Path}' {HttpCodes.METHOD_NOT_ALLOWED} (only GET and HEAD)");
        res.SetHeader("Allow", "GET, HEAD");
        new Error(res, _config, "Method not allowed", HttpCodes.METHOD_NOT_ALLOWED).Throw();
        return true;
    }

    internal List<Map> GetRoutes()
    {
        return routes;
    }
}
