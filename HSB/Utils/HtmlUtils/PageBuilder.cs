// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Reflection;
using System.Xml;

namespace HSB.Utils.HtmlUtils;

internal class PageBuilder(string title)
{
    private const string BaseStyleResourceName = "common.css";

    private readonly string style = ResourceUtils.LoadResource<string>(BaseStyleResourceName, "HSB.Resources") ?? "";
    private string body = "";

    private string Title = title;


    //starts loading resources


    private static string InsertValue(string html, string key, string value)
    {
        return html.Replace($"#{{{key}}}", value);
    }

    private static string InsertValues(string html, Dictionary<string, string> keyValues)
    {
        return keyValues.Aggregate(html, (current, keyValue) => current.Replace(keyValue.Key, keyValue.Value));
    }


    public void AddCard(string title, string content, string footer)
    {
        body += $"""
                 <div class="card">
                     <div class="header">
                         <div class="title">{title}</div>

                     </div>

                     <div class="content">
                         {content}
                     </div>

                     <div class="footer">
                         {footer}
                     </div>
                 </div>
                 """;
    }

    public static string GetScrollableList<T>(List<T> items, Delegate? dateModifier = null)
    {
        var content = "";
        if (dateModifier != null)
        {
            content = dateModifier?.DynamicInvoke(items) as string;
        }
        else
        {
            items.ForEach(t => content += $"<span>{t?.ToString()}</span>");
        }

        return $"""
                <div class="scrollable-table">
                    {content}
                </div>
                """;
    }

    /// <summary>
    /// The icon of the built-in pages, inline so that they need no file. A server with its own name shows no HSB icon, and
    /// the browser keeps asking the application for its <c>favicon.ico</c>.
    /// </summary>
    public static string GetFaviconLink(Configuration c)
    {
        if (c.CustomServerName != null)
        {
            return "";
        }

        var svg = ResourceUtils.LoadResource<string>("favicon.svg", "HSB.Resources") ?? "";
        return $"<link rel=\"icon\" type=\"image/svg+xml\" href=\"data:image/svg+xml,{Uri.EscapeDataString(svg.Trim())}\">";
    }

    /// <summary>The card of an error page: the status, what it means, an optional detail (already encoded) and a way home.</summary>
    public void AddErrorCard(int code, string reason, string message, string footer)
    {
        var detail = message.Length == 0 ? "" : $"<div class=\"route-box\">{message}</div>";
        body += $"""
                 <main class="card error-card">
                     <div class="header">
                         <div class="code">{code}</div>
                         <h1 class="title">{reason}</h1>
                     </div>
                     <div class="content">
                         {detail}
                         <a class="btn btn-primary" href="/">Home</a>
                     </div>
                     <div class="footer">{footer}</div>
                 </main>
                 """;
    }

    public static string GetFooterString(Configuration c)
    {
        // The exact version is only shown when debugging: it tells an attacker which known issues apply.
        var version = c.Log.Enabled
            ? $" v{VersionInfo.Current}"
            : "";
        return c.CustomServerName ??
               $"HSB{version} &bull; Copyright &copy 2021-{DateTime.Now.Year} Lorenzo Concas";
    }

    public string Render(string head = "")
    {
        return $"""
                <!DOCTYPE html>
                <html lang="en">

                <head>
                    <meta charset="utf-8">
                    <meta name="viewport" content="width=device-width, initial-scale=1">
                    <title>{Title}</title>
                    {head}
                    <style>
                        {style}
                    </style>
                </head>

                <body>
                {body}
                </body>

                </html>
                """;
    }
}