// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;

namespace HSB.Http.Http2;

/// <summary>Validates the header list of an HTTP/2 request (RFC 9113 section 8.2 and 8.3) and turns it into an <see cref="Http2Request"/>.</summary>
internal static class Http2RequestValidator
{
    private static readonly HashSet<string> ConnectionSpecific = new(StringComparer.Ordinal)
    {
        "connection", "keep-alive", "proxy-connection", "transfer-encoding", "upgrade"
    };

    private static bool IsTokenChar(char c) =>
        c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or
            '!' or '#' or '$' or '%' or '&' or '\'' or '*' or '+' or '-' or '.' or '^' or '_' or '`' or '|' or '~';

    /// <summary>Throws a stream error for a malformed request; returns the declared content length, if any.</summary>
    public static long? Validate(IReadOnlyList<(string Name, string Value)> headers, int streamId, out string method)
    {
        method = "";
        string? scheme = null, path = null, authority = null, host = null;
        long? contentLength = null;
        var regularSeen = false;

        Http2StreamException Malformed(string why) => new(streamId, Http2Error.ProtocolError, why);

        foreach (var (name, value) in headers)
        {
            if (value.Any(c => c is '\0' or '\r' or '\n'))
            {
                throw Malformed("illegal character in a header value");
            }

            if (name.Length > 0 && name[0] == ':')
            {
                if (regularSeen)
                {
                    throw Malformed("pseudo-header after a regular header");
                }

                switch (name)
                {
                    case ":method" when method == "": method = value; break;
                    case ":scheme" when scheme == null: scheme = value; break;
                    case ":path" when path == null: path = value; break;
                    case ":authority" when authority == null: authority = value; break;
                    default: throw Malformed($"unexpected or repeated pseudo-header {name}");
                }

                continue;
            }

            regularSeen = true;
            if (name.Length == 0 || name.Any(c => !IsTokenChar(c) || c is >= 'A' and <= 'Z'))
            {
                throw Malformed("header names must be lowercase tokens");
            }

            if (ConnectionSpecific.Contains(name))
            {
                throw Malformed($"connection-specific header {name}");
            }

            if (name == "te" && !string.Equals(value.Trim(), "trailers", StringComparison.OrdinalIgnoreCase))
            {
                throw Malformed("TE other than trailers");
            }

            if (name == "host")
            {
                host = value;
            }

            if (name == "content-length")
            {
                if (value.Length == 0 || value.Length > 18 || !value.All(char.IsAsciiDigit) ||
                    !long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ||
                    contentLength.HasValue && contentLength != parsed)
                {
                    throw Malformed("invalid content-length");
                }

                contentLength = parsed;
            }
        }

        if (method == "" || !method.All(IsTokenChar))
        {
            throw Malformed("missing or invalid :method");
        }

        if (method == "CONNECT")
        {
            throw Malformed("CONNECT is not supported");
        }

        if (string.IsNullOrEmpty(scheme) || string.IsNullOrEmpty(path))
        {
            throw Malformed("missing :scheme or :path");
        }

        if (path != "*" && path[0] != '/' || path == "*" && method != "OPTIONS" ||
            path.Any(c => c <= ' ' || c == 0x7F))
        {
            throw Malformed("invalid :path");
        }

        if (authority != null && host != null && !string.Equals(authority, host, StringComparison.OrdinalIgnoreCase))
        {
            throw Malformed(":authority and host disagree");
        }

        return contentLength;
    }

    public static Http2Request Build(IReadOnlyList<(string Name, string Value)> headers, byte[] body)
    {
        string method = "", scheme = "", path = "", authority = "";
        var regular = new List<(string Name, string Value)>();
        var cookies = new List<string>();
        foreach (var (name, value) in headers)
        {
            switch (name)
            {
                case ":method": method = value; break;
                case ":scheme": scheme = value; break;
                case ":path": path = value; break;
                case ":authority": authority = value; break;
                case "cookie": cookies.Add(value); break;
                case "host": if (authority == "") authority = value; break;
                case "content-length": break; // restated from the real body length
                default: regular.Add((name, value)); break;
            }
        }

        // HTTP/2 splits the Cookie header into several fields; HTTP/1.1 handlers expect one
        if (cookies.Count > 0)
        {
            regular.Add(("cookie", string.Join("; ", cookies)));
        }

        return new Http2Request(method, scheme, authority, path, regular, body);
    }
}
