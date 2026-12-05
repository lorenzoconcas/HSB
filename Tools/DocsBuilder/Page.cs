// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace DocsBuilder;

internal sealed class Page
{
    public required string Slug { get; init; }          // "guides/routing" (no extension)
    public required string Title { get; init; }
    public required string Section { get; init; }
    public int Order { get; init; }
    public string Description { get; init; } = "";
    public required string Html { get; set; }           // the article body
    public string? SourcePath { get; init; }            // repository-relative markdown path, for "edit this page"
    public List<(int Level, string Id, string Text)> Headings { get; } = [];
    public string PlainText { get; set; } = "";

    public string Url => Slug + ".html";
    public int Depth => Slug.Count(c => c == '/');
    public string RootPrefix => string.Concat(Enumerable.Repeat("../", Depth));
}

internal static class FrontMatter
{
    public static (Dictionary<string, string> Fields, string Body) Parse(string text)
    {
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        text = text.Replace("\r\n", "\n");
        if (!text.StartsWith("---\n"))
        {
            return (fields, text);
        }

        var end = text.IndexOf("\n---\n", 4, StringComparison.Ordinal);
        if (end < 0)
        {
            return (fields, text);
        }

        foreach (var line in text[4..end].Split('\n'))
        {
            var colon = line.IndexOf(':');
            if (colon > 0)
            {
                fields[line[..colon].Trim()] = line[(colon + 1)..].Trim().Trim('"');
            }
        }

        return (fields, text[(end + 5)..]);
    }
}
