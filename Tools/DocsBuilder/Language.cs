// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace DocsBuilder;

/// <summary>
/// One language of the site: where its pages are written and the words that do not come from the markdown.
/// English is the site itself; every other language lives in a folder of it and links to the English API reference,
/// which is generated from the XML documentation of the library.
/// </summary>
internal sealed record Language
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string Folder { get; init; }                // "" or "it/"
    public required string SourceFolder { get; init; }          // repository-relative, for "edit this page"
    public required string TitleSuffix { get; init; }
    public required string Navigation { get; init; }
    public required string ToggleNavigation { get; init; }
    public required string SearchPlaceholder { get; init; }
    public required string SearchLabel { get; init; }
    public required string MainNavigation { get; init; }
    public required string Home { get; init; }
    public required string ToggleTheme { get; init; }
    public required string Documentation { get; init; }
    public required string Developers { get; init; }
    public required string EditPage { get; init; }
    public required string PagerLabel { get; init; }
    public required string Previous { get; init; }
    public required string Next { get; init; }
    public required string OnThisPage { get; init; }
    public required string ProjectPage { get; init; }
    public required string Source { get; init; }
    public required string Changelog { get; init; }
    public required string ChangelogFile { get; init; }
    public required string AllTypes { get; init; }

    /// <summary>Section names as written in the front matter (always English, they give the order) to the shown ones.</summary>
    public Dictionary<string, string> Sections { get; init; } = [];

    /// <summary>Titles of the alert blocks, which Markdig writes in English.</summary>
    public Dictionary<string, string> Alerts { get; init; } = [];

    /// <summary>Texts of the script, by the English ones.</summary>
    public Dictionary<string, string> Script { get; init; } = [];

    public string Section(string name) => Sections.GetValueOrDefault(name, name);

    public static Language English { get; } = new()
    {
        Code = "en", Name = "English", Folder = "", SourceFolder = "docs-src/developers",
        TitleSuffix = "HSB developers", Navigation = "Documentation", ToggleNavigation = "Toggle navigation",
        SearchPlaceholder = "Search the docs  ( / )", SearchLabel = "Search the documentation", MainNavigation = "Main",
        Home = "Home", ToggleTheme = "Toggle theme", Documentation = "Documentation", Developers = "Developers",
        EditPage = "Edit this page on GitHub", PagerLabel = "Previous and next page", Previous = "Previous", Next = "Next",
        OnThisPage = "On this page", ProjectPage = "Project page", Source = "Source", Changelog = "Changelog",
        ChangelogFile = "VERSIONS.md", AllTypes = "All types"
    };

    public static Language Italian { get; } = new()
    {
        Code = "it", Name = "Italiano", Folder = "it/", SourceFolder = "docs-src/developers-it",
        TitleSuffix = "HSB per sviluppatori", Navigation = "Documentazione", ToggleNavigation = "Mostra o nascondi il menu",
        SearchPlaceholder = "Cerca nella guida  ( / )", SearchLabel = "Cerca nella documentazione", MainNavigation = "Principale",
        Home = "Home", ToggleTheme = "Cambia tema", Documentation = "Documentazione", Developers = "Sviluppatori",
        EditPage = "Modifica questa pagina su GitHub", PagerLabel = "Pagina precedente e successiva", Previous = "Precedente", Next = "Successiva",
        OnThisPage = "In questa pagina", ProjectPage = "Pagina del progetto", Source = "Sorgenti", Changelog = "Novità",
        ChangelogFile = "VERSIONS_ita.md", AllTypes = "Tutti i tipi (in inglese)",
        Sections = new()
        {
            ["Start here"] = "Per iniziare", ["Guides"] = "Guide", ["Reference"] = "Riferimento",
            ["Recommendations"] = "Raccomandazioni", ["API reference"] = "Riferimento API"
        },
        Alerts = new()
        {
            ["Note"] = "Nota", ["Tip"] = "Suggerimento", ["Important"] = "Importante",
            ["Warning"] = "Attenzione", ["Caution"] = "Cautela"
        },
        Script = new()
        {
            ["'Copy'"] = "'Copia'", ["'Copied'"] = "'Copiato'", ["'Press Ctrl+C'"] = "'Premi Ctrl+C'",
            ["'Controllers'"] = "'Controller'", ["'Routing style'"] = "'Stile delle route'",
            ["No results."] = "Nessun risultato."
        }
    };
}
