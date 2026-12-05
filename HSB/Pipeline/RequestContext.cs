// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace HSB;

public delegate ValueTask MiddlewareNext();
public delegate ValueTask RequestMiddleware(RequestContext context, MiddlewareNext next);

internal delegate ValueTask RequestPipelineDelegate(RequestContext context);

public sealed class RequestContext
{
    private Dictionary<string, object?>? items;

    internal Routing.RouteEntry? Route { get; init; }

    internal RequestContext(Request request, Response response, Configuration configuration)
    {
        Request = request;
        Response = response;
        Configuration = configuration;
    }

    public Request Request { get; }
    public Response Response { get; }
    public Configuration Configuration { get; }

    /// <summary>
    /// The method of the route (or <c>[Ws]</c> handler) that matches the request, to read its attributes;
    /// null when no route matches.
    /// </summary>
    public System.Reflection.MethodInfo? Handler { get; internal init; }
    public IDictionary<string, object?> Items => items ??= new Dictionary<string, object?>(StringComparer.Ordinal);
}
