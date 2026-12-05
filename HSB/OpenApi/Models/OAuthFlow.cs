// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace HSB.OpenApi.Models;

internal class OAuthFlow(string authorizationUrl, string tokenUrl, string refreshUrl, Dictionary<string, string> scopes)
{
    [JsonPropertyName("authorizationUrl")]
    public string AuthorizationUrl { get; set; } = authorizationUrl;

    [JsonPropertyName("tokenUrl")]
    public string TokenUrl { get; set; } = tokenUrl;

    [JsonPropertyName("refreshUrl")]
    public string RefreshUrl { get; set; } = refreshUrl;

    [JsonPropertyName("scopes")]
    public Dictionary<string, string> Scopes { get; set; } = scopes;
}