// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace HSB.OpenApi.Models;

internal class ExternalDocs(string description, string url)
{
    [JsonPropertyName("description")]
    public string Description { get; set; } = description;

    [JsonPropertyName("url")]
    public string Url { get; set; } = url;
}