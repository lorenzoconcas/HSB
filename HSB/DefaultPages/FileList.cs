// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Net;
using System.Text;
using HSB.Constants;
using HSB.Utils;
using System.Runtime.InteropServices;
using HSB.Utils.HtmlUtils;

namespace HSB.DefaultPages;

/// <summary>
/// The development file server (<see cref="Configuration.ListFiles"/>), which behaves like <c>python -m http.server</c>:
/// files are served from the static folder (or the current directory), and a folder answers with its <c>index.html</c> or
/// <c>index.htm</c>, or with the list of what it contains when it has neither.
/// </summary>
internal class FileList(Request req, Response res, Configuration configuration)
{
    private static readonly string[] IndexFiles = ["index.html", "index.htm"];

    public void Get()
    {
        var root = configuration.StaticFolderPath != "" ? configuration.StaticFolderPath : Environment.CurrentDirectory;
        // Containment check: ".." segments, absolute paths ("//etc/passwd") and sibling folders are refused.
        if (!PathUtils.TryDecodeFilePath(req.Path, out var url) ||
            !PathUtils.TryResolveUnderRoot(root, NormalizeIfWindows(url), out var path))
        {
            NotFound("path outside the served folder");
            return;
        }

        if (File.Exists(path))
        {
            configuration.Log.Info($"{req.Method} '{url}' 200 (Static file)");
            res.SendFile(path);
            return;
        }

        if (!Directory.Exists(path))
        {
            NotFound("Resource not found");
            return;
        }

        // without the trailing slash the relative links of an index page would point one folder up
        if (!req.Path.EndsWith('/'))
        {
            var query = req.QueryString.Length == 0 ? "" : "?" + req.QueryString;
            configuration.Log.Info($"{req.Method} '{url}' 301");
            res.Redirect("/" + req.Path.TrimStart('/') + "/" + query, HttpCodes.MOVED_PERMANENTLY);
            return;
        }

        var index = IndexFiles.Select(name => Path.Combine(path, name)).FirstOrDefault(File.Exists);
        if (index != null)
        {
            configuration.Log.Info($"{req.Method} '{url}' 200 (Index file)");
            res.SendFile(index);
            return;
        }

        configuration.Log.Info($"{req.Method} '{url}' 200 (File list)");
        res.SendHtmlContent(Render(path, url));
    }

    private string Render(string folder, string url)
    {
        var rows = new StringBuilder();
        var current = req.Path.TrimEnd('/');
        if (current.Length > 0)
        {
            Row(rows, current[..(current.LastIndexOf('/') + 1)], "..");
        }

        var entries = new DirectoryInfo(folder).GetFileSystemInfos()
            .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            var slash = entry is DirectoryInfo ? "/" : "";
            Row(rows, $"{current}/{Uri.EscapeDataString(entry.Name)}{slash}", entry.Name + slash);
        }

        var title = $"Directory listing for {WebUtility.HtmlEncode(url)}";
        var builder = new PageBuilder(title);
        builder.AddCard(title, $"<div class=\"scrollable-list\">{rows}</div>", PageBuilder.GetFooterString(configuration));
        return builder.Render(PageBuilder.GetFaviconLink(configuration));
    }

    private static void Row(StringBuilder rows, string href, string name) =>
        rows.Append($"<div class='row'><a href='{WebUtility.HtmlEncode(href)}'>{WebUtility.HtmlEncode(name)}</a></div>");

    private void NotFound(string reason)
    {
        configuration.Log.Warning($"{req.Method} '{req.Path}' 404 ({reason})");
        new Error(res, configuration, "Page not found", HttpCodes.NOT_FOUND).Throw();
    }

    private static string NormalizeIfWindows(string url)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            url = url.Replace("/", "\\");
        }

        return url;
    }
}