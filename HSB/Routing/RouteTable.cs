// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using HttpMethod = HSB.Constants.HttpMethod;

namespace HSB.Routing;

/// <summary>A registered route: what it matches and what it runs.</summary>
internal sealed class RouteEntry(string pattern, HttpMethod method, RouteAction action)
{
    public string Pattern { get; } = pattern;
    public HttpMethod Method { get; } = method;
    public RouteAction Action { get; } = action;
}

/// <summary>
/// Finds the route of a request. A route whose path is written out wins over one with <c>:name</c> segments; among the
/// latter, the one with a literal segment further left wins. A trailing slash is not significant. Registration order only
/// decides between routes that are otherwise equal, so the first one wins.
/// </summary>
internal sealed class RouteTable
{
    private sealed record PatternRoute(string[] Segments, RouteEntry Entry);

    private sealed record Snapshot(
        Dictionary<(HttpMethod, string), RouteEntry> Literal,
        Dictionary<HttpMethod, PatternRoute[]> Patterns);

    private readonly Lock gate = new();

    // replaced as a whole when a route is added, so requests read it without locking
    private volatile Snapshot snapshot = new([], []);

    /// <summary>Leading slash added, one trailing slash removed.</summary>
    public static string Normalize(string path)
    {
        if (!path.StartsWith('/'))
        {
            path = "/" + path;
        }

        return path.Length > 1 && path.EndsWith('/') ? path[..^1] : path;
    }

    /// <summary>The prefix of a controller and the path of one of its routes, joined with exactly one slash.</summary>
    public static string Join(string prefix, string path)
    {
        prefix = prefix.Trim('/');
        path = path.TrimStart('/');
        return Normalize(prefix.Length == 0 ? path : path.Length == 0 ? prefix : $"{prefix}/{path}");
    }

    /// <summary>Adds a route; false when an earlier one already takes every request this one could take.</summary>
    public bool Add(RouteEntry entry)
    {
        lock (gate)
        {
            var current = snapshot;
            var segments = entry.Pattern[1..].Split('/');
            if (!segments.Any(IsParameter))
            {
                var literal = new Dictionary<(HttpMethod, string), RouteEntry>(current.Literal);
                if (!literal.TryAdd((entry.Method, entry.Pattern), entry))
                {
                    return false;
                }

                snapshot = current with {Literal = literal};
                return true;
            }

            var patterns = new Dictionary<HttpMethod, PatternRoute[]>(current.Patterns);
            var existing = patterns.GetValueOrDefault(entry.Method, []);
            if (existing.Any(route => Shape(route.Segments) == Shape(segments)))
            {
                return false;
            }

            // OrderBy is stable: equally specific routes keep their registration order
            patterns[entry.Method] = existing.Append(new PatternRoute(segments, entry))
                .OrderBy(route => Specificity(route.Segments), StringComparer.Ordinal)
                .ToArray();
            snapshot = current with {Patterns = patterns};
            return true;
        }
    }

    /// <summary>The route for a request path; the values of its <c>:name</c> segments go to <paramref name="parameters"/>.</summary>
    public RouteEntry? Match(HttpMethod method, string url, IDictionary<string, string>? parameters)
    {
        var current = snapshot;
        var path = Normalize(url);
        if (current.Literal.TryGetValue((method, path), out var entry))
        {
            return entry;
        }

        if (!current.Patterns.TryGetValue(method, out var candidates))
        {
            return null;
        }

        var parts = path[1..].Split('/');
        foreach (var candidate in candidates)
        {
            if (!Matches(candidate.Segments, parts))
            {
                continue;
            }

            if (parameters != null)
            {
                for (var i = 0; i < parts.Length; i++)
                {
                    if (IsParameter(candidate.Segments[i]))
                    {
                        parameters[candidate.Segments[i][1..]] = Decode(parts[i]);
                    }
                }
            }

            return candidate.Entry;
        }

        return null;
    }

    private static bool IsParameter(string segment) => segment.Length > 1 && segment[0] == ':';

    private static string Shape(string[] segments) => string.Join('/', segments.Select(s => IsParameter(s) ? ":" : s));

    private static string Specificity(string[] segments) => string.Concat(segments.Select(s => IsParameter(s) ? '1' : '0'));

    private static bool Matches(string[] pattern, string[] parts)
    {
        if (pattern.Length != parts.Length)
        {
            return false;
        }

        for (var i = 0; i < pattern.Length; i++)
        {
            if (IsParameter(pattern[i]) ? parts[i].Length == 0 : !string.Equals(pattern[i], parts[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Percent-decodes a path segment. An encoded slash stays encoded: a value never gains a path separator.</summary>
    private static string Decode(string segment) =>
        string.Join("%2F", segment.Split("%2F", StringSplitOptions.None)
            .SelectMany(piece => piece.Split("%2f"))
            .Select(Uri.UnescapeDataString));
}
