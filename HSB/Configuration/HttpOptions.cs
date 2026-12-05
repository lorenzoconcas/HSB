// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using HSB.Utils;

namespace HSB;

/// <summary>HTTP protocol versions a server can speak.</summary>
[Flags]
public enum HttpVersions
{
    /// <summary>HTTP/1.0 and HTTP/1.1 (they are always served together).</summary>
    Http11 = 1,

    /// <summary>HTTP/2 (RFC 9113): multiplexed requests on one connection. Over TLS it is negotiated with ALPN; in cleartext it needs <see cref="HttpOptions.AllowCleartextHttp2"/>.</summary>
    Http2 = 2,

    /// <summary>HTTP/3 (RFC 9114) over QUIC, on the HTTPS port (UDP). Needs TLS and a platform where .NET has QUIC support (Linux with libmsquic, Windows 11 / Server 2022 or later); elsewhere it is skipped with a warning.</summary>
    Http3 = 4
}

public sealed class HttpOptions
{
    private HttpVersions versions = HttpVersions.Http11;

    /// <summary>
    /// Accept HTTP/2 without TLS ("h2c with prior knowledge": the client starts with the HTTP/2 preface). Browsers never
    /// do; it is for tests, tools and a trusted proxy in front of the server. Off by default.
    /// </summary>
    public bool AllowCleartextHttp2 { get; set; }

    /// <summary>HTTP/2 limits and tuning.</summary>
    public Http2Options Http2 { get; set; } = new();

    /// <summary>HTTP/3 limits and tuning.</summary>
    public Http3Options Http3 { get; set; } = new();

    /// <summary>
    /// Protocol versions the server accepts. Over TLS the version is negotiated with ALPN, so clients that do not
    /// speak a version simply use another one. HTTP/1.1 is always on.
    /// </summary>
    public HttpVersions Versions
    {
        get => versions;
        set
        {
            if ((value & HttpVersions.Http11) == 0)
            {
                throw new ArgumentException("HTTP/1.1 cannot be disabled: it is the fallback every client understands", nameof(value));
            }

            versions = value;
        }
    }

    /// <summary>Largest request body accepted, in bytes. Larger bodies get 413 before they are read (also while reading a chunked body). The whole body is buffered in memory or, for multipart uploads, in a temporary file.</summary>
    public long MaxBodySizeBytes { get; set; } = 64L * 1024L * 1024L;
    /// <summary>Largest number of header fields in one request head; more get 431.</summary>
    public int MaxHeaders { get; set; } = 100;
    /// <summary>Largest size of the whole request head (request line and headers), in bytes; larger gets 431.</summary>
    public int MaxHeaderSizeBytes { get; set; } = 64 * Configuration.KILOBYTE;
    /// <summary>Longest request line (method, target and version), in bytes; longer gets 414.</summary>
    public int MaxRequestLineSizeBytes { get; set; } = 8 * Configuration.KILOBYTE;
    /// <summary>Seconds an idle persistent connection waits for the next request before it is closed.</summary>
    public int KeepAliveTimeoutSeconds { get; set; } = 30;
    /// <summary>
    /// Seconds the client may accept no data of a response (it stopped reading, or grants no HTTP/2 flow-control window)
    /// before the connection, or the stream, is dropped. It limits each piece of at most 64 KB, not the whole response.
    /// WebSocket connections use <c>WebSockets.IdleTimeoutMilliseconds</c> instead.
    /// </summary>
    public int WriteTimeoutSeconds { get; set; } = 30;
    /// <summary>Total seconds the client has to send the complete request head (a deadline for the whole head, not per read); late gets 408.</summary>
    public int HeaderReadTimeoutSeconds { get; set; } = 15;
    /// <summary>Seconds allowed between reads while a request body is being received.</summary>
    public int BodyReadTimeoutSeconds { get; set; } = 300;
    /// <summary>Size of the buffer used to read from a connection, in bytes.</summary>
    public int ReadBufferSizeBytes { get; set; } = 16 * Configuration.KILOBYTE;

    /// <summary>Maximum number of simultaneously open client connections; extra ones are closed immediately.</summary>
    public int MaxConcurrentConnections { get; set; } = 4096;

    /// <summary>HTTP/1.1 persistent connections: several requests are served over one connection.</summary>
    public bool EnableKeepAlive { get; set; } = true;

    /// <summary>Requests served on one persistent connection before it is closed (0 = unlimited).</summary>
    public int MaxRequestsPerConnection { get; set; } = 1000;

    internal static HttpOptions FromJson(JsonElement json, int legacyRequestMaxSize = 0)
    {
        var options = new HttpOptions();

        if (legacyRequestMaxSize > 0)
        {
            options.MaxBodySizeBytes = Math.Max(options.MaxBodySizeBytes, legacyRequestMaxSize);
        }

        if (TryGetProperty(json, "maxBodySize", out var maxBodySizeElement))
        {
            options.MaxBodySizeBytes = ReadByteValue(maxBodySizeElement, options.MaxBodySizeBytes);
        }

        if (TryGetProperty(json, "maxHeaders", out var maxHeadersElement))
        {
            options.MaxHeaders = maxHeadersElement.GetInt32();
        }

        if (TryGetProperty(json, "maxHeaderSize", out var maxHeaderSizeElement))
        {
            options.MaxHeaderSizeBytes = SizeUtils.ClampToInt(
                ReadByteValue(maxHeaderSizeElement, options.MaxHeaderSizeBytes),
                1024);
        }

        if (TryGetProperty(json, "maxRequestLineSize", out var maxRequestLineSizeElement))
        {
            options.MaxRequestLineSizeBytes = SizeUtils.ClampToInt(
                ReadByteValue(maxRequestLineSizeElement, options.MaxRequestLineSizeBytes),
                256);
        }

        if (TryGetProperty(json, "keepAliveTimeout", out var keepAliveTimeoutElement))
        {
            options.KeepAliveTimeoutSeconds = keepAliveTimeoutElement.GetInt32();
        }

        if (TryGetProperty(json, "writeTimeout", out var writeTimeoutElement))
        {
            options.WriteTimeoutSeconds = writeTimeoutElement.GetInt32();
        }

        if (TryGetProperty(json, "headerReadTimeout", out var headerReadTimeoutElement))
        {
            options.HeaderReadTimeoutSeconds = headerReadTimeoutElement.GetInt32();
        }

        if (TryGetProperty(json, "bodyReadTimeout", out var bodyReadTimeoutElement))
        {
            options.BodyReadTimeoutSeconds = bodyReadTimeoutElement.GetInt32();
        }

        if (TryGetProperty(json, "maxConcurrentConnections", out var maxConnectionsElement))
        {
            options.MaxConcurrentConnections = maxConnectionsElement.GetInt32();
        }

        if (TryGetProperty(json, "versions", out var versionsElement))
        {
            var parsed = (HttpVersions) 0;
            // SaveToJson writes the flags as a number; hand-written files use names
            var names = versionsElement.ValueKind switch
            {
                JsonValueKind.Number => [],
                JsonValueKind.Array => versionsElement.EnumerateArray().Select(e => e.GetString() ?? "").ToList(),
                _ => [versionsElement.GetString() ?? ""]
            };
            if (versionsElement.ValueKind == JsonValueKind.Number)
            {
                parsed = (HttpVersions) versionsElement.GetInt32();
            }

            foreach (var item in names)
            {
                parsed |= item.Trim().ToLowerInvariant() switch
                {
                    "http/1.1" or "http1.1" or "http11" or "1.1" => HttpVersions.Http11,
                    "h2" or "http/2" or "http2" or "2" => HttpVersions.Http2,
                    "h3" or "http/3" or "http3" or "3" => HttpVersions.Http3,
                    _ => throw new InvalidDataException($"Unknown HTTP version '{item}' (use \"http/1.1\", \"h2\" or \"h3\")")
                };
            }

            options.Versions = parsed;
        }

        if (TryGetProperty(json, "allowCleartextHttp2", out var h2cElement))
        {
            options.AllowCleartextHttp2 = h2cElement.GetBoolean();
        }

        if (TryGetProperty(json, "http2", out var http2Element) && http2Element.ValueKind == JsonValueKind.Object)
        {
            options.Http2 = Http2Options.FromJson(http2Element);
        }

        if (TryGetProperty(json, "http3", out var http3Element) && http3Element.ValueKind == JsonValueKind.Object)
        {
            options.Http3 = Http3Options.FromJson(http3Element);
        }

        if (TryGetProperty(json, "enableKeepAlive", out var enableKeepAliveElement))
        {
            options.EnableKeepAlive = enableKeepAliveElement.GetBoolean();
        }

        if (TryGetProperty(json, "maxRequestsPerConnection", out var maxRequestsPerConnectionElement))
        {
            options.MaxRequestsPerConnection = maxRequestsPerConnectionElement.GetInt32();
        }

        if (TryGetProperty(json, "readBufferSize", out var readBufferSizeElement))
        {
            options.ReadBufferSizeBytes = SizeUtils.ClampToInt(
                ReadByteValue(readBufferSizeElement, options.ReadBufferSizeBytes),
                1024);
        }

        options.Clamp();
        return options;
    }

    internal void ApplyLegacyRequestMaxSize(int legacyRequestMaxSize)
    {
        if (legacyRequestMaxSize > 0)
        {
            MaxBodySizeBytes = Math.Max(MaxBodySizeBytes, legacyRequestMaxSize);
        }

        Clamp();
    }

    internal void Clamp()
    {
        MaxBodySizeBytes = Math.Max(Configuration.KILOBYTE, MaxBodySizeBytes);
        MaxHeaders = Math.Max(1, MaxHeaders);
        MaxHeaderSizeBytes = Math.Max(1024, MaxHeaderSizeBytes);
        MaxRequestLineSizeBytes = Math.Max(256, MaxRequestLineSizeBytes);
        KeepAliveTimeoutSeconds = Math.Max(5, KeepAliveTimeoutSeconds);
        WriteTimeoutSeconds = Math.Max(1, WriteTimeoutSeconds);
        HeaderReadTimeoutSeconds = Math.Max(1, HeaderReadTimeoutSeconds);
        BodyReadTimeoutSeconds = Math.Max(HeaderReadTimeoutSeconds, BodyReadTimeoutSeconds);
        ReadBufferSizeBytes = Math.Max(1024, ReadBufferSizeBytes);
        MaxConcurrentConnections = Math.Max(1, MaxConcurrentConnections);
        MaxRequestsPerConnection = Math.Max(0, MaxRequestsPerConnection);
    }

    private static bool TryGetProperty(JsonElement json, string camelName, out JsonElement value)
    {
        // The serializer writes "MaxBodySizeBytes" and "KeepAliveTimeoutSeconds"; hand-written files use the short
        // "maxBodySize" / "keepAliveTimeout". Both work, in any letter case.
        return JsonUtils.Find(json, camelName, out value) ||
               JsonUtils.Find(json, camelName + "Bytes", out value) ||
               JsonUtils.Find(json, camelName + "Seconds", out value);
    }

    private static long ReadByteValue(JsonElement value, long fallbackValue)
    {
        return value.ValueKind switch
        {
            JsonValueKind.String => SizeUtils.ParseBytes(value.GetString(), fallbackValue),
            JsonValueKind.Number => value.TryGetInt64(out var numericValue) ? numericValue : fallbackValue,
            _ => fallbackValue
        };
    }
}
