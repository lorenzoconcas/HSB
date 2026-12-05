// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace HSB.OpenApi.Models;

internal class Server
{
    public Server(){}

    public Server(string? url, string? description, Dictionary<string, ServerVariable>? variables)
    {
        this.Url = url;
        this.Description = description;
        this.Variables = variables;
    }
    
    [JsonPropertyName("url")]
    public string? Url { get; set; } 

    [JsonPropertyName("description")]
    public string? Description { get; set; } 

    [JsonPropertyName("variables")]
    public Dictionary<string, ServerVariable>? Variables { get; set; } 
}