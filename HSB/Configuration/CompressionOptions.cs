// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.IO.Compression;
using System.Text.Json;

namespace HSB;

/// <summary>
/// Response compression (gzip and Brotli), negotiated with the client's <c>Accept-Encoding</c>. Off by default.
/// Only responses whose whole body is known are compressed (not streams, ranges or already encoded content).
/// </summary>
/// <remarks>
/// Compressing responses that mix secrets with attacker-influenced text can leak the secrets (the BREACH attack on HTTPS).
/// Enable it for public content, or make sure tokens in the body are masked per response.
/// </remarks>
public sealed class CompressionOptions
{
    public bool Enabled { get; set; }

    /// <summary>Bodies smaller than this are sent as they are: the saving does not pay for the CPU.</summary>
    public int MinSizeBytes { get; set; } = 1024;

    /// <summary>Static files larger than this are never compressed on the fly.</summary>
    public int MaxStaticFileBytes { get; set; } = 1024 * 1024;

    public CompressionLevel Level { get; set; } = CompressionLevel.Fastest;

    /// <summary>Media types to compress: exact (<c>application/json</c>) or a prefix ending in <c>/*</c> (<c>text/*</c>).</summary>
    public string[] MimeTypes { get; set; } =
    [
        "text/*",
        "application/json",
        "application/javascript",
        "application/xml",
        "application/x-ndjson",
        "image/svg+xml"
    ];

    internal static CompressionOptions FromJson(JsonElement json)
    {
        var options = new CompressionOptions();

        if (json.TryGetProperty(nameof(Enabled), out var enabled) || json.TryGetProperty("enabled", out enabled))
        {
            options.Enabled = enabled.GetBoolean();
        }

        if (json.TryGetProperty(nameof(MinSizeBytes), out var min) || json.TryGetProperty("minSizeBytes", out min))
        {
            options.MinSizeBytes = Math.Max(0, min.GetInt32());
        }

        if (json.TryGetProperty(nameof(MaxStaticFileBytes), out var maxStatic) || json.TryGetProperty("maxStaticFileBytes", out maxStatic))
        {
            options.MaxStaticFileBytes = Math.Max(0, maxStatic.GetInt32());
        }

        if (json.TryGetProperty(nameof(Level), out var level) || json.TryGetProperty("level", out level))
        {
            options.Level = level.ValueKind == JsonValueKind.String
                ? Enum.Parse<CompressionLevel>(level.GetString()!, ignoreCase: true)
                : (CompressionLevel) level.GetInt32();
        }

        if ((json.TryGetProperty(nameof(MimeTypes), out var types) || json.TryGetProperty("mimeTypes", out types)) &&
            types.ValueKind == JsonValueKind.Array)
        {
            options.MimeTypes = types.EnumerateArray().Select(t => t.GetString()).OfType<string>().ToArray();
        }

        return options;
    }

    internal bool IsCompressible(string mimeType)
    {
        var type = mimeType.Split(';')[0].Trim();
        return MimeTypes.Any(pattern => pattern.EndsWith("/*", StringComparison.Ordinal)
            ? type.StartsWith(pattern[..^1], StringComparison.OrdinalIgnoreCase)
            : type.Equals(pattern, StringComparison.OrdinalIgnoreCase));
    }
}
