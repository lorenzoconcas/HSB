// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Net;
using System.Reflection;
using System.Text;
using System.Xml.Linq;

namespace DocsBuilder;

/// <summary>Generates the API reference pages from the compiled HSB.dll and its XML documentation file.</summary>
internal static class ApiReference
{
    private const BindingFlags AllDeclared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    /// <summary>The XML documentation of the HSB assembly, by member id ("P:HSB.HttpOptions.MaxHeaders").</summary>
    public static Dictionary<string, XElement> Docs { get; } = LoadAssemblyDocs();

    private static Dictionary<string, XElement> LoadAssemblyDocs()
    {
        var xmlPath = Path.ChangeExtension(typeof(HSB.Server).Assembly.Location, ".xml");
        return File.Exists(xmlPath) ? LoadDocs(xmlPath) : new Dictionary<string, XElement>();
    }

    public static string SummaryText(string memberId)
    {
        return Docs.TryGetValue(memberId, out var doc) && doc.Element("summary") is { } summary ? Inline(summary) : "";
    }

    public static List<Page> Build(Site site)
    {
        var assembly = typeof(HSB.Server).Assembly;
        var docs = Docs;

        var types = assembly.GetExportedTypes()
            .Where(t => t.Namespace != null && t.Namespace.StartsWith("HSB") && !t.IsNested && t.GetCustomAttribute<System.Runtime.CompilerServices.CompilerGeneratedAttribute>() == null)
            .OrderBy(t => t.Namespace).ThenBy(t => t.Name)
            .ToList();

        var pages = new List<Page>();
        foreach (var type in types)
        {
            pages.Add(TypePage(type, docs, site));
        }

        pages.Add(IndexPage(types, docs, site));
        return pages;
    }

    // ---- index ------------------------------------------------------------------------------------

    private static Page IndexPage(List<Type> types, Dictionary<string, XElement> docs, Site site)
    {
        var sb = new StringBuilder();
        var documented = types.Count(t => docs.ContainsKey("T:" + XmlName(t)));
        sb.Append($"<p class=\"lead\">Every public type of the <code>HSB</code> assembly, generated from the compiled library and its XML documentation. " +
                  $"{documented} of {types.Count} types have a summary; the rest are listed by signature.</p>\n");

        foreach (var group in types.GroupBy(t => t.Namespace!))
        {
            sb.Append($"<h2 id=\"{Id(group.Key)}\">{E(group.Key)}</h2>\n<table><thead><tr><th>Type</th><th>Kind</th><th>Summary</th></tr></thead><tbody>\n");
            foreach (var t in group)
            {
                docs.TryGetValue("T:" + XmlName(t), out var doc);
                sb.Append($"<tr><td><a href=\"{PageName(t)}.html\"><code>{E(DisplayName(t))}</code></a></td><td>{Kind(t)}</td><td>{FirstSentence(doc)}</td></tr>\n");
            }

            sb.Append("</tbody></table>\n");
        }

        var page = new Page
        {
            Slug = "api/index",
            Title = "API reference",
            Section = "API reference",
            Order = 0,
            Description = "Reference of the public types of the HSB assembly.",
            Html = sb.ToString()
        };
        site.CollectHeadings(page);
        return page;
    }

    // ---- one type -----------------------------------------------------------------------------------

    private static Page TypePage(Type type, Dictionary<string, XElement> docs, Site site)
    {
        docs.TryGetValue("T:" + XmlName(type), out var doc);
        var sb = new StringBuilder();

        sb.Append($"<p><span class=\"badge\">{Kind(type)}</span> <code>{E(type.Namespace!)}</code> · assembly <code>HSB</code></p>\n");
        sb.Append($"<pre class=\"api-sig\"><code>{E(TypeSignature(type))}</code></pre>\n");
        AppendObsolete(sb, type);
        sb.Append(Summary(doc));
        sb.Append(Remarks(doc));

        var constructors = type.GetConstructors(AllDeclared).Where(Visible).ToList();
        var properties = type.GetProperties(AllDeclared).Where(p => (p.GetMethod != null && Visible(p.GetMethod)) || (p.SetMethod != null && Visible(p.SetMethod))).OrderBy(p => p.Name).ToList();
        var fields = type.GetFields(AllDeclared).Where(f => (f.IsPublic || f.IsFamily) && !f.IsSpecialName).OrderBy(f => f.Name).ToList();
        var methods = type.GetMethods(AllDeclared).Where(m => Visible(m) && !m.IsSpecialName).OrderBy(m => m.Name).ThenBy(m => m.GetParameters().Length).ToList();
        var events = type.GetEvents(AllDeclared).Where(e => e.AddMethod != null && Visible(e.AddMethod)).OrderBy(e => e.Name).ToList();

        if (type.IsEnum)
        {
            sb.Append("<h2 id=\"values\">Values</h2>\n<table><thead><tr><th>Name</th><th>Value</th><th>Description</th></tr></thead><tbody>\n");
            foreach (var f in type.GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                docs.TryGetValue("F:" + XmlName(type) + "." + f.Name, out var d);
                sb.Append($"<tr><td><code>{E(f.Name)}</code></td><td><code>{Convert.ToInt64(f.GetRawConstantValue())}</code></td><td>{Inline(d?.Element("summary"))}</td></tr>\n");
            }

            sb.Append("</tbody></table>\n");
        }

        Section(sb, "Constructors", "constructors", constructors.Select(c => Row("M:" + XmlName(type) + ".#ctor" + XmlParams(c), Signature(c, type), docs, c.GetParameters())));
        Section(sb, "Properties", "properties", properties.Select(p => Row("P:" + XmlName(type) + "." + p.Name + (p.GetIndexParameters().Length > 0 ? "(" + string.Join(",", p.GetIndexParameters().Select(i => XmlType(i.ParameterType))) + ")" : ""), Signature(p), docs, null)));
        Section(sb, "Fields", "fields", fields.Where(_ => !type.IsEnum).Select(f => Row("F:" + XmlName(type) + "." + f.Name, Signature(f), docs, null)));
        Section(sb, "Methods", "methods", methods.Select(m => Row("M:" + XmlName(type) + "." + m.Name + (m.IsGenericMethodDefinition ? "``" + m.GetGenericArguments().Length : "") + XmlParams(m), Signature(m, type), docs, m.GetParameters())));
        Section(sb, "Events", "events", events.Select(e => Row("E:" + XmlName(type) + "." + e.Name, "event " + DisplayName(e.EventHandlerType!) + " " + e.Name, docs, null)));

        var page = new Page
        {
            Slug = "api/" + PageName(type),
            Title = DisplayName(type),
            Section = "API reference",
            Order = 1,
            Description = FirstSentenceText(doc) is { Length: > 0 } text ? text : $"{Kind(type)} {type.FullName} of the HSB assembly.",
            Html = sb.ToString()
        };
        site.CollectHeadings(page);
        return page;
    }

    private static void Section(StringBuilder sb, string title, string id, IEnumerable<string> rows)
    {
        var list = rows.ToList();
        if (list.Count == 0) return;
        sb.Append($"<h2 id=\"{id}\">{title}</h2>\n<table><thead><tr><th>Member</th><th>Description</th></tr></thead><tbody>\n");
        foreach (var r in list) sb.Append(r);
        sb.Append("</tbody></table>\n");
    }

    private static string Row(string xmlId, string signature, Dictionary<string, XElement> docs, ParameterInfo[]? parameters)
    {
        docs.TryGetValue(xmlId, out var doc);
        var description = new StringBuilder();
        if (doc != null)
        {
            description.Append(Inline(doc.Element("summary")));
            if (parameters != null)
            {
                var items = doc.Elements("param").Select(p => $"<li><code>{E(p.Attribute("name")?.Value ?? "")}</code>: {Inline(p)}</li>").ToList();
                if (items.Count > 0) description.Append("<ul>" + string.Concat(items) + "</ul>");
            }

            if (doc.Element("returns") is { } returns && Inline(returns).Length > 0)
            {
                description.Append($"<p><b>Returns:</b> {Inline(returns)}</p>");
            }
        }

        return $"<tr><td><code>{E(signature)}</code></td><td>{description}</td></tr>\n";
    }

    private static void AppendObsolete(StringBuilder sb, MemberInfo member)
    {
        var obsolete = member.GetCustomAttribute<ObsoleteAttribute>();
        if (obsolete != null)
        {
            sb.Append($"<div class=\"markdown-alert markdown-alert-warning\"><p class=\"markdown-alert-title\">Obsolete</p><p>{E(obsolete.Message ?? "This type is obsolete.")}</p></div>\n");
        }
    }

    // ---- reflection helpers -------------------------------------------------------------------------

    private static bool Visible(MethodBase m) => m.IsPublic || m.IsFamily || m.IsFamilyOrAssembly;

    private static string Kind(Type t) =>
        t.IsEnum ? "enum" : t.IsInterface ? "interface" : t.IsValueType ? "struct" :
        typeof(Delegate).IsAssignableFrom(t) ? "delegate" :
        t.IsAbstract && t.IsSealed ? "static class" : t.IsAbstract ? "abstract class" : t.IsSealed ? "sealed class" : "class";

    private static string PageName(Type t) => (t.Namespace + "." + t.Name).Replace('`', '-');

    private static string TypeSignature(Type t)
    {
        var sb = new StringBuilder("public ");
        if (t.IsEnum) sb.Append("enum ");
        else if (t.IsInterface) sb.Append("interface ");
        else if (t.IsValueType) sb.Append("struct ");
        else
        {
            if (t.IsAbstract && t.IsSealed) sb.Append("static ");
            else if (t.IsAbstract) sb.Append("abstract ");
            else if (t.IsSealed) sb.Append("sealed ");
            sb.Append("class ");
        }

        sb.Append(DisplayName(t));
        var bases = new List<string>();
        if (t.BaseType != null && t.BaseType != typeof(object) && t.BaseType != typeof(ValueType) && t.BaseType != typeof(Enum))
            bases.Add(DisplayName(t.BaseType));
        bases.AddRange(t.GetInterfaces().Where(i => !t.GetInterfaces().Any(o => o != i && o.GetInterfaces().Contains(i))).Where(i => i.IsPublic).Select(i => DisplayName(i)));
        if (bases.Count > 0) sb.Append(" : ").Append(string.Join(", ", bases));
        return sb.ToString();
    }

    private static string Signature(MethodBase m, Type declaring)
    {
        var modifiers = (m.IsStatic ? "static " : "") + (m.IsAbstract ? "abstract " : m.IsVirtual && !m.IsFinal && !declaring.IsInterface ? "virtual " : "");
        var visibility = m.IsPublic ? "" : "protected ";
        var parameters = string.Join(", ", m.GetParameters().Select(ParameterText));
        if (m is ConstructorInfo) return $"{visibility}{DisplayName(declaring, false)}({parameters})";
        var info = (MethodInfo) m;
        var generics = info.IsGenericMethodDefinition ? "<" + string.Join(", ", info.GetGenericArguments().Select(a => a.Name)) + ">" : "";
        return $"{visibility}{modifiers}{DisplayName(info.ReturnType)} {m.Name}{generics}({parameters})";
    }

    private static string Signature(PropertyInfo p)
    {
        var get = p.GetMethod is { } g && Visible(g) ? "get; " : "";
        var set = p.SetMethod is { } s && Visible(s) ? (s.ReturnParameter.GetRequiredCustomModifiers().Any(t => t.Name == "IsExternalInit") ? "init; " : "set; ") : "";
        var isStatic = (p.GetMethod ?? p.SetMethod)!.IsStatic ? "static " : "";
        var index = p.GetIndexParameters();
        var name = index.Length > 0 ? $"this[{string.Join(", ", index.Select(ParameterText))}]" : p.Name;
        return $"{isStatic}{DisplayName(p.PropertyType)} {name} {{ {get}{set}}}";
    }

    private static string Signature(FieldInfo f) =>
        (f.IsStatic ? f.IsLiteral ? "const " : "static " : "") + (f.IsInitOnly ? "readonly " : "") + $"{DisplayName(f.FieldType)} {f.Name}";

    private static string ParameterText(ParameterInfo p)
    {
        var prefix = p.IsOut ? "out " : p.ParameterType.IsByRef ? (p.IsIn ? "in " : "ref ") : p.GetCustomAttribute<ParamArrayAttribute>() != null ? "params " : "";
        var type = p.ParameterType.IsByRef ? p.ParameterType.GetElementType()! : p.ParameterType;
        var text = $"{prefix}{DisplayName(type)} {p.Name}";
        if (p.HasDefaultValue) text += " = " + DefaultText(p.DefaultValue);
        return text;
    }

    private static string DefaultText(object? value) => value switch
    {
        null => "null",
        string s => "\"" + s + "\"",
        bool b => b ? "true" : "false",
        _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "default"
    };

    private static readonly Dictionary<Type, string> Keywords = new()
    {
        [typeof(void)] = "void", [typeof(int)] = "int", [typeof(long)] = "long", [typeof(short)] = "short", [typeof(byte)] = "byte",
        [typeof(bool)] = "bool", [typeof(string)] = "string", [typeof(object)] = "object", [typeof(double)] = "double",
        [typeof(float)] = "float", [typeof(char)] = "char", [typeof(uint)] = "uint", [typeof(ulong)] = "ulong",
        [typeof(ushort)] = "ushort", [typeof(decimal)] = "decimal", [typeof(sbyte)] = "sbyte"
    };

    private static string DisplayName(Type t, bool withGenerics = true)
    {
        if (Keywords.TryGetValue(t, out var keyword)) return keyword;
        if (t.IsByRef) return DisplayName(t.GetElementType()!);
        if (t.IsArray) return DisplayName(t.GetElementType()!) + "[]";
        if (t.IsGenericParameter) return t.Name;
        if (Nullable.GetUnderlyingType(t) is { } inner) return DisplayName(inner) + "?";
        if (!t.IsGenericType) return t.Name;
        var name = t.Name[..t.Name.IndexOf('`')];
        if (!withGenerics) return name;
        return name + "<" + string.Join(", ", t.GetGenericArguments().Select(a => DisplayName(a))) + ">";
    }

    // ---- XML documentation ids ---------------------------------------------------------------------------

    private static string XmlName(Type t) => (t.FullName ?? t.Name).Replace('+', '.');

    private static string XmlType(Type t)
    {
        if (t.IsByRef) return XmlType(t.GetElementType()!) + "@";
        if (t.IsArray) return XmlType(t.GetElementType()!) + "[]";
        if (t.IsGenericMethodParameter) return "``" + t.GenericParameterPosition;
        if (t.IsGenericTypeParameter) return "`" + t.GenericParameterPosition;
        if (t.IsGenericType)
        {
            var name = (t.GetGenericTypeDefinition().FullName ?? t.Name).Replace('+', '.');
            name = name[..name.IndexOf('`')];
            return name + "{" + string.Join(",", t.GetGenericArguments().Select(XmlType)) + "}";
        }

        return (t.FullName ?? t.Name).Replace('+', '.');
    }

    private static string XmlParams(MethodBase m)
    {
        var parameters = m.GetParameters();
        return parameters.Length == 0 ? "" : "(" + string.Join(",", parameters.Select(p => XmlType(p.ParameterType))) + ")";
    }

    private static Dictionary<string, XElement> LoadDocs(string path)
    {
        var doc = XDocument.Load(path);
        var result = new Dictionary<string, XElement>();
        foreach (var member in doc.Descendants("member"))
        {
            if (member.Attribute("name")?.Value is { } name) result[name] = member;
        }

        return result;
    }

    // ---- XML -> HTML ----------------------------------------------------------------------------------------

    private static string Summary(XElement? doc) => doc?.Element("summary") is { } s && Inline(s).Length > 0 ? $"<p class=\"lead\">{Inline(s)}</p>\n" : "";

    private static string Remarks(XElement? doc) => doc?.Element("remarks") is { } r && Inline(r).Length > 0 ? $"<p>{Inline(r)}</p>\n" : "";

    private static string FirstSentence(XElement? doc)
    {
        var text = FirstSentenceText(doc);
        return text.Length == 0 ? "" : E(text);
    }

    private static string FirstSentenceText(XElement? doc)
    {
        if (doc?.Element("summary") == null) return "";
        var text = System.Text.RegularExpressions.Regex.Replace(Site.StripTags(Inline(doc.Element("summary"))), @"\s+", " ").Trim();
        text = WebUtility.HtmlDecode(text);
        var dot = text.IndexOf(". ", StringComparison.Ordinal);
        return dot > 0 ? text[..(dot + 1)] : text;
    }

    private static string Inline(XElement? element)
    {
        if (element == null) return "";
        var sb = new StringBuilder();
        foreach (var node in element.Nodes())
        {
            switch (node)
            {
                case XText text:
                    sb.Append(E(System.Text.RegularExpressions.Regex.Replace(text.Value, @"\s+", " ")));
                    break;
                case XElement e:
                    switch (e.Name.LocalName)
                    {
                        case "see" or "seealso":
                            var cref = e.Attribute("cref")?.Value ?? e.Attribute("langword")?.Value ?? "";
                            sb.Append($"<code>{E(CrefName(cref))}</code>");
                            break;
                        case "paramref" or "typeparamref":
                            sb.Append($"<code>{E(e.Attribute("name")?.Value ?? "")}</code>");
                            break;
                        case "c" or "code":
                            sb.Append($"<code>{E(e.Value.Trim())}</code>");
                            break;
                        case "para":
                            sb.Append("<br>").Append(Inline(e));
                            break;
                        default:
                            sb.Append(Inline(e));
                            break;
                    }

                    break;
            }
        }

        return sb.ToString().Trim();
    }

    private static string CrefName(string cref)
    {
        var name = cref.Contains(':') ? cref[(cref.IndexOf(':') + 1)..] : cref;
        var paren = name.IndexOf('(');
        if (paren > 0) name = name[..paren];
        return name.Split('.').LastOrDefault() ?? name;
    }

    private static string E(string s) => WebUtility.HtmlEncode(s);

    private static string Id(string s) => s.ToLowerInvariant().Replace('.', '-');
}
