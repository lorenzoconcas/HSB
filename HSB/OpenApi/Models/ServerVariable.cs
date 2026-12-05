// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace HSB.OpenApi.Models;

internal class ServerVariable(List<string> @enum, string @default, string description)
{
    [JsonPropertyName("enum")]
    public List<string> Enum { get; set; } = @enum;

    [JsonPropertyName("default")]
    public string Default { get; set; } = @default;

    [JsonPropertyName("description")]
    public string Description { get; set; } = description;
}