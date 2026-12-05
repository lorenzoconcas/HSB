// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HSB.OpenApi.Models;

namespace HSB.OpenApi.Attributes;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public class ApiResponseAttribute(int statusCode, string description, Type? responseType = null)
    : Attribute
{
    public int StatusCode { get; } = statusCode;
    public string Description { get; } = description;
    public string? ResponseType { get; } = responseType?.Name;
    internal Type? BodyType { get; } = responseType;
}