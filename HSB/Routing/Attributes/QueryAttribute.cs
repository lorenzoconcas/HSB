// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB.Constants;
using HttpMethod = HSB.Constants.HttpMethod;

namespace HSB.Routing;

/// <summary>
/// Declares a safe, idempotent HTTP QUERY route whose query is supplied in the request body.
/// </summary>
public class QueryAttribute(string path) : RouteAttribute(path, HttpMethod.Query)
{
}
