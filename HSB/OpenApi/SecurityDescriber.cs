// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Reflection;
using HSB.Auth;
using HSB.Constants;
using HSB.OpenApi.Models;

namespace HSB.OpenApi;

/// <summary>
/// Describes <see cref="RequireAuthAttribute"/>: the schemes the protected routes accept, which routes ask for them and the
/// answers they give to a caller that is refused.
/// </summary>
internal sealed class SecurityDescriber(AuthenticationSettings settings)
{
    /// <summary>The schemes used by at least one route of the document.</summary>
    public Dictionary<string, SecurityScheme> Schemes { get; } = [];

    public void Describe(Operation operation, MethodInfo handler)
    {
        var required = handler.GetCustomAttribute<RequireAuthAttribute>();
        if (required == null)
        {
            return;
        }

        var accepted = new List<string>();
        if (required.AuthType.HasFlag(AuthType.Bearer) && settings.EnableBearer)
        {
            accepted.Add(Use("bearer", () => ForAuthorizationHeader("bearer", "Bearer <token>")));
        }

        if (required.AuthType.HasFlag(AuthType.Basic) && settings.EnableBasic)
        {
            accepted.Add(Use("basic", () => ForAuthorizationHeader("basic", "Basic <base64 of user:password>")));
        }

        if (required.AuthType.HasFlag(AuthType.ApiKey) && settings.EnableApiKey)
        {
            accepted.Add(Use("apiKey", () => new SecurityScheme("apiKey") {In = "header", Name = settings.ApiKeyHeaderName}));
        }

        // any one of them is enough: one requirement each
        if (accepted.Count > 0)
        {
            operation.Security = accepted.Select(name => new Dictionary<string, List<string>> {[name] = []}).ToList();
        }

        var note = "Requires authentication.";
        if (required.AuthType.HasFlag(AuthType.Custom) && settings.EnableCustom)
        {
            note += " Also accepts the application's own credentials, which are not described here.";
        }

        if (required.Roles.Length > 0)
        {
            note += $" Allowed roles: {string.Join(", ", required.Roles)}.";
        }

        operation.Description = operation.Description.Length == 0 ? note : $"{operation.Description}\n\n{note}";

        operation.Responses ??= [];
        operation.Responses.TryAdd(HttpCodes.UNAUTHORIZED.ToString(), new Models.Response("Missing or wrong credentials"));
        if (required.Roles.Length > 0)
        {
            operation.Responses.TryAdd(HttpCodes.FORBIDDEN.ToString(), new Models.Response("The caller has none of the allowed roles"));
        }
    }

    private string Use(string name, Func<SecurityScheme> create)
    {
        if (!Schemes.ContainsKey(name))
        {
            Schemes[name] = create();
        }

        return name;
    }

    // OpenAPI's "http" schemes always travel in Authorization: with another header name the whole value is typed in
    private SecurityScheme ForAuthorizationHeader(string scheme, string format) =>
        settings.AuthorizationHeaderName.Equals("Authorization", StringComparison.OrdinalIgnoreCase)
            ? new SecurityScheme("http") {Scheme = scheme}
            : new SecurityScheme("apiKey")
            {
                In = "header",
                Name = settings.AuthorizationHeaderName,
                Description = $"The whole header value: {format}"
            };
}
