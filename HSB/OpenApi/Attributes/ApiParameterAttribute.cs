// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace HSB.OpenApi.Attributes;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public class ApiParameterAttribute(string name, string description, bool required, string type)
    : Attribute
{
    public string Name { get; } = name;
    public string Description { get; } = description;
    public bool Required { get; } = required;
    public string Type { get; } = type;
}