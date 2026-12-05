// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;

namespace HSB;

/// <summary>
/// Limits and tuning of HTTP/2 connections (see <see cref="HttpOptions.Versions"/>). The defaults suit most servers;
/// the abuse limits close connections that behave like the known HTTP/2 denial-of-service attacks.
/// </summary>
public sealed class Http2Options
{
    /// <summary>Requests a client may have in flight on one connection (SETTINGS_MAX_CONCURRENT_STREAMS). Streams opened beyond it are refused.</summary>
    public int MaxConcurrentStreams { get; set; } = 100;

    /// <summary>Flow-control window of each stream, in bytes: how much of a request body the client may send before we acknowledge it. Between 65535 and 2147483647.</summary>
    public int InitialStreamWindowSizeBytes { get; set; } = 1024 * 1024;

    /// <summary>Flow-control window of the whole connection, in bytes. Between 65535 and 2147483647.</summary>
    public int ConnectionWindowSizeBytes { get; set; } = 4 * 1024 * 1024;

    /// <summary>Largest frame payload we accept, in bytes (SETTINGS_MAX_FRAME_SIZE). Between 16384 and 16777215.</summary>
    public int MaxFrameSizeBytes { get; set; } = 16384;

    /// <summary>Largest header block (HEADERS plus CONTINUATION frames, still compressed) accepted for one request, in bytes; a bigger one closes the connection (protects against CONTINUATION floods).</summary>
    public int MaxHeaderBlockBytes { get; set; } = 128 * 1024;

    /// <summary>Streams a client may reset in 10 seconds before the connection is closed with ENHANCE_YOUR_CALM (protects against the Rapid Reset attack).</summary>
    public int MaxStreamResetsPer10Seconds { get; set; } = 1000;

    /// <summary>PING, SETTINGS, PRIORITY, WINDOW_UPDATE and empty DATA frames accepted in 10 seconds before the connection is closed with ENHANCE_YOUR_CALM.</summary>
    public int MaxControlFramesPer10Seconds { get; set; } = 10000;

    internal void Validate()
    {
        if (MaxConcurrentStreams < 1) throw new ArgumentOutOfRangeException(nameof(MaxConcurrentStreams));
        if (InitialStreamWindowSizeBytes is < 65535 or > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(InitialStreamWindowSizeBytes));
        if (ConnectionWindowSizeBytes < 65535) throw new ArgumentOutOfRangeException(nameof(ConnectionWindowSizeBytes));
        if (MaxFrameSizeBytes is < 16384 or > 16777215) throw new ArgumentOutOfRangeException(nameof(MaxFrameSizeBytes));
        if (MaxHeaderBlockBytes < 1024) throw new ArgumentOutOfRangeException(nameof(MaxHeaderBlockBytes));
    }

    internal static Http2Options FromJson(JsonElement json)
    {
        var options = new Http2Options();
        int Read(string key, int fallback) =>
            json.EnumerateObject().FirstOrDefault(p => string.Equals(p.Name, key, StringComparison.OrdinalIgnoreCase)) is { Name: not null } p
                ? p.Value.GetInt32()
                : fallback;
        options.MaxConcurrentStreams = Read("maxConcurrentStreams", options.MaxConcurrentStreams);
        options.InitialStreamWindowSizeBytes = Read("initialStreamWindowSizeBytes", options.InitialStreamWindowSizeBytes);
        options.ConnectionWindowSizeBytes = Read("connectionWindowSizeBytes", options.ConnectionWindowSizeBytes);
        options.MaxFrameSizeBytes = Read("maxFrameSizeBytes", options.MaxFrameSizeBytes);
        options.MaxHeaderBlockBytes = Read("maxHeaderBlockBytes", options.MaxHeaderBlockBytes);
        options.MaxStreamResetsPer10Seconds = Read("maxStreamResetsPer10Seconds", options.MaxStreamResetsPer10Seconds);
        options.MaxControlFramesPer10Seconds = Read("maxControlFramesPer10Seconds", options.MaxControlFramesPer10Seconds);
        options.Validate();
        return options;
    }
}
