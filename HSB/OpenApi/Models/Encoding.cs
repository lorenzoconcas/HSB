// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace HSB.OpenApi.Models;

internal class Encoding(
    string contentType,
    Dictionary<string, Header> headers,
    string style,
    bool? explode,
    bool? allowReserved)
{
    [JsonPropertyName("contentType")] 
    public string ContentType { get; set; } = contentType;

    [JsonPropertyName("headers")] public Dictionary<string, Header> Headers { get; set; } = headers;

    [JsonPropertyName("style")]
    public string Style { get; set; } = style;

    [JsonPropertyName("explode")]
    public bool? Explode { get; set; } = explode;

    [JsonPropertyName("allowReserved")]
    public bool? AllowReserved { get; set; } = allowReserved;
}