// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Reflection;
using HSB.Routing;
using HSB.Components.WebSockets;
using HSB.Constants;
using HSB.Utils;
using HttpMethod = HSB.Constants.HttpMethod;

namespace HSB;

// Registration of minimal routes and controllers.
public partial class Server
{
    private const BindingFlags RouteMethods = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    private void MapRoutes()
    {
        _config.Log.Info("Collecting routes...");

        // minimal routes first: between two routes for the same path the first one wins
        foreach (var route in _config.ExpressRoutes)
        {
            MapMinimalRoute(route);
        }

        var declared = new Dictionary<RouteEntry, string>();
        foreach (var controller in FindControllers())
        {
            MapController(controller, declared);
        }
    }

    private void MapMinimalRoute(ExpressMap route)
    {
        var action = RouteAction.ForDelegate(route.Delegate, route.Path);
        if (!_routeTable.Add(new RouteEntry(RouteTable.Normalize(route.Path), route.HttpMethod, action)))
        {
            _config.Log.Warning($"Route {route.HttpMethod} '{route.Path}' is registered twice: the first registration stays");
            return;
        }

        lock (routes)
        {
            routes.Add(new Map
            {
                Path = route.Path,
                SubRoutes = [new RoutableMethod {Path = "/", HttpMethod = route.HttpMethod, Delegate = route.Delegate}]
            });
        }
    }

    /// <summary>The classes marked <c>[Controller]</c> this server serves: those found by discovery and those added by hand.</summary>
    private IEnumerable<Type> FindControllers()
    {
        var found = _config.DiscoverControllers ? ClassUtils.GetClassesWithAttribute<ControllerAttribute>() : [];
        return found
            .Where(type => type.GetCustomAttribute<ControllerAttribute>(false) is {AutoDiscover: true})
            .Concat(_config.AddedControllers)
            .Distinct()
            .Where(type => type.GetCustomAttribute<ControllerAttribute>(false) is {Enabled: true})
            // the order in which assemblies list their types is not a promise
            .OrderBy(type => type.FullName, StringComparer.Ordinal);
    }

    private void MapController(Type type, Dictionary<RouteEntry, string> declared)
    {
        var controller = type.GetCustomAttribute<ControllerAttribute>(false)!;
        if (type.IsAbstract || type.ContainsGenericParameters || type.GetConstructor(Type.EmptyTypes) == null)
        {
            throw new InvalidOperationException(
                $"Invalid controller {type.FullName}: it must be a concrete, non-generic class with a public parameterless constructor.");
        }

        _config.Log.Info($"Controller | {type.Name} -> {controller.Path}");
        var map = new Map {Path = RouteTable.Normalize(controller.Path), Class = type, SubRoutes = []};
        var methods = type.GetMethods(RouteMethods);

        foreach (var method in methods)
        {
            foreach (var route in method.GetCustomAttributes<RouteAttribute>(false))
            {
                var pattern = RouteTable.Join(controller.Path, route.Path);
                var entry = new RouteEntry(pattern, route.Method, RouteAction.ForMethod(type, method));
                var name = $"{type.FullName}.{method.Name}";
                if (!_routeTable.Add(entry))
                {
                    var other = declared.FirstOrDefault(d => d.Key.Method == route.Method && SameShape(d.Key.Pattern, pattern)).Value;
                    if (other != null)
                    {
                        throw new InvalidOperationException($"Two controller routes take {route.Method} '{pattern}': {other} and {name}.");
                    }

                    _config.Log.Warning($"Route {route.Method} '{pattern}' ({name}) is hidden by a minimal route");
                    continue;
                }

                declared[entry] = name;
                _config.Log.Info(
                    $"ROUTE | {Terminal.FG_TO_STRING(FgColor.Green)}{route.Method}{Terminal.RESET} -> {Terminal.FG_TO_STRING(FgColor.Yellow)}{pattern}{Terminal.RESET} {method.Name}");
                var relative = pattern[map.Path.TrimEnd('/').Length..];
                map.SubRoutes.Add(new RoutableMethod {Path = relative.Length == 0 ? "/" : relative, HttpMethod = route.Method, MethodInfo = method});
            }

            if (method.GetCustomAttribute<WsAttribute>(false) is { } ws)
            {
                MapControllerWebSocket(RouteTable.Join(controller.Path, ws.Path), RouteAction.ForMethod(type, method, webSocket: true));
            }
        }

        lock (routes)
        {
            routes.Add(map);
        }
    }

    private static bool SameShape(string first, string second)
    {
        static string Shape(string pattern) => string.Join('/', pattern.Split('/').Select(s => s.StartsWith(':') ? ":" : s));
        return Shape(first) == Shape(second);
    }

    private void MapControllerWebSocket(string path, RouteAction action)
    {
        _config.AddControllerWebSocket(path, socket =>
            action.InvokeAsync(action.Bind(socket.Request, socket.Response, _config, socket), socket.Request, socket.Response).AsTask(),
            action.Method);
    }
}
