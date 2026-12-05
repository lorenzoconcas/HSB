// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using System.Reflection;

namespace HSB.Components.WebSockets;

internal sealed class WebSocketRouter
{
    private readonly ConcurrentDictionary<string, WebSocketEndpoint> endpoints =
        new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<WebSocketEndpoint> Endpoints => endpoints.Values.ToArray();
    public int ConnectionCount => endpoints.Values.Sum(endpoint => endpoint.ConnectionCount);

    public WebSocketEndpoint Map(string path, Action<WebSocketConnection> handler, MethodInfo? method = null)
    {
        return Map(path, connection =>
        {
            handler(connection);
            return Task.CompletedTask;
        }, method ?? handler.Method);
    }

    public WebSocketEndpoint Map(string path, Func<WebSocketConnection, Task> handler, MethodInfo? method = null)
    {
        // the method is set before the endpoint can be matched: its attributes guard every handshake
        var endpoint = new WebSocketEndpoint(path, handler, method ?? handler.Method);
        if (!endpoints.TryAdd(endpoint.Path, endpoint))
        {
            throw new InvalidOperationException($"A WebSocket route is already registered for '{endpoint.Path}'");
        }

        return endpoint;
    }

    public WebSocketEndpoint? Match(string path)
    {
        endpoints.TryGetValue(NormalizePath(path), out var endpoint);
        return endpoint;
    }

    internal static string CombinePaths(string prefix, string path)
    {
        prefix = NormalizePath(prefix);
        path = NormalizePath(path);

        if (prefix == "/")
        {
            return path;
        }

        if (path == "/")
        {
            return prefix;
        }

        return NormalizePath(prefix.TrimEnd('/') + "/" + path.TrimStart('/'));
    }

    internal static string NormalizePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "/";
        }

        path = path.Trim();

        if (!path.StartsWith('/'))
        {
            path = "/" + path;
        }

        while (path.Length > 1 && path.EndsWith('/'))
        {
            path = path[..^1];
        }

        return path;
    }
}
