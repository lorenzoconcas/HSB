// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace HSB.Routing;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public class WsAttribute(string path) : Attribute
{
    public string Path { get; } = path;
}
