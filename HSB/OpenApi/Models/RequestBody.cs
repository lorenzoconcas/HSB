// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace HSB.OpenApi.Models;

internal class RequestBody(Dictionary<string, MediaType> content, bool? required = null)
{
    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("content")]
    public Dictionary<string, MediaType> Content { get; set; } = content;

    [JsonPropertyName("required")]
    public bool? Required { get; set; } = required;

    [JsonPropertyName("$ref")]
    public string? Ref { get; set; }
}