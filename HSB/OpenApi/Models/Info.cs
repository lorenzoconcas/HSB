// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace HSB.OpenApi.Models;
public class Info
{
    public Info(string title,
        string description,
        string? termsOfService,
        Contact? contact,
        License? license,
        string? version)
    {
        Title = title;
        Description = description;
        TermsOfService = termsOfService;
        Contact = contact;
        License = license;
        Version = version;
    }

    public Info(string title, string description)
    {
        this.Title = title;
        this.Description = description;
    }

    [JsonPropertyName("title")]
    public string Title { get; set; }

    [JsonPropertyName("description")]
    public string Description { get; set; }

    [JsonPropertyName("termsOfService")]
    public string? TermsOfService { get; set; }

    [JsonPropertyName("contact")]
    public Contact? Contact { get; set; }

    [JsonPropertyName("license")]
    public License? License { get; set; }

    [JsonPropertyName("version")]
    public string? Version { get; set; }
}