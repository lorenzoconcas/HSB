// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HSB.Components;
using HSB.Constants;
using HSB.Utils;

namespace HSB.Auth;

/// <summary>
/// Specifies which authentication schemes are accepted by the endpoint.
/// </summary>
[Flags]
public enum AuthType
{
    None = 0,
    Bearer = 1,
    Basic = 2,
    ApiKey = 4,
    Custom = 8,
    All = Bearer | Basic | ApiKey | Custom
}

/// <summary>
/// Marks an endpoint as protected.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public class RequireAuthAttribute : Attribute
{
    /// <summary>
    /// Allowed authentication types.
    /// </summary>
    public AuthType AuthType { get; }

    /// <summary>
    /// Optional role list. Access is granted when the authenticated principal has at least one of these roles.
    /// </summary>
    public string[] Roles { get; set; } = [];

    public RequireAuthAttribute(AuthType authType = AuthType.Bearer)
    {
        AuthType = authType;
    }
}

/// <summary>
/// How <see cref="RequireAuthAttribute"/> checks the requests of a server (<see cref="Configuration.Authentication"/>).
/// </summary>
public sealed class AuthenticationSettings
{
    /// <summary>
    /// Authorization header name for Bearer and Basic schemes.
    /// </summary>
    public string AuthorizationHeaderName { get; set; } = "Authorization";

    /// <summary>
    /// API Key header name.
    /// </summary>
    public string ApiKeyHeaderName { get; set; } = "X-API-KEY";

    /// <summary>
    /// Bearer realm used inside WWW-Authenticate responses.
    /// </summary>
    public string BearerRealm { get; set; } = "HSB";

    /// <summary>
    /// Basic realm used inside WWW-Authenticate responses.
    /// </summary>
    public string BasicRealm { get; set; } = "HSB";

    /// <summary>
    /// Enables Bearer authentication.
    /// </summary>
    public bool EnableBearer { get; set; } = true;

    /// <summary>
    /// Enables Basic authentication.
    /// </summary>
    public bool EnableBasic { get; set; }

    /// <summary>
    /// Enables API Key authentication.
    /// </summary>
    public bool EnableApiKey { get; set; }

    /// <summary>
    /// Enables custom authentication callback.
    /// </summary>
    public bool EnableCustom { get; set; }

    /// <summary>
    /// Adds WWW-Authenticate challenge headers to unauthorized responses.
    /// </summary>
    public bool WriteAuthenticateHeader { get; set; } = true;

    internal static AuthenticationSettings FromJson(JsonElement json)
    {
        var result = new AuthenticationSettings();

        bool Has(string name, out JsonElement value) =>
            JsonUtils.Find(json, name, out value) && value.ValueKind != JsonValueKind.Null;

        if (Has(nameof(AuthorizationHeaderName), out var v)) result.AuthorizationHeaderName = v.GetString()!;
        if (Has(nameof(ApiKeyHeaderName), out v)) result.ApiKeyHeaderName = v.GetString()!;
        if (Has(nameof(BearerRealm), out v)) result.BearerRealm = v.GetString()!;
        if (Has(nameof(BasicRealm), out v)) result.BasicRealm = v.GetString()!;
        if (Has(nameof(EnableBearer), out v)) result.EnableBearer = v.GetBoolean();
        if (Has(nameof(EnableBasic), out v)) result.EnableBasic = v.GetBoolean();
        if (Has(nameof(EnableApiKey), out v)) result.EnableApiKey = v.GetBoolean();
        if (Has(nameof(EnableCustom), out v)) result.EnableCustom = v.GetBoolean();
        if (Has(nameof(WriteAuthenticateHeader), out v)) result.WriteAuthenticateHeader = v.GetBoolean();
        return result;
    }
}

/// <summary>
/// Stores authenticated user information.
/// </summary>
public class AuthContext
{
    public string? Username { get; set; }
    public string? Token { get; set; }
    public string? ApiKey { get; set; }
    public AuthType AuthType { get; set; }
    public List<string> Roles { get; set; } = [];

    /// <summary>When the bearer token stops being accepted; null when it does not expire, and for the other schemes.</summary>
    public DateTimeOffset? ExpiresAt { get; set; }

    public Dictionary<string, string> Claims { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public bool HasAnyRole(IEnumerable<string> roles)
    {
        var roleSet = Roles.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return roles.Any(role => roleSet.Contains(role));
    }

    internal AuthContext Clone()
    {
        return new AuthContext
        {
            Username = Username,
            Token = Token,
            ApiKey = ApiKey,
            AuthType = AuthType,
            Roles = [.. Roles],
            ExpiresAt = ExpiresAt,
            Claims = new Dictionary<string, string>(Claims, StringComparer.OrdinalIgnoreCase)
        };
    }
}

public static class AuthenticationRequestExtensions
{
    public const string AuthContextItemKey = "hsb.auth.context";

    public static void SetAuthContext(this Request request, AuthContext context)
    {
        request.SetItem(AuthContextItemKey, context);
    }

    public static bool TryGetAuthContext(this Request request, out AuthContext? context)
    {
        return request.TryGetItem(AuthContextItemKey, out context);
    }

    public static AuthContext? GetAuthContext(this Request request)
    {
        request.TryGetAuthContext(out var context);
        return context;
    }
}

/// <summary>
/// The identities a server accepts: tokens, API keys, users and custom validators (<see cref="Configuration.Credentials"/>).
/// </summary>
public sealed class AuthenticationManager
{
    private readonly ConcurrentDictionary<string, BearerToken> _validBearerTokens =
        new(StringComparer.Ordinal);
    private TimeSpan _bearerTokenLifetime = TimeSpan.FromHours(24);
    private long _nextPurgeTicks;
    private readonly ConcurrentDictionary<string, BasicCredential> _basicUsers =
        new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, AuthContext> _apiKeys =
        new(StringComparer.Ordinal);

    /// <summary>
    /// Optional custom validator returning a fully populated context.
    /// </summary>
    public Func<Request, AuthContext?>? CustomContextValidator { get; set; }

    /// <summary>
    /// Backward-compatible custom validator. Prefer <see cref="CustomContextValidator"/>.
    /// </summary>
    public Func<Request, bool>? CustomValidator { get; set; }

    /// <summary>
    /// How long a bearer token is accepted after it is registered, unless <c>AddBearerToken</c> was given its own
    /// <c>lifetime</c>: 24 hours by default, <see cref="Timeout.InfiniteTimeSpan"/> for tokens that never expire.
    /// </summary>
    public TimeSpan BearerTokenLifetime
    {
        get => _bearerTokenLifetime;
        set => _bearerTokenLifetime = ValidLifetime(value, nameof(value));
    }

    /// <summary>
    /// Registers a valid bearer token, accepted for <see cref="BearerTokenLifetime"/>.
    /// </summary>
    public void AddBearerToken(string token)
    {
        AddBearerToken(token, null, null);
    }

    /// <summary>
    /// Registers a valid bearer token with associated identity data.
    /// </summary>
    /// <param name="token">The token the client sends.</param>
    /// <param name="username">Who the token identifies.</param>
    /// <param name="roles">Roles checked by <c>[RequireAuth(Roles = [...])]</c>.</param>
    /// <param name="claims">Further data about the caller.</param>
    /// <param name="lifetime">
    /// How long this token is accepted from now; null follows <see cref="BearerTokenLifetime"/>,
    /// <see cref="Timeout.InfiniteTimeSpan"/> never expires. Registering the token again starts a new period.
    /// </param>
    public void AddBearerToken(string token, string? username, IEnumerable<string>? roles = null,
        IDictionary<string, string>? claims = null, TimeSpan? lifetime = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        if (lifetime is { } own)
        {
            ValidLifetime(own, nameof(lifetime));
        }

        PurgeExpiredTokens();
        _validBearerTokens[token] = new BearerToken(
            BuildContext(AuthType.Bearer, username, token, null, roles, claims), DateTimeOffset.UtcNow, lifetime);
    }

    public bool RemoveBearerToken(string token)
    {
        return _validBearerTokens.TryRemove(token, out _);
    }

    /// <summary>
    /// Registers a valid API key.
    /// </summary>
    public void AddApiKey(string apiKey)
    {
        AddApiKey(apiKey, null, null);
    }

    /// <summary>
    /// Registers a valid API key with associated identity data.
    /// </summary>
    public void AddApiKey(string apiKey, string? username, IEnumerable<string>? roles = null,
        IDictionary<string, string>? claims = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        _apiKeys[apiKey] = BuildContext(AuthType.ApiKey, username, null, apiKey, roles, claims);
    }

    public bool RemoveApiKey(string apiKey)
    {
        return _apiKeys.TryRemove(apiKey, out _);
    }

    /// <summary>
    /// Registers a valid username/password pair.
    /// </summary>
    public void AddBasicUser(string username, string password)
    {
        AddBasicUser(username, password, null, null);
    }

    /// <summary>
    /// Registers a valid username/password pair with associated roles and claims.
    /// </summary>
    public void AddBasicUser(string username, string password, IEnumerable<string>? roles,
        IDictionary<string, string>? claims = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(username);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);

        _basicUsers[username] = new BasicCredential(password, BuildContext(AuthType.Basic, username, null, null, roles, claims));
    }

    public bool RemoveBasicUser(string username)
    {
        return _basicUsers.TryRemove(username, out _);
    }

    /// <summary>
    /// Validates a bearer token.
    /// </summary>
    public bool ValidateBearer(string token)
    {
        return TryValidateBearer(token, out _);
    }

    /// <summary>
    /// Validates an API key.
    /// </summary>
    public bool ValidateApiKey(string apiKey)
    {
        return TryValidateApiKey(apiKey, out _);
    }

    /// <summary>
    /// Validates basic credentials.
    /// </summary>
    public bool ValidateBasic(string username, string password)
    {
        return TryValidateBasic(username, password, out _);
    }

    internal bool TryValidateBearer(string token, out AuthContext? context)
    {
        context = null;
        if (!_validBearerTokens.TryGetValue(token, out var stored))
        {
            return false;
        }

        var expiresAt = ExpiryOf(stored);
        if (expiresAt <= DateTimeOffset.UtcNow)
        {
            // only this registration: the same token may just have been registered again
            _validBearerTokens.TryRemove(KeyValuePair.Create(token, stored));
            return false;
        }

        context = stored.Context.Clone();
        context.ExpiresAt = expiresAt;
        return true;
    }

    private DateTimeOffset? ExpiryOf(BearerToken token)
    {
        var lifetime = token.Lifetime ?? BearerTokenLifetime;
        return lifetime == Timeout.InfiniteTimeSpan || lifetime >= DateTimeOffset.MaxValue - token.IssuedAt
            ? null
            : token.IssuedAt + lifetime;
    }

    /// <summary>Forgets expired tokens that were never presented again; at most once a minute.</summary>
    private void PurgeExpiredTokens()
    {
        var now = DateTimeOffset.UtcNow;
        var due = Interlocked.Read(ref _nextPurgeTicks);
        if (now.UtcTicks < due || Interlocked.CompareExchange(ref _nextPurgeTicks, now.UtcTicks + TimeSpan.TicksPerMinute, due) != due)
        {
            return;
        }

        foreach (var pair in _validBearerTokens)
        {
            if (ExpiryOf(pair.Value) <= now)
            {
                _validBearerTokens.TryRemove(pair);
            }
        }
    }

    private static TimeSpan ValidLifetime(TimeSpan lifetime, string parameter)
    {
        if (lifetime <= TimeSpan.Zero && lifetime != Timeout.InfiniteTimeSpan)
        {
            throw new ArgumentOutOfRangeException(parameter, lifetime, "A token lifetime is positive, or Timeout.InfiniteTimeSpan");
        }

        return lifetime;
    }

    internal bool TryValidateApiKey(string apiKey, out AuthContext? context)
    {
        if (_apiKeys.TryGetValue(apiKey, out var storedContext))
        {
            context = storedContext.Clone();
            return true;
        }

        context = null;
        return false;
    }

    internal bool TryValidateBasic(string username, string password, out AuthContext? context)
    {
        context = null;

        if (!_basicUsers.TryGetValue(username, out var credential))
        {
            // Spend the same time as for a wrong password so response timing does not reveal which user names exist.
            FixedTimeEquals(DummyPassword, password);
            return false;
        }

        if (!FixedTimeEquals(credential.Password, password))
        {
            return false;
        }

        context = credential.Context.Clone();
        return true;
    }

    private static AuthContext BuildContext(AuthType authType, string? username, string? token, string? apiKey,
        IEnumerable<string>? roles, IDictionary<string, string>? claims)
    {
        return new AuthContext
        {
            Username = username,
            Token = token,
            ApiKey = apiKey,
            AuthType = authType,
            Roles = roles?
                .Where(role => !string.IsNullOrWhiteSpace(role))
                .Select(role => role.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList() ?? [],
            Claims = claims != null
                ? new Dictionary<string, string>(claims, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        };
    }

    private const string DummyPassword = "hsb-unknown-user-placeholder";

    private static bool FixedTimeEquals(string left, string right)
    {
        var leftBytes = Encoding.UTF8.GetBytes(left);
        var rightBytes = Encoding.UTF8.GetBytes(right);

        if (leftBytes.Length != rightBytes.Length)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
    }

    private sealed record BasicCredential(string Password, AuthContext Context);

    private sealed record BearerToken(AuthContext Context, DateTimeOffset IssuedAt, TimeSpan? Lifetime);
}

/// <summary>
/// Enforces <see cref="RequireAuthAttribute"/> before a handler is called. A fixed step of the server: it cannot be switched off.
/// </summary>
internal static class Authenticator
{
    /// <summary>False when the request was refused; the answer has then been sent.</summary>
    public static bool Allows(Request request, Response response, MethodInfo handler)
    {
        var requireAuth = handler.GetCustomAttribute<RequireAuthAttribute>();
        if (requireAuth == null)
        {
            return true;
        }

        var settings = request.Configuration.Authentication;
        var manager = request.Configuration.Credentials;

        var authContext = Authenticate(request, requireAuth.AuthType, settings, manager);
        if (authContext == null)
        {
            WriteUnauthorizedResponse(response, requireAuth.AuthType, settings);
            return false;
        }

        if (requireAuth.Roles.Length > 0 && !authContext.HasAnyRole(requireAuth.Roles))
        {
            response.Json(new
            {
                error = "Forbidden",
                reason = "insufficient_role",
                requiredRoles = requireAuth.Roles
            }, HttpCodes.FORBIDDEN);
            return false;
        }

        request.SetAuthContext(authContext);
        return true;
    }

    private static AuthContext? Authenticate(Request request, AuthType allowedTypes, AuthenticationSettings settings,
        AuthenticationManager manager)
    {
        if (allowedTypes.HasFlag(AuthType.Bearer) &&
            settings.EnableBearer &&
            TryValidateBearer(request, manager, settings, out var bearerContext))
        {
            return bearerContext;
        }

        if (allowedTypes.HasFlag(AuthType.Basic) &&
            settings.EnableBasic &&
            TryValidateBasic(request, manager, settings, out var basicContext))
        {
            return basicContext;
        }

        if (allowedTypes.HasFlag(AuthType.ApiKey) &&
            settings.EnableApiKey &&
            TryValidateApiKey(request, manager, settings, out var apiKeyContext))
        {
            return apiKeyContext;
        }

        if (allowedTypes.HasFlag(AuthType.Custom) &&
            settings.EnableCustom &&
            TryValidateCustom(request, manager, out var customContext))
        {
            return customContext;
        }

        return null;
    }

    private static bool TryValidateBearer(Request request, AuthenticationManager manager, AuthenticationSettings settings,
        out AuthContext? authContext)
    {
        authContext = null;

        if (!request.Headers.TryGetValue(settings.AuthorizationHeaderName, out var value) ||
            string.IsNullOrWhiteSpace(value) ||
            !value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var token = value["Bearer ".Length..].Trim();
        if (string.IsNullOrWhiteSpace(token) || !manager.TryValidateBearer(token, out authContext))
        {
            return false;
        }

        authContext!.AuthType = AuthType.Bearer;
        authContext.Token = token;
        return true;
    }

    private static bool TryValidateBasic(Request request, AuthenticationManager manager, AuthenticationSettings settings,
        out AuthContext? authContext)
    {
        authContext = null;

        if (!request.Headers.TryGetValue(settings.AuthorizationHeaderName, out var value) ||
            string.IsNullOrWhiteSpace(value) ||
            !value.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var base64 = value["Basic ".Length..].Trim();
        if (string.IsNullOrWhiteSpace(base64))
        {
            return false;
        }

        try
        {
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(base64));
            var split = decoded.Split(':', 2);
            if (split.Length != 2)
            {
                return false;
            }

            if (!manager.TryValidateBasic(split[0], split[1], out authContext))
            {
                return false;
            }

            authContext!.AuthType = AuthType.Basic;
            authContext.Username ??= split[0];
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryValidateApiKey(Request request, AuthenticationManager manager, AuthenticationSettings settings,
        out AuthContext? authContext)
    {
        authContext = null;

        if (!request.Headers.TryGetValue(settings.ApiKeyHeaderName, out var apiKey) || string.IsNullOrWhiteSpace(apiKey))
        {
            return false;
        }

        if (!manager.TryValidateApiKey(apiKey.Trim(), out authContext))
        {
            return false;
        }

        authContext!.AuthType = AuthType.ApiKey;
        authContext.ApiKey = apiKey.Trim();
        return true;
    }

    private static bool TryValidateCustom(Request request, AuthenticationManager manager, out AuthContext? authContext)
    {
        authContext = manager.CustomContextValidator?.Invoke(request);
        if (authContext != null)
        {
            authContext.AuthType = AuthType.Custom;
            return true;
        }

        if (manager.CustomValidator?.Invoke(request) == true)
        {
            authContext = new AuthContext
            {
                AuthType = AuthType.Custom
            };
            return true;
        }

        return false;
    }

    private static void WriteUnauthorizedResponse(Response response, AuthType requiredAuthType,
        AuthenticationSettings settings)
    {
        if (settings.WriteAuthenticateHeader)
        {
            var challenges = BuildAuthenticateChallenges(requiredAuthType, settings);
            if (challenges.Count > 0)
            {
                response.SetHeader("WWW-Authenticate", string.Join(", ", challenges));
            }
        }

        response.Json(new
        {
            error = "Unauthorized"
        }, HttpCodes.UNAUTHORIZED);
    }

    private static List<string> BuildAuthenticateChallenges(AuthType requiredAuthType, AuthenticationSettings settings)
    {
        List<string> challenges = [];

        if (requiredAuthType.HasFlag(AuthType.Bearer) && settings.EnableBearer)
        {
            challenges.Add($"Bearer realm=\"{EscapeChallengeValue(settings.BearerRealm)}\"");
        }

        if (requiredAuthType.HasFlag(AuthType.Basic) && settings.EnableBasic)
        {
            challenges.Add($"Basic realm=\"{EscapeChallengeValue(settings.BasicRealm)}\", charset=\"UTF-8\"");
        }

        return challenges;
    }

    private static string EscapeChallengeValue(string value)
    {
        return value.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}
