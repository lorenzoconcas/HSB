// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Reflection;
using HSB.Constants;
using HttpMethod = HSB.Constants.HttpMethod;

namespace HSB;

internal struct ExpressMap(string path, HttpMethod httpMethod, Delegate @delegate)
{
    public string Path = path;
    public HttpMethod HttpMethod = httpMethod;
    public Delegate Delegate = @delegate;
}


/// <summary>A route as the OpenAPI document sees it.</summary>
internal struct RoutableMethod
{
    public string Path;
    public HttpMethod HttpMethod;
    public MethodInfo? MethodInfo;
    public Delegate? Delegate;
}

internal struct Map
{
    public string Path;
    public Type? Class;
    
    public List<RoutableMethod> SubRoutes;
}
