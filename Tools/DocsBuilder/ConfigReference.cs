// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections;
using System.Net;
using System.Reflection;
using System.Text;
using HSB;
using HSB.Auth;
using HSB.OpenApi;

namespace DocsBuilder;

/// <summary>
/// The configuration reference is generated: every option, its type and its default value come from the code
/// (a new instance of each options class), the description from the XML documentation. It cannot go out of date.
/// </summary>
internal static class ConfigReference
{
    private sealed record Group(string Id, string Title, object Instance, Type Type, string Intro);

    public static Page Build(Site site)
    {
        var italian = site.Language == Language.Italian;
        string T(string english, string translation) => italian ? translation : english;
        var configuration = new Configuration();
        var groups = new List<Group>
        {
            new("general", "General", configuration, typeof(Configuration), T("Set on `Configuration`. Options marked \u2020 can only be set from the JSON configuration file.", "Si impostano su `Configuration`. Le opzioni segnate con \u2020 si possono impostare solo dal file di configurazione JSON.")),
            new("http", "Http", configuration.Http, typeof(HttpOptions), T("`config.Http`: limits, timeouts and persistent connections.", "`config.Http`: limiti, timeout e connessioni persistenti.")),
            new("upload", "Upload", configuration.Upload, typeof(UploadOptions), T("`config.Upload`: multipart/form-data uploads.", "`config.Upload`: upload multipart/form-data.")),
            new("security-headers", "Security.Headers", configuration.Security.Headers, typeof(ResponseSecurityHeadersOptions), T("`config.Security.Headers`: headers added to every response.", "`config.Security.Headers`: header aggiunti a ogni risposta.")),
            new("security-validation", "Security.Validation", configuration.Security.Validation, typeof(RequestValidationOptions), T("`config.Security.Validation`: checks on the request path, query, cookies and host.", "`config.Security.Validation`: controlli su percorso, query, cookie e host della richiesta.")),
            new("security-ratelimit", "Security.RateLimit", configuration.Security.RateLimit, typeof(RateLimitOptions), T("`config.Security.RateLimit`: per-client-IP throttling. Off by default.", "`config.Security.RateLimit`: limite di frequenza per IP del client. Disattivato di default.")),
            new("websocket", "WebSocketOptions", configuration.WebSockets, typeof(HSB.Components.WebSockets.WebSocketOptions), T("`config.WebSockets`: limits and origin policy of WebSocket connections.", "`config.WebSockets`: limiti e controllo dell'origine delle connessioni WebSocket.")),
            new("compression", "Compression", configuration.Compression, typeof(CompressionOptions), T("`config.Compression`: gzip and Brotli. Off by default.", "`config.Compression`: gzip e Brotli. Disattivata di default.")),
            new("ssl", "Ssl", configuration.Ssl, typeof(SslConfiguration), T("`config.Ssl`: HTTPS.", "`config.Ssl`: HTTPS.")),
            new("openapi", "OpenApiSettings", configuration.OpenApi, typeof(OpenApiSettings), T("`config.OpenApi`: the generated API description.", "`config.OpenApi`: la descrizione delle API generata.")),
            new("authentication", "Authentication", configuration.Authentication, typeof(AuthenticationSettings), T("`config.Authentication`: how `[RequireAuth]` checks requests.", "`config.Authentication`: come `[RequireAuth]` controlla le richieste.")),
        };

        var sb = new StringBuilder();
        sb.Append(T("<p class=\"lead\">Every option of HSB with its type and its default value. This page is generated from the code, so the defaults are always the ones of this version.</p>\n",
            "<p class=\"lead\">Tutte le opzioni di HSB con tipo e valore predefinito. La pagina è generata dal codice, quindi i valori sono sempre quelli di questa versione. Le descrizioni, prese dai commenti del codice, sono in inglese.</p>\n"));
        sb.Append(T("<p>Sizes are bytes, times are seconds unless the name says milliseconds. In a JSON file keys are case-insensitive and optional, see <a href=\"../guides/configuration.html\">Configuration</a>.</p>\n",
            "<p>Le dimensioni sono in byte e i tempi in secondi, salvo quando il nome dice millisecondi. In un file JSON le chiavi sono facoltative e non distinguono maiuscole e minuscole, vedi <a href=\"../guides/configuration.html\">Configurazione</a>.</p>\n"));

        foreach (var group in groups)
        {
            sb.Append($"<h2 id=\"{group.Id}\">{WebUtility.HtmlEncode(group.Title)}</h2>\n<p>{Markdown(group.Intro)}</p>\n");
            sb.Append(T("<table><thead><tr><th>Option</th><th>Type</th><th>Default</th><th>Description</th></tr></thead><tbody>\n",
                "<table><thead><tr><th>Opzione</th><th>Tipo</th><th>Predefinito</th><th>Descrizione</th></tr></thead><tbody>\n"));
            foreach (var row in Rows(group, italian))
            {
                sb.Append(row);
            }

            sb.Append("</tbody></table>\n");
        }

        var page = new Page
        {
            Slug = "reference/configuration",
            Title = T("Configuration reference", "Opzioni di configurazione"),
            Section = "Reference",
            Order = 10,
            Description = T("Every HSB option with its type and default value, generated from the code.", "Tutte le opzioni di HSB con tipo e valore predefinito, generate dal codice."),
            Html = sb.ToString()
        };
        site.CollectHeadings(page);
        return page;
    }

    private static IEnumerable<string> Rows(Group group, bool italian)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        var members = new List<(string Name, Type Type, object? Value, bool CodeSettable, string DocId)>();

        foreach (var p in group.Type.GetProperties(flags).Where(p => p.GetMethod != null && p.GetIndexParameters().Length == 0))
        {
            if (!IsSimple(p.PropertyType)) continue;
            if (p.SetMethod is not { IsPublic: true } && p.PropertyType.IsGenericType) continue;   // read-only collections are filled with methods, not set
            members.Add((p.Name, p.PropertyType, p.GetValue(group.Instance), p.SetMethod is { IsPublic: true }, "P:" + group.Type.FullName + "." + p.Name));
        }

        foreach (var f in group.Type.GetFields(flags).Where(f => !f.IsLiteral && !f.IsStatic))
        {
            if (!IsSimple(f.FieldType)) continue;
            members.Add((f.Name, f.FieldType, f.GetValue(group.Instance), !f.IsInitOnly, "F:" + group.Type.FullName + "." + f.Name));
        }

        foreach (var m in members.OrderBy(m => m.Name, StringComparer.Ordinal))
        {
            var description = ApiReference.SummaryText(m.DocId);
            var mark = m.CodeSettable ? "" : " \u2020";
            yield return $"<tr><td><code>{WebUtility.HtmlEncode(m.Name)}</code>{mark}</td><td><code>{WebUtility.HtmlEncode(TypeName(m.Type))}</code></td><td>{Format(m.Name, m.Type, m.Value, italian)}</td><td>{description}</td></tr>\n";
        }
    }

    private static bool IsSimple(Type t)
    {
        t = Nullable.GetUnderlyingType(t) ?? t;
        if (t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal)) return true;
        if (t.IsArray) return IsSimple(t.GetElementType()!);
        if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)) return IsSimple(t.GetGenericArguments()[0]);
        if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(Dictionary<,>)) return true;
        return false;
    }

    private static string TypeName(Type t)
    {
        t = Nullable.GetUnderlyingType(t) is { } inner ? inner : t;
        if (t == typeof(string)) return "string";
        if (t == typeof(bool)) return "bool";
        if (t == typeof(int)) return "int";
        if (t == typeof(long)) return "long";
        if (t == typeof(ushort)) return "ushort";
        if (t == typeof(ulong)) return "ulong";
        if (t == typeof(double)) return "double";
        if (t.IsArray) return TypeName(t.GetElementType()!) + "[]";
        if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)) return "List<" + TypeName(t.GetGenericArguments()[0]) + ">";
        if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(Dictionary<,>)) return "Dictionary<" + string.Join(", ", t.GetGenericArguments().Select(TypeName)) + ">";
        return t.Name;
    }

    private static string Format(string name, Type type, object? value, bool italian)
    {
        string text;
        switch (value)
        {
            case null:
                text = italian ? "nessuno" : "none";
                break;
            case string s:
                text = s.Length == 0 ? "\"\"" : "\"" + s + "\"";
                break;
            case bool b:
                text = b ? "true" : "false";
                break;
            case Enum e:
                text = e.ToString();
                break;
            case IDictionary d:
                text = d.Count == 0 ? (italian ? "vuoto" : "empty") : string.Join(", ", d.Keys.Cast<object>().Select(k => k + "=" + d[k]));
                break;
            case IEnumerable list:
                var items = list.Cast<object?>().Select(i => i?.ToString() ?? "").ToList();
                text = items.Count == 0 ? (italian ? "vuoto" : "empty") : items.Count > 6 ? $"{items.Count} {(italian ? "voci" : "entries")}" : string.Join(", ", items);
                break;
            case int or long or ushort or uint:
                var number = Convert.ToInt64(value);
                text = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (name.EndsWith("Bytes", StringComparison.Ordinal) || name is "RequestMaxSize")
                {
                    text += HumanBytes(number);
                }

                break;
            default:
                text = Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "";
                break;
        }

        return $"<code>{WebUtility.HtmlEncode(text)}</code>";
    }

    private static string HumanBytes(long bytes)
    {
        if (bytes < 1024) return "";
        string[] units = ["KB", "MB", "GB"];
        double value = bytes;
        var unit = -1;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return $" ({value:0.#} {units[unit]})";
    }

    private static string Markdown(string text) =>
        System.Text.RegularExpressions.Regex.Replace(WebUtility.HtmlEncode(text), "`([^`]+)`", "<code>$1</code>");
}
