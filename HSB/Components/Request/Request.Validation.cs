// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using HSB.Components;
using HSB.Constants;
using HSB.Utils;
using HttpMethod = HSB.Constants.HttpMethod;

namespace HSB;

// Request validation rules (host, path, traversal) and session resolution.
public partial class Request
{
    private const string SessionCookieName = "hsbst";

    private void ResolveSession()
    {
        var (token, existing) = FindSession();
        if (existing != null)
        {
            session = existing;
            sessionToken = token;
            return;
        }

        StartSession(new Session(DateTimeOffset.UtcNow + config.SessionLifetime));
    }

    /// <summary>The session this request has, resolved already or named by its cookie, without creating one.</summary>
    private (string? Token, Session? Session) FindSession()
    {
        if (session != null)
        {
            return (sessionToken, session);
        }

        return cookies.TryGetValue(SessionCookieName, out var cookie) &&
               config.Sessions.TryGetValidSession(cookie.Value, out var existing)
            ? (cookie.Value, existing)
            : (null, null);
    }

    private void StartSession(Session fresh)
    {
        session = fresh;
        sessionToken = null;

        if (!config.Sessions.TryCreateSession(fresh, out var token))
        {
            // Session store is full: keep a transient session for this request only, no cookie is issued.
            config.Log.Warning("Session store is full, serving a transient session");
            return;
        }

        sessionToken = token;
        SetSessionCookie(NewSessionCookie(token, fresh.ExpiresAt!.Value.UtcDateTime));
    }

    /// <summary>Makes the client delete the cookie it sent, or drops the one this response was about to give it.</summary>
    private void ForgetSessionCookie() =>
        SetSessionCookie(cookies.ContainsKey(SessionCookieName) ? NewSessionCookie("", DateTime.UnixEpoch) : null);

    private Cookie NewSessionCookie(string value, DateTime expires) => new()
    {
        Name = SessionCookieName,
        Value = value,
        Expires = expires,
        Path = "/",
        Priority = Cookie.CookiePriority.High,
        HttpOnly = true,
        Secure = IsTls ? true : null,
        SameSitePolicy = Cookie.SameSite.Lax
    };

    /// <summary>The response has at most one session cookie: this one replaces any set before; null removes it.</summary>
    private void SetSessionCookie(Cookie? cookie)
    {
        if (Reply != null)
        {
            Reply.ReplaceCookie(SessionCookieName, cookie?.ToString());
            return;
        }

        responseCookies.RemoveAll(c => c.Name == SessionCookieName);
        if (cookie != null)
        {
            responseCookies.Add(cookie);
        }
    }

    private void ValidateSecurityRules()
    {
        var validation = config.Security.Validation;
        if (!validation.Enabled)
        {
            return;
        }

        if (validation.MaxPathLength > 0 && Path.Length > validation.MaxPathLength)
        {
            MarkInvalidRequest("Request path too long", HttpCodes.URI_TOO_LONG);
            return;
        }

        if (validation.RequireHostHeaderForHttp11 &&
            Protocol == HttpProtocol.Http11 &&
            !headers.ContainsKey("Host"))
        {
            MarkInvalidRequest("Missing Host header", HttpCodes.BAD_REQUEST);
            return;
        }

        if (validation.AllowedHosts.Length > 0)
        {
            if (!headers.TryGetValue("Host", out var hostHeader) || !IsAllowedHost(hostHeader, validation.AllowedHosts))
            {
                MarkInvalidRequest("Host header not allowed", HttpCodes.FORBIDDEN);
                return;
            }
        }

        if (validation.RejectBackslashInPath && (rawTarget.Contains('\\') || Path.Contains('\\')))
        {
            MarkInvalidRequest("Invalid path", HttpCodes.BAD_REQUEST);
            return;
        }

        if (!validation.RejectEncodedPathTraversal)
        {
            return;
        }

        var decodedPath = SafeUrlDecode(Path);
        if (decodedPath.Contains("../", StringComparison.Ordinal) ||
            decodedPath.Contains("..\\", StringComparison.Ordinal) ||
            decodedPath.Equals("..", StringComparison.Ordinal))
        {
            MarkInvalidRequest("Unsafe path", HttpCodes.BAD_REQUEST);
        }
    }

    private static bool IsAllowedHost(string hostHeader, IReadOnlyCollection<string> allowedHosts)
    {
        if (string.IsNullOrWhiteSpace(hostHeader))
        {
            return false;
        }

        var normalizedHost = NormalizeHost(hostHeader);
        return allowedHosts.Any(allowed => string.Equals(NormalizeHost(allowed), normalizedHost,
            StringComparison.OrdinalIgnoreCase));
    }

    private static string NormalizeHost(string host)
    {
        host = host.Trim();
        if (host.StartsWith('['))
        {
            var endBracketIndex = host.IndexOf(']');
            if (endBracketIndex > 0)
            {
                return host[1..endBracketIndex];
            }
        }

        var colonIndex = host.LastIndexOf(':');
        if (colonIndex > 0 && host.IndexOf(':') == colonIndex)
        {
            return host[..colonIndex];
        }

        return host;
    }

    private static string SafeUrlDecode(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        try
        {
            return Uri.UnescapeDataString(value.Replace("+", " "));
        }
        catch
        {
            return value;
        }
    }
}
