using System.Collections;
using System.Net;
using System.Reflection;
using System.Text;
using HSB;
using HSB.Modules;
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
        var configuration = new Configuration();
        var groups = new List<Group>
        {
            new("general", "General", configuration, typeof(Configuration), "Set on `Configuration`. Options marked \u2020 can only be set from the JSON configuration file."),
            new("http", "Http", configuration.Http, typeof(HttpOptions), "`config.Http`: limits, timeouts and persistent connections."),
            new("upload", "Upload", configuration.Upload, typeof(UploadOptions), "`config.Upload`: multipart/form-data uploads."),
            new("security-headers", "Security.Headers", configuration.Security.Headers, typeof(ResponseSecurityHeadersOptions), "`config.Security.Headers`: headers added to every response."),
            new("security-validation", "Security.Validation", configuration.Security.Validation, typeof(RequestValidationOptions), "`config.Security.Validation`: checks on the request path, query, cookies and host."),
            new("security-ratelimit", "Security.RateLimit", configuration.Security.RateLimit, typeof(RateLimitOptions), "`config.Security.RateLimit`: per-client-IP throttling. Off by default."),
            new("websocket", "WebSocketOptions", configuration.WebSocketOptions, typeof(HSB.Components.WebSockets.WebSocketOptions), "`config.WebSocketOptions`: limits and origin policy of WebSocket connections."),
            new("compression", "Compression", configuration.Compression, typeof(CompressionOptions), "`config.Compression`: gzip and Brotli. Off by default."),
            new("ssl", "SslSettings", configuration.SslSettings, typeof(SslConfiguration), "`config.SslSettings`: HTTPS."),
            new("openapi", "OpenApiSettings", configuration.OpenApiSettings, typeof(OpenApiSettings), "`config.OpenApiSettings`: the generated API description."),
            new("authentication", "Authentication", AuthenticationSettings.Instance, typeof(AuthenticationSettings), "`AuthenticationSettings.Instance`: process-wide settings of `[RequireAuth]`."),
        };

        var sb = new StringBuilder();
        sb.Append("<p class=\"lead\">Every option of HSB with its type and its default value. This page is generated from the code, so the defaults are always the ones of this version.</p>\n");
        sb.Append("<p>Sizes are bytes, times are seconds unless the name says milliseconds. In a JSON file keys are case-insensitive and optional, see <a href=\"../guides/configuration.html\">Configuration</a>.</p>\n");

        foreach (var group in groups)
        {
            sb.Append($"<h2 id=\"{group.Id}\">{WebUtility.HtmlEncode(group.Title)}</h2>\n<p>{Markdown(group.Intro)}</p>\n");
            sb.Append("<table><thead><tr><th>Option</th><th>Type</th><th>Default</th><th>Description</th></tr></thead><tbody>\n");
            foreach (var row in Rows(group))
            {
                sb.Append(row);
            }

            sb.Append("</tbody></table>\n");
        }

        var page = new Page
        {
            Slug = "reference/configuration",
            Title = "Configuration reference",
            Section = "Reference",
            Order = 10,
            Description = "Every HSB option with its type and default value, generated from the code.",
            Html = sb.ToString()
        };
        site.CollectHeadings(page);
        return page;
    }

    private static IEnumerable<string> Rows(Group group)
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
            yield return $"<tr><td><code>{WebUtility.HtmlEncode(m.Name)}</code>{mark}</td><td><code>{WebUtility.HtmlEncode(TypeName(m.Type))}</code></td><td>{Format(m.Name, m.Type, m.Value)}</td><td>{description}</td></tr>\n";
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

    private static string Format(string name, Type type, object? value)
    {
        string text;
        switch (value)
        {
            case null:
                text = "none";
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
                text = d.Count == 0 ? "empty" : string.Join(", ", d.Keys.Cast<object>().Select(k => k + "=" + d[k]));
                break;
            case IEnumerable list:
                var items = list.Cast<object?>().Select(i => i?.ToString() ?? "").ToList();
                text = items.Count == 0 ? "empty" : items.Count > 6 ? $"{items.Count} entries" : string.Join(", ", items);
                break;
            case ulong ticks when name == "DefaultSessionExpirationTime":
                text = TimeSpan.FromTicks((long) ticks).ToString("c") + " (" + ticks + " ticks)";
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
