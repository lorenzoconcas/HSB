// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace HSB.OpenApi.Models;

internal class Xml(string name, string ns, string prefix, bool? attribute, bool? wrapped)
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = name;

    [JsonPropertyName("namespace")]
    public string Namespace { get; set; } = ns;

    [JsonPropertyName("prefix")]
    public string Prefix { get; set; } = prefix;

    [JsonPropertyName("attribute")]
    public bool? Attribute { get; set; } = attribute;

    [JsonPropertyName("wrapped")]
    public bool? Wrapped { get; set; } = wrapped;
}