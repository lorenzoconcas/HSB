using DocsBuilder;

// Builds the developer documentation site:  docs-src/developers/*.md  +  the API reference (HSB.dll + HSB.xml)
//   ->  docs/developers/**/*.html   (served by GitHub Pages at https://lorenzoconcas.github.io/HSB/developers/)
//
//   dotnet run --project Tools/DocsBuilder                 build into docs/developers
//   dotnet run --project Tools/DocsBuilder -- --check      fail if docs/developers is out of date (used by CI)
//   dotnet run --project Tools/DocsBuilder -- --serve 8099 preview with the HSB server itself

var options = Options.Parse(args);
var site = new Site(options);
site.Load();

if (options.Check)
{
    var temp = Path.Combine(Path.GetTempPath(), "hsb-docs-check-" + Guid.NewGuid().ToString("N"));
    site.Write(temp);
    var brokenLinks = site.CheckLinks(temp);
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

    Console.WriteLine($"docs/developers is up to date ({site.Pages.Count} pages).");
    return 0;
}

site.Write(options.OutputDir);
Console.WriteLine($"Wrote {site.Pages.Count} pages to {options.OutputDir}");

var problems = site.CheckLinks(options.OutputDir);
foreach (var p in problems) Console.Error.WriteLine("BROKEN: " + p);
if (problems.Count > 0) return 2;

if (options.ServePort is { } port)
{
    Preview.Serve(options.OutputDir, port);
}

return 0;
