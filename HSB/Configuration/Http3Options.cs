// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;

namespace HSB;

/// <summary>
/// Limits and tuning of HTTP/3 connections (see <see cref="HttpOptions.Versions"/>). HTTP/3 runs over QUIC on a UDP port
/// (the HTTPS port) and always needs TLS.
/// </summary>
public sealed class Http3Options
{
    /// <summary>Requests a client may have in flight on one connection. Streams beyond it wait until others finish (QUIC enforces it).</summary>
    public int MaxConcurrentStreams { get; set; } = 100;

    /// <summary>Seconds a connection may stay idle before QUIC closes it.</summary>
    public int IdleTimeoutSeconds { get; set; } = 60;

    /// <summary>Request streams a client may abort in 10 seconds before the connection is closed with H3_EXCESSIVE_LOAD (protects against Rapid Reset style attacks).</summary>
    public int MaxStreamAbortsPer10Seconds { get; set; } = 1000;

    /// <summary>Tell HTTP/1.1 and HTTP/2 clients over TLS that HTTP/3 is available, with the <c>Alt-Svc</c> header: this is how browsers learn to switch.</summary>
    public bool AdvertiseAltSvc { get; set; } = true;

    /// <summary>How long, in seconds, clients may remember the <c>Alt-Svc</c> advertisement.</summary>
    public int AltSvcMaxAgeSeconds { get; set; } = 86400;

    internal void Validate()
    {
        if (MaxConcurrentStreams < 1) throw new ArgumentOutOfRangeException(nameof(MaxConcurrentStreams));
        if (IdleTimeoutSeconds < 1) throw new ArgumentOutOfRangeException(nameof(IdleTimeoutSeconds));
        if (AltSvcMaxAgeSeconds < 0) throw new ArgumentOutOfRangeException(nameof(AltSvcMaxAgeSeconds));
    }

    internal static Http3Options FromJson(JsonElement json)
    {
        var options = new Http3Options();
        bool Find(string key, out JsonElement value)
        {
            foreach (var property in json.EnumerateObject())
            {
                if (string.Equals(property.Name, key, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }

            value = default;
            return false;
        }

        if (Find("maxConcurrentStreams", out var v)) options.MaxConcurrentStreams = v.GetInt32();
        if (Find("idleTimeoutSeconds", out v)) options.IdleTimeoutSeconds = v.GetInt32();
        if (Find("maxStreamAbortsPer10Seconds", out v)) options.MaxStreamAbortsPer10Seconds = v.GetInt32();
        if (Find("advertiseAltSvc", out v)) options.AdvertiseAltSvc = v.GetBoolean();
        if (Find("altSvcMaxAgeSeconds", out v)) options.AltSvcMaxAgeSeconds = v.GetInt32();
        options.Validate();
        return options;
    }
}
