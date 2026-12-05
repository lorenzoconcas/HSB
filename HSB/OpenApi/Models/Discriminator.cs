// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
namespace HSB.OpenApi.Models;

internal class Discriminator(string propertyName, Dictionary<string, string> mapping)
{
    [JsonPropertyName("propertyName")]
    public string PropertyName { get; set; } = propertyName;

    [JsonPropertyName("mapping")]
    public Dictionary<string, string> Mapping { get; set; } = mapping;
}