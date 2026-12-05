// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using DocsBuilder;

// Builds the developer documentation site:  docs-src/developers/*.md  +  the API reference (HSB.dll + HSB.xml)
//   ->  docs/developers/**/*.html   (served by GitHub Pages at https://lorenzoconcas.github.io/HSB/developers/)
//       docs-src/developers-it/*.md -> docs/developers/it, the same pages in Italian
//
//   dotnet run --project Tools/DocsBuilder                 build into docs/developers
//   dotnet run --project Tools/DocsBuilder -- --check      fail if docs/developers is out of date (used by CI)
//   dotnet run --project Tools/DocsBuilder -- --serve 8099 preview with the HSB server itself

var options = Options.Parse(args);
var site = new Site(options, Language.English);
var italian = new Site(options, Language.Italian) { Other = site };
site.Other = italian;
site.Load();
italian.Load();

// English first: writing it empties the output folder, in which the other languages have their own
void WriteAll(string directory)
{
    site.Write(directory);
    italian.Write(Path.Combine(directory, "it"));
}

List<string> BrokenLinks(string directory) =>
    [.. site.CheckLinks(directory), .. italian.CheckLinks(Path.Combine(directory, "it")).Select(p => "it/" + p)];

if (options.Check)
{
    var temp = Path.Combine(Path.GetTempPath(), "hsb-docs-check-" + Guid.NewGuid().ToString("N"));
    WriteAll(temp);
    var brokenLinks = BrokenLinks(temp);
    foreach (var p in brokenLinks) Console.Error.WriteLine("BROKEN: " + p);
    var differences = SiteComparer.Compare(temp, options.OutputDir);
    Directory.Delete(temp, true);
    if (brokenLinks.Count > 0) return 2;

    if (differences.Count > 0)
    {
        Console.Error.WriteLine("docs/developers is out of date. Run: dotnet run --project Tools/DocsBuilder");
        foreach (var d in differences.Take(20)) Console.Error.WriteLine("  " + d);
        return 1;
    }

    Console.WriteLine($"docs/developers is up to date ({site.Pages.Count} pages, {italian.Pages.Count} in Italian).");
    return 0;
}

WriteAll(options.OutputDir);
Console.WriteLine($"Wrote {site.Pages.Count} pages and {italian.Pages.Count} in Italian to {options.OutputDir}");

var problems = BrokenLinks(options.OutputDir);
foreach (var p in problems) Console.Error.WriteLine("BROKEN: " + p);
if (problems.Count > 0) return 2;

if (options.ServePort is { } port)
{
    Preview.Serve(options.OutputDir, port);
}

return 0;
