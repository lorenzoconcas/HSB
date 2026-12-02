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
    private void ResolveSession()
    {
        if (cookies.TryGetValue("hsbst", out Cookie? cookie) &&
            SessionManager.GetInstance().TryGetValidSession(cookie.Value, out var existingSession) &&
            existingSession != null)
        {
            session = existingSession;
            return;
        }

        session = new Session()
        {
            ExpirationTime = DateTime.UtcNow.AddTicks((long)config.DefaultSessionExpirationTime).Ticks
        };

        if (!SessionManager.GetInstance().TryCreateSession(session, out var sessionToken))
        {
            // Session store is full: keep a transient session for this request only, no cookie is issued.
            config.Debug.WARNING("Session store is full, serving a transient session");
            return;
        }

        Cookie c = new()
        {
            Name = "hsbst",
            Value = sessionToken,
            Expires = DateTime.UtcNow.AddTicks((long)config.DefaultSessionExpirationTime),
            Path = "/",
            Priority = Cookie.CookiePriority.HIGH,
            HttpOnly = true,
            Secure = IsTls ? true : null,
            SameSitePolicy = Cookie.SameSite.Lax
        };

        if (SessionCookieSink != null)
        {
            SessionCookieSink(c.ToString());
        }
        else
        {
            responseCookies.Add(c);
        }
    }

    private void ValidateSecurityRules()
    {
        var validation = config.Security.Validation;
        if (!validation.Enabled)
        {
            return;
        }

        if (validation.MaxPathLength > 0 && Url.Length > validation.MaxPathLength)
        {
            MarkInvalidRequest("Request path too long", HttpCodes.URI_TOO_LONG);
            return;
        }

        if (validation.RequireHostHeaderForHttp11 &&
            Protocol == HttpProtocol.HTTP1_1 &&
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

        if (validation.RejectBackslashInPath && (rawTarget.Contains('\\') || Url.Contains('\\')))
        {
            MarkInvalidRequest("Invalid path", HttpCodes.BAD_REQUEST);
            return;
        }

        if (!validation.RejectEncodedPathTraversal)
        {
            return;
        }

        var decodedPath = SafeUrlDecode(Url);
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
