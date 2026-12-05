// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace DocsBuilder;

internal sealed class Options
{
    public string SourceDir { get; private set; } = "";
    public string OutputDir { get; private set; } = "";
    public string ItalianSourceDir => SourceDir + "-it";
    public string SiteRoot { get; private set; } = "";
    public string SamplesDir { get; private set; } = "";
    public bool Check { get; private set; }
    public int? ServePort { get; private set; }

    public static Options Parse(string[] args)
    {
        var root = FindRepositoryRoot();
        var options = new Options
        {
            SiteRoot = Path.Combine(root, "docs"),
            SamplesDir = Path.Combine(root, "Tests", "HSB.Tests", "Samples"),
            SourceDir = Path.Combine(root, "docs-src", "developers"),
            OutputDir = Path.Combine(root, "docs", "developers")
        };

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--check": options.Check = true; break;
                case "--serve": options.ServePort = int.Parse(args[++i]); break;
                case "--src": options.SourceDir = Path.GetFullPath(args[++i]); break;
                case "--out": options.OutputDir = Path.GetFullPath(args[++i]); break;
                default: throw new ArgumentException($"Unknown argument {args[i]}");
            }
        }

        return options;
    }

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "HSB.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Run the tool from inside the HSB repository.");
    }
}
