// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace HSB.OpenApi.Models;
internal class Link(
    string operationRef,
    string operationId,
    Dictionary<string, object> parameters,
    object requestBody,
    string description,
    Server server)
{
    [JsonPropertyName("operationRef")]
    public string OperationRef { get; set; } = operationRef;

    [JsonPropertyName("operationId")]
    public string OperationId { get; set; } = operationId;

    [JsonPropertyName("parameters")]
    public Dictionary<string, object> Parameters { get; set; } = parameters;

    [JsonPropertyName("requestBody")]
    public object RequestBody { get; set; } = requestBody;

    [JsonPropertyName("description")]
    public string Description { get; set; } = description;

    [JsonPropertyName("server")]
    public Server Server { get; set; } = server;
}