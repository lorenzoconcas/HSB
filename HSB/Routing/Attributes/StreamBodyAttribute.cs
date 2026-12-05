// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace HSB.Routing;

/// <summary>
/// The route reads its request body as it arrives, from <see cref="Request.BodyStream"/>, instead of receiving it whole.
/// Middleware, authentication and the other checks run before the body is received, so an upload can be refused without
/// downloading it. <see cref="Request.Body"/> and <see cref="Request.RawBody"/> are not available on these requests, and
/// multipart bodies are not parsed.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class StreamBodyAttribute : Attribute
{
    /// <summary>Largest body this route accepts, in bytes; 0 (default) uses <see cref="HttpOptions.MaxBodySizeBytes"/>.</summary>
    public long MaxBytes { get; set; }
}
