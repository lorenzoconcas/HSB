// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB.Constants;
using HttpMethod = HSB.Constants.HttpMethod;

namespace HSB.Routing;

/// <summary>
/// Marks a controller method as a route. A <c>:name</c> segment of the path matches any one segment, whose value is
/// available as the parameter <c>name</c>. A method may carry several routes.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public class RouteAttribute(string path, HttpMethod method) : Attribute
{
    public string Path { get; } = path;
    public HttpMethod Method { get; } = method;
}
