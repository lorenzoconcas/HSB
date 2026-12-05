// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace DocsBuilder;

internal sealed partial class Site(Options options, Language language)
{
    private static readonly string[] SectionOrder = ["Start here", "Guides", "Reference", "Recommendations", "API reference"];

    private readonly MarkdownPipeline pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .UseAlertBlocks()
        .UseAutoIdentifiers(Markdig.Extensions.AutoIdentifiers.AutoIdentifierOptions.GitHub)
        .Build();

    public List<Page> Pages { get; } = [];

    public Language Language { get; } = language;

    /// <summary>The same site in the other language, for the switch in the header.</summary>
    public Site? Other { get; set; }

    /// <summary>The library version shown in the page footer (read from the compiled assembly).</summary>
    public string Version { get; } =
        (typeof(HSB.Server).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .Cast<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion ?? "dev")
        .Split('+')[0];

    public void Load()
    {
        var english = Language == Language.English;
        var sourceDir = english ? options.SourceDir : options.ItalianSourceDir;
        foreach (var file in Directory.EnumerateFiles(sourceDir, "*.md", SearchOption.AllDirectories).Order())
        {
            var relative = Path.GetRelativePath(sourceDir, file).Replace('\\', '/');
            var (fields, body) = FrontMatter.Parse(File.ReadAllText(file));
            body = Samples.Expand(body, options.SamplesDir, relative);
            var slug = relative[..^3];
            var document = Markdown.Parse(body, pipeline);

            foreach (var link in document.Descendants<LinkInline>())
            {
                if (link.Url is { } url && !url.Contains("://") && MarkdownLink().IsMatch(url))
                {
                    link.Url = MarkdownLink().Replace(url, "$1.html$2");
                }
            }

            // raw HTML in the markdown (cards, hero blocks) links to .md files as well
            var html = Highlighter.Apply(RawMarkdownHref().Replace(Markdown.ToHtml(document, pipeline), "href=\"$1.html$2\""));
            foreach (var (from, to) in Language.Alerts)
            {
                html = html.Replace($"</svg>{from}</p>", $"</svg>{to}</p>");
            }

            var page = new Page
            {
                Slug = slug,
                Title = fields.GetValueOrDefault("title") ?? slug,
                Section = fields.GetValueOrDefault("section") ?? "Guides",
                Order = int.TryParse(fields.GetValueOrDefault("order"), out var order) ? order : 100,
                Description = fields.GetValueOrDefault("description") ?? "",
                Html = html,
                SourcePath = Language.SourceFolder + "/" + relative
            };
            CollectHeadings(page);
            Pages.Add(page);
        }

        Pages.Add(ConfigReference.Build(this));
        // the API reference comes from the XML documentation, which is in English: other languages link to it
        if (english) Pages.AddRange(ApiReference.Build(this));
        Pages.Sort((a, b) =>
        {
            var s = SectionIndex(a.Section).CompareTo(SectionIndex(b.Section));
            if (s != 0) return s;
            var o = a.Order.CompareTo(b.Order);
            return o != 0 ? o : string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase);
        });
    }

    public Page? Find(string slug) => Pages.FirstOrDefault(p => p.Slug == slug);

    public void CollectHeadings(Page page)
    {
        foreach (Match m in HeadingRegex().Matches(page.Html))
        {
            page.Headings.Add((int.Parse(m.Groups[1].Value), m.Groups[2].Value, StripTags(m.Groups[3].Value)));
        }

        page.PlainText = WebUtility.HtmlDecode(StripTags(Regex.Replace(page.Html, "<pre.*?</pre>", " ", RegexOptions.Singleline)));
    }

    private static int SectionIndex(string section)
    {
        var i = Array.IndexOf(SectionOrder, section);
        return i < 0 ? SectionOrder.Length : i;
    }

    public void Write(string outputDir)
    {
        if (Directory.Exists(outputDir)) Directory.Delete(outputDir, true);
        Directory.CreateDirectory(Path.Combine(outputDir, "assets"));

        File.WriteAllText(Path.Combine(outputDir, "assets", "docs.css"), Template.Css);
        File.WriteAllText(Path.Combine(outputDir, "assets", "docs.js"), Template.Script(Language));

        for (var i = 0; i < Pages.Count; i++)
        {
            var page = Pages[i];
            var target = Path.Combine(outputDir, page.Url.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var previous = i > 0 && Pages[i - 1].Section == page.Section ? Pages[i - 1] : null;
            var next = i + 1 < Pages.Count && Pages[i + 1].Section == page.Section ? Pages[i + 1] : null;
            File.WriteAllText(target, Template.Render(this, page, previous, next));
        }

        var index = Pages.Select(p => new
        {
            title = p.Title,
            section = p.Section,
            url = p.Url,
            headings = string.Join(" · ", p.Headings.Where(h => h.Level >= 2).Select(h => h.Text)),
            text = p.PlainText.Length > 4000 ? p.PlainText[..4000] : p.PlainText
        });
        File.WriteAllText(Path.Combine(outputDir, "assets", "search-index.json"),
            JsonSerializer.Serialize(index, new JsonSerializerOptions { WriteIndented = false }));
    }

    /// <summary>Internal links and anchors must resolve: a broken link in the docs is a bug.</summary>
    public List<string> CheckLinks(string outputDir)
    {
        var problems = new List<string>();
        var anchors = Pages.ToDictionary(p => p.Url, p => p.Headings.Select(h => h.Id).ToHashSet());

        foreach (var page in Pages)
        {
            foreach (Match m in HrefRegex().Matches(page.Html))
            {
                var href = WebUtility.HtmlDecode(m.Groups[1].Value);
                if (href.Contains("://") || href.StartsWith("mailto:") || href.StartsWith('#') && href.Length == 1) continue;

                var hash = href.IndexOf('#');
                var path = hash >= 0 ? href[..hash] : href;
                var fragment = hash >= 0 ? href[(hash + 1)..] : "";

                if (path.Length == 0)
                {
                    if (fragment.Length > 0 && !anchors[page.Url].Contains(fragment))
                        problems.Add($"{page.Url}: no heading #{fragment}");
                    continue;
                }

                var full = Path.GetFullPath(Path.Combine(outputDir, Path.GetDirectoryName(page.Url.Replace('/', Path.DirectorySeparatorChar)) ?? "", path));
                var rel = Path.GetRelativePath(outputDir, full).Replace('\\', '/');
                if (rel.StartsWith("..") ) { if (!File.Exists(full) && !Directory.Exists(full)) problems.Add($"{page.Url}: {href} leaves the site and does not exist"); continue; }
                if (!File.Exists(full)) { problems.Add($"{page.Url}: {href} does not exist"); continue; }
                if (fragment.Length > 0 && anchors.TryGetValue(rel, out var set) && !set.Contains(fragment))
                    problems.Add($"{page.Url}: {href} has no such heading");
            }
        }

        return problems;
    }

    public static string StripTags(string html) => TagRegex().Replace(html, "");

    [GeneratedRegex(@"href=""(?!\w+://)([^"":#]+)\.md(#[^""]*)?""")]
    private static partial Regex RawMarkdownHref();

    [GeneratedRegex(@"^(?!/)([^#?]+)\.md(#.*)?$")]
    private static partial Regex MarkdownLink();

    [GeneratedRegex(@"<h([1-6]) id=""([^""]+)""[^>]*>(.*?)</h\1>", RegexOptions.Singleline)]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"href=""([^""]*)""")]
    private static partial Regex HrefRegex();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex TagRegex();
}

internal static class SiteComparer
{
    public static List<string> Compare(string generated, string existing)
    {
        var differences = new List<string>();
        var a = Files(generated);
        var b = Directory.Exists(existing) ? Files(existing) : [];
        foreach (var f in a.Keys.Union(b.Keys).Order())
        {
            if (!a.ContainsKey(f)) differences.Add($"{f}: no longer generated");
            else if (!b.ContainsKey(f)) differences.Add($"{f}: missing");
            else if (a[f] != b[f]) differences.Add($"{f}: changed");
        }

        return differences;
    }

    private static Dictionary<string, string> Files(string root) =>
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(root, f).Replace('\\', '/'),
                f => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f))));
}

internal static class Preview
{
    public static void Serve(string directory, int port)
    {
        var config = new HSB.Configuration { Port = (ushort)port, StaticFolderPath = directory, HideBranding = true };
        config.OpenApi.Mode = HSB.OpenApi.Mode.Disabled;
        Console.WriteLine($"Previewing {directory} with HSB at http://localhost:{port}/index.html (Ctrl+C to stop)");
        new HSB.Server(config).Start();
    }
}
