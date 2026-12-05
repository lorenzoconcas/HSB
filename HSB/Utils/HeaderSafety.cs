// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace HSB.Utils;

/// <summary>
/// Guards against HTTP response splitting / header injection: header names and values must never
/// contain CR, LF or NUL, otherwise attacker-controlled data (e.g. a decoded query parameter used in
/// a redirect) could terminate the header block and inject headers or a second response.
/// </summary>
internal static class HeaderSafety
{
    public static bool IsUnsafe(string? value)
    {
        return value != null && value.AsSpan().IndexOfAny('\r', '\n', '\0') >= 0;
    }

    /// <summary>Fails fast (developer-facing API) when a header name or value contains control line characters.</summary>
    public static void EnsureSafe(string name, string? value)
    {
        if (IsUnsafe(name) || IsUnsafe(value))
        {
            throw new ArgumentException(
                $"Header '{Sanitize(name)}' contains CR, LF or NUL characters, which are not allowed in HTTP headers");
        }
    }

    /// <summary>Last line of defence when the header block is serialized: strips the forbidden characters.</summary>
    public static string Sanitize(string? value)
    {
        if (string.IsNullOrEmpty(value) || !IsUnsafe(value))
        {
            return value ?? string.Empty;
        }

        return value.Replace("\r", "").Replace("\n", "").Replace("\0", "");
    }
}
