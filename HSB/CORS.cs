// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using HSB.Utils;

namespace HSB;

public class Cors
{
    List<string> allowedOrigins = [];
    List<string> allowedMethods = [];
    List<string> allowedHeaders = [];
    List<string> exposedHeaders = [];

    public List<string> AllowedOrigins
    {
        get => allowedOrigins;
        set => allowedOrigins = value;
    }
    public List<string> AllowedMethods
    {
        get => allowedMethods;
        set => allowedMethods = value;
    }
    public List<string> AllowedHeaders
    {
        get => allowedHeaders;
        set => allowedHeaders = value;
    }
    public List<string> ExposedHeaders
    {
        get => exposedHeaders;
        set => exposedHeaders = value;
    }

    public Cors(
        List<string> origins,
        List<string> methods,
        List<string> headers,
        List<string> exposed
    )
    {
        allowedOrigins = origins;
        allowedMethods = methods;
        allowedHeaders = headers;
        exposedHeaders = exposed;
    }

    public Cors() { }

    public bool IsRequestAllowed(Request req)
    {
        if (!req.Headers.TryGetValue("Origin", out string? origin) || string.IsNullOrWhiteSpace(origin))
        {
            // Requests without Origin are not cross-origin requests and should not be blocked.
            return true;
        }

        if (!IsOriginAllowed(origin))
        {
            return false;
        }

        if (req.Headers.TryGetValue("Access-Control-Request-Method", out string? requestedMethod)
            && !string.IsNullOrWhiteSpace(requestedMethod)
            && !IsMethodAllowed(requestedMethod))
        {
            return false;
        }

        if (req.Headers.TryGetValue("Access-Control-Request-Headers", out string? requestedHeaders)
            && !string.IsNullOrWhiteSpace(requestedHeaders))
        {
            foreach (string header in requestedHeaders.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!IsHeaderAllowed(header))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>True for a CORS preflight: OPTIONS with Origin and Access-Control-Request-Method.</summary>
    internal static bool IsPreflight(Request req)
    {
        return req.Method == HSB.Constants.HttpMethod.Options &&
               req.Headers.ContainsKey("Origin") &&
               req.Headers.ContainsKey("Access-Control-Request-Method");
    }

    /// <summary>
    /// Adds the preflight answer headers. The request was already validated by <see cref="IsRequestAllowed"/>;
    /// "all allowed" configurations echo what the browser asked for (a literal "*" is not valid with credentials).
    /// </summary>
    internal void WritePreflightHeaders(Request req, Response res)
    {
        var requestedMethod = req.Headers["Access-Control-Request-Method"];
        res.SetHeader("Access-Control-Allow-Methods",
            allowedMethods.Count == 0 || allowedMethods.Contains("*") ? requestedMethod : string.Join(", ", allowedMethods));

        if (req.Headers.TryGetValue("Access-Control-Request-Headers", out var requestedHeaders) &&
            !string.IsNullOrWhiteSpace(requestedHeaders))
        {
            res.SetHeader("Access-Control-Allow-Headers",
                allowedHeaders.Count == 0 || allowedHeaders.Contains("*") ? requestedHeaders : string.Join(", ", allowedHeaders));
        }

        res.SetHeader("Access-Control-Max-Age", "600");
        res.SetHeader("Vary", "Origin, Access-Control-Request-Method, Access-Control-Request-Headers");
    }

    public bool IsOriginAllowed(string origin)
    {
        if (allowedOrigins.Count == 0 || allowedOrigins.Contains("*"))
            return true;
        return allowedOrigins.Contains(origin);
    }

    public bool IsMethodAllowed(string method)
    {
        if (allowedMethods.Count == 0 || allowedMethods.Contains("*"))
            return true;
        return allowedMethods.Contains(method);
    }

    public bool IsHeaderAllowed(string header)
    {
        if (allowedHeaders.Count == 0 || allowedHeaders.Contains("*"))
            return true;
        // header names are case-insensitive, and browsers send them in lower case ("content-type")
        return allowedHeaders.Contains(header, StringComparer.OrdinalIgnoreCase);
    }

    public bool IsHeaderAllowed(Request req, string header)
    {
        if (req.Headers.ContainsKey(header))
        {
            return IsHeaderAllowed(req.Headers[header]);
        }
        return false;
    }

    public bool IsExposedHeaderAllowed(string header)
    {
        if (exposedHeaders.Count == 0 || exposedHeaders.Contains("*"))
            return true;
        return exposedHeaders.Contains(header, StringComparer.OrdinalIgnoreCase);
    }

    public bool IsExposedHeaderAllowed(Request req, string header)
    {
        if (req.Headers.ContainsKey(header))
        {
            return IsExposedHeaderAllowed(req.Headers[header]);
        }
        return false;
    }

    internal static Cors FromJson(JsonElement json)
    {
        var cors = new Cors();
        if (JsonUtils.Find(json, "allowedOrigins", out var allowedOrigins))
        {
            foreach (var origin in allowedOrigins.EnumerateArray())
            {
                string? originString = origin.GetString();
                if (originString != null)
                {
                    cors.AllowedOrigins.Add(originString);
                }
            }
        }
        if (JsonUtils.Find(json, "allowedMethods", out var allowedMethods))
        {
            foreach (var method in allowedMethods.EnumerateArray())
            {
                string? methodString = method.GetString();
                if (methodString != null)
                {
                    cors.AllowedMethods.Add(methodString);
                }
            }
        }
        if (JsonUtils.Find(json, "allowedHeaders", out var allowedHeaders))
        {
            foreach (
                var headerString in allowedHeaders
                    .EnumerateArray()
                    .Select(header => header.GetString())
                    .OfType<string>()
            )
            {
                cors.AllowedHeaders.Add(headerString);
            }
        }

        if (!JsonUtils.Find(json, "exposedHeaders", out var exposedHeaders))
            return cors;
        {
            foreach (var header in exposedHeaders.EnumerateArray())
            {
                string? headerString = header.GetString();
                if (headerString != null)
                {
                    cors.ExposedHeaders.Add(headerString);
                }
            }
        }

        return cors;
    }
}
