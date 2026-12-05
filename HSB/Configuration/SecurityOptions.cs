// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;

namespace HSB;

public sealed class SecurityOptions
{
    /// <summary>Security headers added to every response.</summary>
    public ResponseSecurityHeadersOptions Headers { get; set; } = new();
    /// <summary>Request validation rules (host, path, query, cookies).</summary>
    public RequestValidationOptions Validation { get; set; } = new();
    /// <summary>Per-client-IP request rate limiting.</summary>
    public RateLimitOptions RateLimit { get; set; } = new();

    internal static SecurityOptions FromJson(JsonElement json)
    {
        var options = new SecurityOptions();

        if (TryGetProperty(json, "headers", out var headers))
        {
            options.Headers = ResponseSecurityHeadersOptions.FromJson(headers);
        }

        if (TryGetProperty(json, "validation", out var validation))
        {
            options.Validation = RequestValidationOptions.FromJson(validation);
        }

        if (TryGetProperty(json, "rateLimit", out var rateLimit))
        {
            options.RateLimit = RateLimitOptions.FromJson(rateLimit);
        }

        options.Clamp();
        return options;
    }

    internal void Clamp()
    {
        Headers.Clamp();
        Validation.Clamp();
        RateLimit.Clamp();
    }

    private static bool TryGetProperty(JsonElement json, string camelName, out JsonElement value)
    {
        var pascalName = char.ToUpperInvariant(camelName[0]) + camelName[1..];
        return json.TryGetProperty(camelName, out value) || json.TryGetProperty(pascalName, out value);
    }
}

public sealed class ResponseSecurityHeadersOptions
{
    /// <summary>On by default: nosniff, frame denial and a strict referrer policy on every response.</summary>
    public bool Enabled { get; set; } = true;
    /// <summary>Send X-Content-Type-Options: nosniff.</summary>
    public bool AddContentTypeOptionsHeader { get; set; } = true;
    /// <summary>Send X-Frame-Options, so pages cannot be embedded in frames of other sites.</summary>
    public bool AddFrameOptionsHeader { get; set; } = true;
    /// <summary>Value of X-Frame-Options (DENY or SAMEORIGIN).</summary>
    public string FrameOptionsValue { get; set; } = "DENY";
    /// <summary>Send Referrer-Policy.</summary>
    public bool AddReferrerPolicyHeader { get; set; } = true;
    /// <summary>Value of Referrer-Policy.</summary>
    public string ReferrerPolicyValue { get; set; } = "no-referrer";
    /// <summary>Send Permissions-Policy.</summary>
    public bool AddPermissionsPolicyHeader { get; set; }
    /// <summary>Value of Permissions-Policy.</summary>
    public string PermissionsPolicyValue { get; set; } = "geolocation=(), microphone=(), camera=()";
    /// <summary>Send Cross-Origin-Opener-Policy.</summary>
    public bool AddCrossOriginOpenerPolicyHeader { get; set; }
    /// <summary>Value of Cross-Origin-Opener-Policy.</summary>
    public string CrossOriginOpenerPolicyValue { get; set; } = "same-origin";
    /// <summary>Send Cross-Origin-Resource-Policy.</summary>
    public bool AddCrossOriginResourcePolicyHeader { get; set; }
    /// <summary>Value of Cross-Origin-Resource-Policy.</summary>
    public string CrossOriginResourcePolicyValue { get; set; } = "same-origin";
    /// <summary>Send Strict-Transport-Security. Enable only when the whole site works over HTTPS.</summary>
    public bool AddStrictTransportSecurityHeader { get; set; }
    /// <summary>Value of Strict-Transport-Security.</summary>
    public string StrictTransportSecurityValue { get; set; } = "max-age=31536000; includeSubDomains";
    /// <summary>Extra headers added with the security headers.</summary>
    public Dictionary<string, string> CustomHeaders { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    internal static ResponseSecurityHeadersOptions FromJson(JsonElement json)
    {
        var options = new ResponseSecurityHeadersOptions();

        if (TryGetProperty(json, nameof(Enabled), out var enabled))
        {
            options.Enabled = enabled.GetBoolean();
        }

        if (TryGetProperty(json, nameof(AddContentTypeOptionsHeader), out var addContentTypeOptionsHeader))
        {
            options.AddContentTypeOptionsHeader = addContentTypeOptionsHeader.GetBoolean();
        }

        if (TryGetProperty(json, nameof(AddFrameOptionsHeader), out var addFrameOptionsHeader))
        {
            options.AddFrameOptionsHeader = addFrameOptionsHeader.GetBoolean();
        }

        if (TryGetProperty(json, nameof(FrameOptionsValue), out var frameOptionsValue))
        {
            options.FrameOptionsValue = frameOptionsValue.GetString() ?? options.FrameOptionsValue;
        }

        if (TryGetProperty(json, nameof(AddReferrerPolicyHeader), out var addReferrerPolicyHeader))
        {
            options.AddReferrerPolicyHeader = addReferrerPolicyHeader.GetBoolean();
        }

        if (TryGetProperty(json, nameof(ReferrerPolicyValue), out var referrerPolicyValue))
        {
            options.ReferrerPolicyValue = referrerPolicyValue.GetString() ?? options.ReferrerPolicyValue;
        }

        if (TryGetProperty(json, nameof(AddPermissionsPolicyHeader), out var addPermissionsPolicyHeader))
        {
            options.AddPermissionsPolicyHeader = addPermissionsPolicyHeader.GetBoolean();
        }

        if (TryGetProperty(json, nameof(PermissionsPolicyValue), out var permissionsPolicyValue))
        {
            options.PermissionsPolicyValue = permissionsPolicyValue.GetString() ?? options.PermissionsPolicyValue;
        }

        if (TryGetProperty(json, nameof(AddCrossOriginOpenerPolicyHeader), out var addCrossOriginOpenerPolicyHeader))
        {
            options.AddCrossOriginOpenerPolicyHeader = addCrossOriginOpenerPolicyHeader.GetBoolean();
        }

        if (TryGetProperty(json, nameof(CrossOriginOpenerPolicyValue), out var crossOriginOpenerPolicyValue))
        {
            options.CrossOriginOpenerPolicyValue =
                crossOriginOpenerPolicyValue.GetString() ?? options.CrossOriginOpenerPolicyValue;
        }

        if (TryGetProperty(json, nameof(AddCrossOriginResourcePolicyHeader), out var addCrossOriginResourcePolicyHeader))
        {
            options.AddCrossOriginResourcePolicyHeader = addCrossOriginResourcePolicyHeader.GetBoolean();
        }

        if (TryGetProperty(json, nameof(CrossOriginResourcePolicyValue), out var crossOriginResourcePolicyValue))
        {
            options.CrossOriginResourcePolicyValue =
                crossOriginResourcePolicyValue.GetString() ?? options.CrossOriginResourcePolicyValue;
        }

        if (TryGetProperty(json, nameof(AddStrictTransportSecurityHeader), out var addStrictTransportSecurityHeader))
        {
            options.AddStrictTransportSecurityHeader = addStrictTransportSecurityHeader.GetBoolean();
        }

        if (TryGetProperty(json, nameof(StrictTransportSecurityValue), out var strictTransportSecurityValue))
        {
            options.StrictTransportSecurityValue =
                strictTransportSecurityValue.GetString() ?? options.StrictTransportSecurityValue;
        }

        if (TryGetProperty(json, nameof(CustomHeaders), out var customHeaders) &&
            customHeaders.ValueKind == JsonValueKind.Object)
        {
            foreach (var header in customHeaders.EnumerateObject())
            {
                options.CustomHeaders[header.Name] = header.Value.GetString() ?? string.Empty;
            }
        }

        options.Clamp();
        return options;
    }

    internal void Clamp()
    {
        FrameOptionsValue = string.IsNullOrWhiteSpace(FrameOptionsValue) ? "DENY" : FrameOptionsValue.Trim();
        ReferrerPolicyValue = string.IsNullOrWhiteSpace(ReferrerPolicyValue)
            ? "no-referrer"
            : ReferrerPolicyValue.Trim();
        PermissionsPolicyValue = string.IsNullOrWhiteSpace(PermissionsPolicyValue)
            ? "geolocation=(), microphone=(), camera=()"
            : PermissionsPolicyValue.Trim();
        CrossOriginOpenerPolicyValue = string.IsNullOrWhiteSpace(CrossOriginOpenerPolicyValue)
            ? "same-origin"
            : CrossOriginOpenerPolicyValue.Trim();
        CrossOriginResourcePolicyValue = string.IsNullOrWhiteSpace(CrossOriginResourcePolicyValue)
            ? "same-origin"
            : CrossOriginResourcePolicyValue.Trim();
        StrictTransportSecurityValue = string.IsNullOrWhiteSpace(StrictTransportSecurityValue)
            ? "max-age=31536000; includeSubDomains"
            : StrictTransportSecurityValue.Trim();
    }

    private static bool TryGetProperty(JsonElement json, string propertyName, out JsonElement value)
    {
        var camelName = char.ToLowerInvariant(propertyName[0]) + propertyName[1..];
        return json.TryGetProperty(propertyName, out value) || json.TryGetProperty(camelName, out value);
    }
}

public sealed class RequestValidationOptions
{
    /// <summary>On by default: bounded path/query/cookie sizes and refusal of backslash or encoded traversal paths.</summary>
    public bool Enabled { get; set; } = true;
    /// <summary>Refuse HTTP/1.1 requests without a Host header.</summary>
    public bool RequireHostHeaderForHttp11 { get; set; } = true;
    /// <summary>Refuse request paths containing a backslash.</summary>
    public bool RejectBackslashInPath { get; set; } = true;
    /// <summary>Refuse paths that contain ".." segments, also when percent-encoded.</summary>
    public bool RejectEncodedPathTraversal { get; set; } = true;
    /// <summary>Longest request path, in characters; longer gets 414. 0 disables the check.</summary>
    public int MaxPathLength { get; set; } = 2048;
    /// <summary>Longest query string, in characters; longer gets 414. 0 disables the check.</summary>
    public int MaxQueryStringLength { get; set; } = 4096;
    /// <summary>Largest number of query parameters; more get 400.</summary>
    public int MaxQueryParameterCount { get; set; } = 128;
    /// <summary>Largest number of cookies in one request; more get 400.</summary>
    public int MaxCookieCount { get; set; } = 64;
    /// <summary>Longest single cookie, in bytes; longer cookies are ignored.</summary>
    public int MaxCookieLengthBytes { get; set; } = 4096;
    /// <summary>Host header values accepted (port ignored). Empty accepts any host; others get 403.</summary>
    public string[] AllowedHosts { get; set; } = [];

    internal static RequestValidationOptions FromJson(JsonElement json)
    {
        var options = new RequestValidationOptions();

        if (TryGetProperty(json, nameof(Enabled), out var enabled))
        {
            options.Enabled = enabled.GetBoolean();
        }

        if (TryGetProperty(json, nameof(RequireHostHeaderForHttp11), out var requireHostHeaderForHttp11))
        {
            options.RequireHostHeaderForHttp11 = requireHostHeaderForHttp11.GetBoolean();
        }

        if (TryGetProperty(json, nameof(RejectBackslashInPath), out var rejectBackslashInPath))
        {
            options.RejectBackslashInPath = rejectBackslashInPath.GetBoolean();
        }

        if (TryGetProperty(json, nameof(RejectEncodedPathTraversal), out var rejectEncodedPathTraversal))
        {
            options.RejectEncodedPathTraversal = rejectEncodedPathTraversal.GetBoolean();
        }

        if (TryGetProperty(json, nameof(MaxPathLength), out var maxPathLength))
        {
            options.MaxPathLength = maxPathLength.GetInt32();
        }

        if (TryGetProperty(json, nameof(MaxQueryStringLength), out var maxQueryStringLength))
        {
            options.MaxQueryStringLength = maxQueryStringLength.GetInt32();
        }

        if (TryGetProperty(json, nameof(MaxQueryParameterCount), out var maxQueryParameterCount))
        {
            options.MaxQueryParameterCount = maxQueryParameterCount.GetInt32();
        }

        if (TryGetProperty(json, nameof(MaxCookieCount), out var maxCookieCount))
        {
            options.MaxCookieCount = maxCookieCount.GetInt32();
        }

        if (TryGetProperty(json, nameof(MaxCookieLengthBytes), out var maxCookieLengthBytes))
        {
            options.MaxCookieLengthBytes = maxCookieLengthBytes.GetInt32();
        }

        if (TryGetProperty(json, nameof(AllowedHosts), out var allowedHosts) &&
            allowedHosts.ValueKind == JsonValueKind.Array)
        {
            options.AllowedHosts = allowedHosts.EnumerateArray()
                .Select(item => item.GetString())
                .OfType<string>()
                .ToArray();
        }

        options.Clamp();
        return options;
    }

    internal void Clamp()
    {
        MaxPathLength = Math.Max(0, MaxPathLength);
        MaxQueryStringLength = Math.Max(0, MaxQueryStringLength);
        MaxQueryParameterCount = Math.Max(1, MaxQueryParameterCount);
        MaxCookieCount = Math.Max(1, MaxCookieCount);
        MaxCookieLengthBytes = Math.Max(128, MaxCookieLengthBytes);
        AllowedHosts = AllowedHosts
            .Where(host => !string.IsNullOrWhiteSpace(host))
            .Select(host => host.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static bool TryGetProperty(JsonElement json, string propertyName, out JsonElement value)
    {
        var camelName = char.ToLowerInvariant(propertyName[0]) + propertyName[1..];
        return json.TryGetProperty(propertyName, out value) || json.TryGetProperty(camelName, out value);
    }
}

public sealed class RateLimitOptions
{
    public bool Enabled { get; set; }
    /// <summary>Requests allowed per refill period, per client IP.</summary>
    public int PermitLimit { get; set; } = 120;
    /// <summary>Size of the token bucket: how many requests a client may make in a burst.</summary>
    public int BurstLimit { get; set; } = 120;
    /// <summary>Seconds over which PermitLimit tokens are refilled.</summary>
    public int RefillPeriodSeconds { get; set; } = 60;
    /// <summary>Seconds a client stays blocked after exceeding the limit. 0 only rejects the excess requests.</summary>
    public int BlockDurationSeconds { get; set; }
    /// <summary>Send Retry-After and X-RateLimit-* headers.</summary>
    public bool AddResponseHeaders { get; set; } = true;
    /// <summary>Count WebSocket handshakes against the limit.</summary>
    public bool ApplyToWebSocketHandshake { get; set; } = true;
    /// <summary>Largest number of client IPs tracked at once.</summary>
    public int MaxTrackedClients { get; set; } = 10000;
    /// <summary>Client IPs that are never limited.</summary>
    public string[] IgnoredIps { get; set; } = [];

    internal static RateLimitOptions FromJson(JsonElement json)
    {
        var options = new RateLimitOptions();

        if (TryGetProperty(json, nameof(Enabled), out var enabled))
        {
            options.Enabled = enabled.GetBoolean();
        }

        if (TryGetProperty(json, nameof(PermitLimit), out var permitLimit))
        {
            options.PermitLimit = permitLimit.GetInt32();
        }

        if (TryGetProperty(json, nameof(BurstLimit), out var burstLimit))
        {
            options.BurstLimit = burstLimit.GetInt32();
        }

        if (TryGetProperty(json, nameof(RefillPeriodSeconds), out var refillPeriodSeconds))
        {
            options.RefillPeriodSeconds = refillPeriodSeconds.GetInt32();
        }

        if (TryGetProperty(json, nameof(BlockDurationSeconds), out var blockDurationSeconds))
        {
            options.BlockDurationSeconds = blockDurationSeconds.GetInt32();
        }

        if (TryGetProperty(json, nameof(AddResponseHeaders), out var addResponseHeaders))
        {
            options.AddResponseHeaders = addResponseHeaders.GetBoolean();
        }

        if (TryGetProperty(json, nameof(ApplyToWebSocketHandshake), out var applyToWebSocketHandshake))
        {
            options.ApplyToWebSocketHandshake = applyToWebSocketHandshake.GetBoolean();
        }

        if (TryGetProperty(json, nameof(MaxTrackedClients), out var maxTrackedClients))
        {
            options.MaxTrackedClients = maxTrackedClients.GetInt32();
        }

        if (TryGetProperty(json, nameof(IgnoredIps), out var ignoredIps) &&
            ignoredIps.ValueKind == JsonValueKind.Array)
        {
            options.IgnoredIps = ignoredIps.EnumerateArray()
                .Select(item => item.GetString())
                .OfType<string>()
                .ToArray();
        }

        options.Clamp();
        return options;
    }

    internal void Clamp()
    {
        PermitLimit = Math.Max(1, PermitLimit);
        BurstLimit = Math.Max(PermitLimit, BurstLimit);
        RefillPeriodSeconds = Math.Max(1, RefillPeriodSeconds);
        BlockDurationSeconds = Math.Max(0, BlockDurationSeconds);
        MaxTrackedClients = Math.Max(256, MaxTrackedClients);
        IgnoredIps = IgnoredIps
            .Where(ip => !string.IsNullOrWhiteSpace(ip))
            .Select(ip => ip.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static bool TryGetProperty(JsonElement json, string propertyName, out JsonElement value)
    {
        var camelName = char.ToLowerInvariant(propertyName[0]) + propertyName[1..];
        return json.TryGetProperty(propertyName, out value) || json.TryGetProperty(camelName, out value);
    }
}
