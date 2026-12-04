using System.Collections.Concurrent;
using HSB.Components.WebSockets;
using HSB.Constants;
using HSB.Constants.TLS;
using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HSB.Components.Attributes;
using HSB.Components.Controller;
using HSB.Exceptions;
using HSB.Components;
using HSB.Http;
using HSB.Utils;
using HttpMethod = HSB.Constants.HttpMethod;
using Index = HSB.DefaultPages.Index;

namespace HSB;

// Request dispatch: modules, minimal routes, controllers, static files and route mapping.
public partial class Server
{
    /// <summary>Finds the route for the request; a HEAD request without its own route is served by the GET route.</summary>
    private object? GetInstance(Request req)
    {
        return GetInstance(req.Method, req.Url, req.Parameters) ??
               (req.Method == HttpMethod.Head ? GetInstance(HttpMethod.Get, req.Url, req.Parameters) : null);
    }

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
        return GetInstance(HttpUtils.GetMethod(method), url.Length == 0 ? "/" : url, null) switch
        {
            (Type _, RoutableMethod route) => route.MethodInfo?.GetCustomAttribute<StreamBody>(),
            (null, RoutableMethod route) => route.Delegate?.Method.GetCustomAttribute<StreamBody>(),
            _ => null
        };
    }

    private object? GetInstance(HttpMethod method, string url, IDictionary<string, string>? parameters)
    {
        if (!_routesByMethod.TryGetValue(method, out var candidateControllers))
        {
            return null;
        }

        foreach (var map in candidateControllers)
        {
            if (!url.StartsWith(map.Path, StringComparison.Ordinal))
            {
                continue;
            }

            if (map.SubRoutes.Count == 0)
            {
                continue;
            }

            //slice relative path, for example if the map path is "/api" and the request url is "/api/status", the relative path will be "/status"
            var relativePath = url[map.Path.Length..];

            //if the root is called, activate the first "/" subRoute if exists, else return 404
            if (relativePath == "")
            {
                foreach (var subRoute in map.SubRoutes)
                {
                    if (subRoute.HttpMethod == method && subRoute.Path == "/")
                    {
                        return (map.Class, subRoute);
                    }
                }

                return null;
            }

            foreach (var route in map.SubRoutes)
            {
                if (route.HttpMethod != method)
                {
                    continue;
                }

                if (route.Path == relativePath)
                {
                    return (map.Class, route);
                }

                if (!route.HasRouteParameters)
                {
                    continue;
                }

                var routeParts = route.PathSegments;
                if (routeParts == null)
                {
                    continue;
                }

                var relativeParts = relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
                if (routeParts.Length != relativeParts.Length)
                {
                    continue;
                }

                var matches = true;
                for (var i = 0; i < routeParts.Length; i++)
                {
                    var routePart = routeParts[i];
                    if (routePart.StartsWith(':'))
                    {
                        continue;
                    }

                    if (string.Equals(routePart, relativeParts[i], StringComparison.Ordinal)) continue;
                    matches = false;
                    break;
                }

                if (!matches)
                {
                    continue;
                }

                for (var i = 0; i < routeParts.Length; i++)
                {
                    var routePart = routeParts[i];
                    if (!routePart.StartsWith(':'))
                    {
                        continue;
                    }

                    if (parameters != null)
                    {
                        parameters[routePart[1..]] = relativeParts[i];
                    }
                }

                return (map.Class, route);
            }
        }

        return null;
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

            await _requestPipeline(new RequestContext(req, res, _config));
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

        if (!ExecuteModule(ModuleType.RequestInterceptor, _config, req, res))
        {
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

            // [Ws] controller methods go through the same handler interceptors as HTTP routes (e.g. [RequireAuth])
            if (endpoint.HandlerMethod != null &&
                !ExecuteModule(ModuleType.RequestHandlerInterceptor, _config, req, res, endpoint.HandlerMethod))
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

        var o = GetInstance(req);
        if (o != null)
        {
            ParameterInfo[] parameters;
            switch (o)
            {
                case (null, RoutableMethod route):
                    if (route.Type != RoutableMethodType.Delegate)
                    {
                        throw new Exception("Invalid route type, expected delegate");
                    }

                    parameters = route.Delegate!.GetMethodInfo().GetParameters();
                    List<object> callingParams = [];

                    foreach (var field in parameters)
                    {
                        if (field.ParameterType == typeof(Request))
                        {
                            callingParams.Add(req);
                        }
                        else if (field.ParameterType == typeof(Response))
                        {
                            callingParams.Add(res);
                        }
                    }

                    if (!ExecuteModule(ModuleType.RequestHandlerInterceptor, _config, req, res,
                            route.Delegate!.Method))
                    {
                        return;
                    }

                    await AwaitResultAsync(route.Delegate.DynamicInvoke(callingParams.ToArray()));
                    return;
                case (Type tipo, RoutableMethod route):
                    if (route.Type != RoutableMethodType.Method)
                    {
                        throw new Exception("Invalid route type, expected Class and Method");
                    }

                    parameters = route.MethodInfo!.GetParameters();
                    var instance = Activator.CreateInstance(tipo);

                    var fields = tipo
                        .GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                        .Where(fi => fi.FieldType == typeof(Request) || fi.FieldType == typeof(Response));
                    foreach (var field in fields)
                    {
                        if (field.FieldType == typeof(Request))
                        {
                            field.SetValue(instance, req);
                        }
                        else if (field.FieldType == typeof(Response))
                        {
                            field.SetValue(instance, res);
                        }
                    }

                    _config.Debug.INFO($"HTTP Request | {req.Method} {req.Url}");
                    var methodParameters = route.MethodInfo.GetParameters()
                        .Where(p => p.GetCustomAttribute<NamedParameter>() != null);

                    List<object> injectionParameters = [];

                    foreach (var methodParameter in methodParameters)
                    {
                        var paramAttributes = methodParameter.GetCustomAttribute<NamedParameter>();

                        if (paramAttributes == null) break;
                        if (paramAttributes.Body)
                        {
                            var deserializedBody = JsonSerializer.Deserialize<Dictionary<string, object>>(req.Body);

                            if (deserializedBody == null || !deserializedBody.ContainsKey(paramAttributes.Name))
                            {
                                new Error(res,
                                        _config,
                                        $"Missing value for parameter {paramAttributes!.Name}",
                                        HttpCodes.BAD_REQUEST)
                                    .Throw();
                                return;
                            }

                            var paramValue = deserializedBody[paramAttributes.Name] as string;
                            var parsedType = TypeUtils.ConvertToType(paramValue!, methodParameter.ParameterType);
                            injectionParameters.Add(parsedType);
                        }
                        else
                        {
                            if ((!req.Parameters.ContainsKey(paramAttributes.Name) ||
                                 req.Parameters[paramAttributes.Name] == "") && paramAttributes.Required)
                            {
                                new Error(res,
                                        _config,
                                        $"Missing value for parameter {paramAttributes!.Name}",
                                        HttpCodes.BAD_REQUEST)
                                    .Throw();
                                return;
                            }

                            var paramValue = req.Parameters[paramAttributes!.Name];
                            var parsedType = TypeUtils.ConvertToType(paramValue, methodParameter.ParameterType);
                            injectionParameters.Add(parsedType);
                        }
                    }

                    if (parameters.Length != methodParameters.Count())
                    {
                        foreach (var parameter in parameters)
                        {
                            if (parameter.ParameterType == typeof(Request))
                            {
                                injectionParameters.Add(req);
                            }
                            else if (parameter.ParameterType == typeof(Response))
                            {
                                injectionParameters.Add(res);
                            }
                            else if (parameter.ParameterType == typeof(Configuration))
                            {
                                injectionParameters.Add(_config);
                            }
                            else
                            {
                                injectionParameters.Add(new object());
                            }
                        }
                    }

                    if (!ExecuteModule(ModuleType.RequestHandlerInterceptor, _config, req, res, route.MethodInfo))
                    {
                        return;
                    }

                    var invocationResult = parameters.Length == 0
                        ? route.MethodInfo.Invoke(instance, null)
                        : route.MethodInfo.Invoke(instance, injectionParameters.ToArray());
                    await AwaitResultAsync(invocationResult);
                    return;
                default:
                    Console.WriteLine(o.GetType());
                    throw new Exception($"Developer tried to map an invalid object to a route -> {o.GetType()}");
            }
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

    private static async ValueTask AwaitResultAsync(object? result)
    {
        switch (result)
        {
            case null:
                return;
            case Task task:
                await task;
                return;
            case ValueTask valueTask:
                await valueTask;
                return;
        }
    }

    private void MapRoutes()
    {
        //order : ExpressMapping -> Controllers -> Servlets -> Static files
        //Servlets must be deprecated

        _config.Debug.INFO("Collecting routes...");

        //express routes are now treated equally to controller routes
        routes.AddRange(_config.ExpressRoutes.Select(r => new Map()
        {
            Path = r.Path,
            SubRoutes =
            [
                CreateRoutableMethod("/", r.HttpMethod, null, r.Delegate)
            ]
        }));


        var classes = ClassUtils.GetClassesWithAttribute<Controller>();


        foreach (var c in classes)
        {
            //get only class with the attribute [Controller]

            var attr = c.GetCustomAttribute<Controller>(false);
            if (attr == null) continue;
            _config.Debug.INFO($"Controller | {c.Name} -> {attr.Path}");

            var map = new Map()
            {
                Path = attr.Path,
                Class = c,
                SubRoutes = []
            };

            var methods = c.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Where(m => m.GetCustomAttribute<Route>(false) != null);
            foreach (var m in methods)
            {
                var routeAttr = m.GetCustomAttribute<Route>(true);
                if (routeAttr == null) continue;
                var logStr =
                    $"ROUTE | {Terminal.FG_TO_STRING(FgColor.Green)}{routeAttr.Method}{Terminal.RESET} -> {Terminal.FG_TO_STRING(FgColor.Yellow)}{attr.Path}{routeAttr.Path}{Terminal.RESET} {m.Name}";
                _config.Debug.INFO(logStr);

                map.SubRoutes.Add(CreateRoutableMethod(routeAttr.Path, routeAttr.Method, m, null));
            }

            var webSocketMethods = c.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Where(m => m.GetCustomAttribute<Ws>(false) != null);

            foreach (var m in webSocketMethods)
            {
                var wsAttr = m.GetCustomAttribute<Ws>(true);
                if (wsAttr == null) continue;

                var fullPath = WebSocketRouter.CombinePaths(attr.Path, wsAttr.Path);
                var wsEndpoint = _config.WebSocket(fullPath, socket =>
                {
                    var instance = Activator.CreateInstance(c);
                    if (instance == null)
                    {
                        throw new Exception($"Cannot create controller instance for {c.FullName}");
                    }

                    var fields = c
                        .GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                        .Where(fi => fi.FieldType == typeof(Request) || fi.FieldType == typeof(Response));

                    foreach (var field in fields)
                    {
                        if (field.FieldType == typeof(Request))
                        {
                            field.SetValue(instance, socket.Request);
                        }
                        else if (field.FieldType == typeof(Response))
                        {
                            field.SetValue(instance, socket.Response);
                        }
                    }

                    var methodParameters = m.GetParameters();
                    var callingParams = methodParameters.Select<ParameterInfo, object>(parameter =>
                    {
                        if (parameter.ParameterType == typeof(WebSocketConnection))
                        {
                            return socket;
                        }

                        if (parameter.ParameterType == typeof(Request))
                        {
                            return socket.Request;
                        }

                        if (parameter.ParameterType == typeof(Response))
                        {
                            return socket.Response;
                        }

                        if (parameter.ParameterType == typeof(Configuration))
                        {
                            return _config;
                        }

                        throw new Exception(
                            $"Unsupported WebSocket controller parameter {parameter.Name} on {c.Name}.{m.Name}");
                    }).ToArray();

                    var result = m.Invoke(instance, callingParams);
                    return result is Task task ? task : Task.CompletedTask;
                });
                wsEndpoint.HandlerMethod = m;
            }

            routes.Add(map);
        }

        routes = routes
            .OrderByDescending(map => map.Path.Length)
            .ToList();

        _routesByMethod.Clear();
        foreach (var method in Enum.GetValues<HttpMethod>())
        {
            if (method == HttpMethod.Unknown)
            {
                continue;
            }

            _routesByMethod[method] = routes
                .Where(map => map.SubRoutes.Any(route => route.HttpMethod == method))
                .OrderByDescending(map => map.Path.Length)
                .ToList();
        }
    }

    private static RoutableMethod CreateRoutableMethod(string path, HttpMethod httpMethod, MethodInfo? methodInfo,
        Delegate? @delegate)
    {
        var normalizedPath = string.IsNullOrWhiteSpace(path) ? "/" : path;
        return new RoutableMethod
        {
            Path = normalizedPath,
            HttpMethod = httpMethod,
            MethodInfo = methodInfo,
            Delegate = @delegate,
            HasRouteParameters = normalizedPath.Contains(':'),
            PathSegments = normalizedPath.Contains(':')
                ? normalizedPath.Split('/', StringSplitOptions.RemoveEmptyEntries)
                : null
        };
    }


    internal List<Map> GetRoutes()
    {
        return routes;
    }
}
