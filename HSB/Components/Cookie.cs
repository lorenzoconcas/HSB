// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


namespace HSB;

/// <summary>
/// A cookie, either received from the client (<see cref="Request.Cookies"/> gives name and value) or built to be
/// sent: <c>res.AddCookie(new Cookie("theme", "dark") { HttpOnly = true }.ToString())</c>.
/// </summary>
public class Cookie
{
    public enum CookiePriority { Low, Medium, High };
    public enum SameSite { Lax, Strict, None };

    public string Name { get; set; }
    public string Value { get; set; }

    /// <summary>When the cookie expires (sent as <c>Expires</c>); null makes it a session cookie.</summary>
    public DateTime? Expires { get; set; }

    public string? Path { get; set; }
    public CookiePriority? Priority { get; set; }

    /// <summary>Only send the cookie over HTTPS.</summary>
    public bool? Secure { get; set; }

    /// <summary>Hide the cookie from JavaScript.</summary>
    public bool? HttpOnly { get; set; }

    public SameSite? SameSitePolicy { get; set; }

    public Cookie()
    {
        Name = "";
        Value = "";
    }

    public Cookie(string name, string value)
    {
        Name = name;
        Value = value;
    }

    public Cookie(string name, string value, DateTime? expires, string? path, CookiePriority? priority)
    {
        Name = name;
        Value = value;
        Expires = expires;
        Path = path;
        Priority = priority;
    }

    /// <summary>Parses <c>name=value</c> as found in a Cookie request header.</summary>
    public Cookie(string cookieContent)
    {
        // Only the first "=" separates name and value: base64 values end in "=" signs of their own.
        var separator = cookieContent.IndexOf('=');
        Name = separator < 0 ? cookieContent : cookieContent[..separator];
        Value = separator < 0 ? "" : cookieContent[(separator + 1)..];
    }

    /// <summary>The <c>Set-Cookie</c> header value. Names and values that could add attributes or lines are refused.</summary>
    public override string ToString()
    {
        if (Name == "" && Value == "")
        {
            throw new InvalidOperationException("A cookie needs a name and a value");
        }

        if (Name.Length == 0 || Name.Any(c => c <= ' ' || c == 0x7F || c is ';' or '=' or ',' or '"'))
        {
            throw new ArgumentException($"'{Name}' is not a valid cookie name", nameof(Name));
        }

        if (Value.Any(c => c < ' ' || c == 0x7F || c == ';'))
        {
            throw new ArgumentException("A cookie value cannot contain control characters or ';' (encode it, for example with Uri.EscapeDataString)", nameof(Value));
        }

        string cookie = $"{Name}={Value}";

        if (Expires.HasValue)
        {
            cookie += "; Expires=" + Expires.Value.ToUniversalTime()
                .ToString("ddd, dd MMM yyyy HH:mm:ss 'GMT'", System.Globalization.CultureInfo.InvariantCulture);
        }

        if (Path != null)
            cookie += $"; Path={Path}";

        if (Priority.HasValue)
            cookie += $"; Priority={PriorityToString(Priority.Value)}";

        if (Secure == true)
            cookie += "; Secure";

        if (HttpOnly == true)
            cookie += "; HttpOnly";

        if (SameSitePolicy.HasValue)
            cookie += $"; SameSite={SameSiteToString(SameSitePolicy.Value)}";

        return cookie;
    }

    private static string PriorityToString(CookiePriority priority) => priority switch
    {
        CookiePriority.Low => "Low",
        CookiePriority.Medium => "Medium",
        CookiePriority.High => "High",
        _ => throw new NotImplementedException()
    };

    private static string SameSiteToString(SameSite sameSite) => sameSite switch
    {
        SameSite.Lax => "Lax",
        SameSite.Strict => "Strict",
        SameSite.None => "None",
        _ => throw new NotImplementedException(),
    };
}
