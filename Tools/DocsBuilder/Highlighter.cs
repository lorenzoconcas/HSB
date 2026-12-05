// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace DocsBuilder;

/// <summary>A small build-time syntax highlighter: the generated pages need no JavaScript to show coloured code.</summary>
internal static partial class Highlighter
{
    private static readonly HashSet<string> CSharpKeywords = new(
    [
        "abstract", "as", "async", "await", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const",
        "continue", "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern", "false",
        "finally", "fixed", "float", "for", "foreach", "get", "goto", "if", "implicit", "in", "init", "int", "interface",
        "internal", "is", "lock", "long", "namespace", "new", "null", "object", "operator", "out", "override", "params",
        "private", "protected", "public", "readonly", "record", "ref", "required", "return", "sealed", "set", "short",
        "sizeof", "static", "string", "struct", "switch", "this", "throw", "true", "try", "typeof", "uint", "ulong",
        "unchecked", "unsafe", "ushort", "using", "var", "virtual", "void", "volatile", "while", "with", "yield", "partial"
    ]);

    private static readonly Regex CSharpToken = new(
        @"(?<c>//[^\n]*|/\*.*?\*/)|(?<s>\$?""""""[\s\S]*?""""""|\$?@?""(?:[^""\\\n]|\\.)*""|'(?:[^'\\\n]|\\.)')|(?<a>(?<=\[)[A-Z][A-Za-z0-9_.]*(?=[\](,]))|(?<n>\b\d[\d_]*(?:\.\d+)?[a-zA-Z]{0,2}\b)|(?<w>[A-Za-z_][A-Za-z0-9_]*)",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex JsonToken = new(
        @"(?<p>""(?:[^""\\\n]|\\.)*""(?=\s*:))|(?<s>""(?:[^""\\\n]|\\.)*"")|(?<n>-?\b\d+(?:\.\d+)?(?:[eE][+-]?\d+)?\b)|(?<k>\b(?:true|false|null)\b)",
        RegexOptions.Compiled);

    private static readonly Regex BashToken = new(
        @"(?<c>(?:^|(?<=\s))#[^\n]*)|(?<s>""(?:[^""\\\n]|\\.)*""|'[^'\n]*')|(?<k>\b(?:dotnet|git|curl|docker|cd|sudo|systemctl|npm)\b)|(?<p>(?<=\s)--?[A-Za-z][\w-]*)|(?<n>\$\{?\w+\}?)",
        RegexOptions.Compiled);

    private static readonly Regex HttpToken = new(
        @"(?<k>^(?:GET|POST|PUT|DELETE|PATCH|HEAD|OPTIONS|QUERY|TRACE|CONNECT)\b|^HTTP/\d(?:\.\d)?)|(?<p>^[A-Za-z][A-Za-z0-9-]*(?=:))|(?<n>\b\d{3}\b(?= [A-Z]))|(?<s>""(?:[^""\\\n]|\\.)*"")",
        RegexOptions.Multiline | RegexOptions.Compiled);

    private static readonly Regex XmlToken = new(
        @"(?<c><!--.*?-->)|(?<k></?[A-Za-z][\w:.-]*)|(?<p>\s[A-Za-z_:][\w:.-]*(?==))|(?<s>""[^""]*"")",
        RegexOptions.Singleline | RegexOptions.Compiled);

    public static string Apply(string html) => CodeBlock().Replace(html, m =>
    {
        var language = m.Groups["lang"].Success ? m.Groups["lang"].Value.ToLowerInvariant() : "";
        var code = WebUtility.HtmlDecode(m.Groups["code"].Value);
        var label = language switch
        {
            "csharp" or "cs" => "C#",
            "json" => "JSON",
            "bash" or "sh" or "shell" => "Shell",
            "http" => "HTTP",
            "xml" or "html" or "xaml" => "XML",
            "yaml" or "yml" => "YAML",
            "" or "text" or "txt" => "",
            _ => language
        };
        var body = language switch
        {
            "csharp" or "cs" => Tokenize(code, CSharpToken, CSharpClass),
            "json" => Tokenize(code, JsonToken, null),
            "bash" or "sh" or "shell" => Tokenize(code, BashToken, null),
            "http" => Tokenize(code, HttpToken, null),
            "xml" or "html" => Tokenize(code, XmlToken, null),
            _ => WebUtility.HtmlEncode(code)
        };
        var attribute = label.Length > 0 ? $" data-lang=\"{label}\"" : "";
        return $"<pre{attribute}><code>{body}</code></pre>";
    });

    private static string? CSharpClass(Match m)
    {
        if (!m.Groups["w"].Success) return null;
        var word = m.Groups["w"].Value;
        if (CSharpKeywords.Contains(word)) return "k";
        return char.IsUpper(word[0]) && word.Length > 1 && !word.All(c => char.IsUpper(c) || char.IsDigit(c)) ? "t" : null;
    }

    private static string Tokenize(string code, Regex regex, Func<Match, string?>? classify)
    {
        var sb = new StringBuilder();
        var last = 0;
        foreach (Match m in regex.Matches(code))
        {
            sb.Append(WebUtility.HtmlEncode(code[last..m.Index]));
            var css = classify?.Invoke(m) ?? FromGroups(m);
            var text = WebUtility.HtmlEncode(m.Value);
            sb.Append(css == null ? text : $"<span class=\"tok-{css}\">{text}</span>");
            last = m.Index + m.Length;
        }

        sb.Append(WebUtility.HtmlEncode(code[last..]));
        return sb.ToString();
    }

    private static string? FromGroups(Match m)
    {
        foreach (var name in new[] {"c", "s", "a", "n", "k", "p"})
        {
            if (m.Groups[name].Success) return name;
        }

        return null;
    }

    [GeneratedRegex(@"<pre><code(?: class=""language-(?<lang>[^""]+)"")?>(?<code>.*?)</code></pre>", RegexOptions.Singleline)]
    private static partial Regex CodeBlock();
}
