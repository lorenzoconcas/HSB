// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.Linq;
using System.Text.RegularExpressions;
using HSB.Constants;

namespace HSB.Utils;

internal static class PathUtils
{
    /// <summary>
    /// Returns true when the path contains a parent-directory segment ("..") in raw or
    /// percent-decoded form (any mix of '/' and '\\' separators), or a NUL character.
    /// </summary>
    public static bool IsUnsafePath(string path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        return HasTraversal(path) || HasTraversal(SafeUnescape(path));
    }

    private static bool HasTraversal(string value)
    {
        if (value.Contains('\0')) return true;
        return value.Split('/', '\\').Any(segment => segment == "..");
    }

    private static string SafeUnescape(string value)
    {
        try
        {
            return Uri.UnescapeDataString(value);
        }
        catch (UriFormatException)
        {
            return value;
        }
    }

    /// <summary>
    /// The file name a request path asks for: percent-decoded, so that names with spaces or accents are found. False for
    /// a path that encodes a letter, a digit, <c>-._~</c> or a slash: no client needs to, and it would let a request name
    /// a file in a way that a check on <see cref="Request.Path"/> (in a middleware) does not recognise.
    /// </summary>
    public static bool TryDecodeFilePath(string requestPath, out string decoded)
    {
        decoded = string.Empty;
        for (var i = requestPath.IndexOf('%'); i >= 0 && i + 2 < requestPath.Length; i = requestPath.IndexOf('%', i + 1))
        {
            if (!byte.TryParse(requestPath.AsSpan(i + 1, 2), System.Globalization.NumberStyles.AllowHexSpecifier, null, out var value))
            {
                continue;
            }

            var character = (char) value;
            if (char.IsAsciiLetterOrDigit(character) || character is '-' or '.' or '_' or '~' or '/' or '\\')
            {
                return false;
            }
        }

        decoded = SafeUnescape(requestPath);
        return true;
    }

    /// <summary>
    /// Resolves a request path against a root folder and guarantees the result stays inside it.
    /// </summary>
    public static bool TryResolveUnderRoot(string root, string requestPath, out string fullPath)
    {
        fullPath = string.Empty;
        if (string.IsNullOrEmpty(root) || IsUnsafePath(requestPath)) return false;

        var rootFull = System.IO.Path.GetFullPath(root);
        var candidate = System.IO.Path.GetFullPath(
            System.IO.Path.Combine(rootFull, requestPath.TrimStart('/', '\\')));

        var rootWithSeparator = rootFull.EndsWith(System.IO.Path.DirectorySeparatorChar)
            ? rootFull
            : rootFull + System.IO.Path.DirectorySeparatorChar;

        if (candidate != rootFull && !candidate.StartsWith(rootWithSeparator, StringComparison.Ordinal)) return false;

        fullPath = candidate;
        return true;
    }

    public static string JoinPath(params string[] parts)
    {
        if (parts.Length == 0)
            return string.Empty;

        return string.Join("/", parts
            .Select((part, index) =>
            {
                if (string.IsNullOrWhiteSpace(part))
                    return string.Empty;

                if (index == 0)
                {
                    // Mantiene lo slash iniziale se presente (es. "/api")
                    return Regex.Replace(part, "/+$", "");
                }
                else
                {
                    // Rimuove slash iniziali e finali per le parti successive
                    return Regex.Replace(part, "^/+|/+$", "");
                }
            })
            .Where(part => part.Length > 0)
        );
    }
    /// <summary>
    /// Check if a path on disk is safe, if not return false and block if autoblock is true
    /// </summary>
    /// <param name="c"></param>
    /// <param name="req"></param>
    /// <param name="res"></param>
    /// <returns></returns>
    
    public static bool SafeRequestOrBan(Configuration c, Request req, Response res)
    {
        if (!PathUtils.IsUnsafePath(req.Path)) return false;

        c.Log.Warning($"{req.Method} '{req.Path}' 200 (Requested unsafe path, ignoring request)");
        new Error(res, c, "", HttpCodes.NOT_FOUND).Throw();

        if (!c.IpAutoblock) return true;

        c.Log.Warning($"Autoblocking IP {req.ClientIp}");

        // Serialized, de-duplicated and bounded (see IpListStore): a flood of bad requests cannot grow the file forever.
        IpListStore.TryAdd("./banned_ips.txt", req.ClientIp);

        return true;
    }
}