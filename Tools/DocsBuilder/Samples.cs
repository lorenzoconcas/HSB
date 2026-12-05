// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text;
using System.Text.RegularExpressions;

namespace DocsBuilder;

/// <summary>
/// Code shown in the documentation lives in compiled files (<c>Tests/HSB.Tests/Samples</c>) and is pulled in by name:
/// a line <c>@sample name</c> in a markdown page becomes a fenced code block with the text between
/// <c>#region docs:name</c> and its <c>#endregion</c>. A sample that no longer compiles breaks the build, not the reader.
/// A line <c>@styles name</c> shows the samples <c>name-minimal</c> and <c>name-controller</c> as two versions of the same
/// code, between which the reader chooses once for the whole site.
/// </summary>
internal static partial class Samples
{
    private static Dictionary<string, string>? cache;

    public static string Expand(string markdown, string samplesDir, string pageName)
    {
        cache ??= Load(samplesDir);
        markdown = StylesLine().Replace(markdown, m =>
        {
            var name = m.Groups[1].Value;
            return "<div class=\"styles\">\n" +
                   $"<div class=\"style style-minimal\">\n\n@sample {name}-minimal\n\n</div>\n" +
                   $"<div class=\"style style-controller\">\n\n@sample {name}-controller\n\n</div>\n" +
                   "</div>";
        });

        return SampleLine().Replace(markdown, m =>
        {
            var name = m.Groups[1].Value;
            var language = m.Groups[2].Success ? m.Groups[2].Value : "csharp";
            if (!cache.TryGetValue(name, out var code))
            {
                throw new InvalidOperationException($"{pageName}: unknown sample '{name}' (add '#region docs:{name}' to a file in {samplesDir})");
            }

            return $"```{language}\n{code}\n```";
        });
    }

    private static Dictionary<string, string> Load(string directory)
    {
        var samples = new Dictionary<string, string>();
        if (!Directory.Exists(directory)) return samples;

        foreach (var file in Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories))
        {
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                var start = RegionStart().Match(lines[i]);
                if (!start.Success) continue;

                var name = start.Groups[1].Value;
                var body = new List<string>();
                var depth = 0;
                for (i++; i < lines.Length; i++)
                {
                    var trimmed = lines[i].TrimStart();
                    if (trimmed.StartsWith("#region")) depth++;
                    if (trimmed.StartsWith("#endregion"))
                    {
                        if (depth == 0) break;
                        depth--;
                    }

                    body.Add(lines[i]);
                }

                if (!samples.TryAdd(name, Dedent(body))) throw new InvalidOperationException($"Duplicate sample '{name}' in {file}");
            }
        }

        return samples;
    }

    private static string Dedent(List<string> lines)
    {
        while (lines.Count > 0 && lines[0].Trim().Length == 0) lines.RemoveAt(0);
        while (lines.Count > 0 && lines[^1].Trim().Length == 0) lines.RemoveAt(lines.Count - 1);
        var indent = lines.Where(l => l.Trim().Length > 0).Select(l => l.Length - l.TrimStart().Length).DefaultIfEmpty(0).Min();
        var sb = new StringBuilder();
        foreach (var line in lines) sb.Append(line.Length >= indent ? line[indent..] : line.TrimStart()).Append('\n');
        return sb.ToString().TrimEnd('\n');
    }

    [GeneratedRegex(@"^@styles ([\w-]+)[ \t]*\r?$", RegexOptions.Multiline)]
    private static partial Regex StylesLine();

    [GeneratedRegex(@"^@sample ([\w-]+)(?: (\w+))?\s*$", RegexOptions.Multiline)]
    private static partial Regex SampleLine();

    [GeneratedRegex(@"^\s*#region docs:([\w-]+)\s*$")]
    private static partial Regex RegionStart();
}
