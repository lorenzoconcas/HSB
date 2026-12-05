// Copyright (c) 2021-2026 Lorenzo Concas
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Net;
using System.Text;

namespace DocsBuilder;

internal static class Template
{
    private const string Canonical = "https://lorenzoconcas.github.io/HSB/developers/";

    public static string Render(Site site, Page page, Page? previous, Page? next)
    {
        var language = site.Language;
        var root = page.RootPrefix;
        var languageRoot = language.Folder.Length > 0 ? root + "../" : root;   // the folder of the English site
        var siteRoot = languageRoot + "../";
        var other = site.Other!;
        var translated = other.Find(page.Slug) != null;
        var otherUrl = languageRoot + other.Language.Folder + (translated ? page.Url : "index.html");
        var alternates = translated
            ? $"\n<link rel=\"alternate\" hreflang=\"{language.Code}\" href=\"{Canonical}{language.Folder}{page.Url}\">" +
              $"\n<link rel=\"alternate\" hreflang=\"{other.Language.Code}\" href=\"{Canonical}{other.Language.Folder}{page.Url}\">"
            : "";
        var description = page.Description.Length > 0
            ? page.Description
            : Truncate(page.PlainText, 160);
        var sb = new StringBuilder();

        sb.Append($$"""
<!doctype html>
<html lang="{{language.Code}}">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>{{E(page.Title)}} · {{E(language.TitleSuffix)}}</title>
<meta name="description" content="{{E(description)}}">
<link rel="canonical" href="{{Canonical}}{{language.Folder}}{{page.Url}}">{{alternates}}
<meta property="og:title" content="{{E(page.Title)}} · {{E(language.TitleSuffix)}}">
<meta property="og:description" content="{{E(description)}}">
<meta property="og:type" content="article">
<link rel="icon" type="image/svg+xml" href="{{siteRoot}}favicon.svg">
<link rel="preconnect" href="https://fonts.googleapis.com">
<link rel="preconnect" href="https://fonts.gstatic.com" crossorigin>
<link href="https://fonts.googleapis.com/css2?family=Inter:wght@400;500;600&family=JetBrains+Mono:wght@400;500&family=Plus+Jakarta+Sans:wght@600;700;800&display=swap" rel="stylesheet">
<script>try{var t=localStorage.theme;if(t==='dark'||(!t&&matchMedia('(prefers-color-scheme: dark)').matches))document.documentElement.classList.add('dark')}catch(e){}
document.documentElement.classList.add('pref-'+(function(){try{return localStorage.style==='controller'?'controller':'minimal'}catch(e){return 'minimal'} })())</script>
<link rel="stylesheet" href="{{root}}assets/docs.css">
</head>
<body>
<header class="top">
  <button class="icon-btn menu" id="menu" type="button" aria-label="{{E(language.ToggleNavigation)}}" aria-expanded="false">☰</button>
  <a class="brand" href="{{root}}index.html"><img src="{{siteRoot}}favicon.svg" alt="" width="28" height="28"><span>HSB</span><em>{{E(language.Developers.ToLowerInvariant())}}</em></a>
  <div class="search">
    <input id="q" type="search" placeholder="{{E(language.SearchPlaceholder)}}" autocomplete="off" aria-label="{{E(language.SearchLabel)}}">
    <div id="results" class="results" hidden></div>
  </div>
  <nav class="links" aria-label="{{E(language.MainNavigation)}}">
    <a href="{{siteRoot}}">{{E(language.Home)}}</a>
    <a href="{{languageRoot}}api/index.html">API</a>
    <a href="https://github.com/lorenzoconcas/HSB" rel="noopener">GitHub</a>
    <a class="lang" id="lang" href="{{otherUrl}}" hreflang="{{other.Language.Code}}" lang="{{other.Language.Code}}" title="{{other.Language.Name}}" aria-label="{{other.Language.Name}}">{{other.Language.Code.ToUpperInvariant()}}</a>
    <button class="icon-btn" id="theme" type="button" aria-label="{{E(language.ToggleTheme)}}">◐</button>
  </nav>
</header>
<div class="layout">
<aside class="sidebar" id="sidebar" aria-label="{{E(language.Navigation)}}">
{{Sidebar(site, page)}}
</aside>
<main>
<article>
<p class="crumbs"><a href="{{root}}index.html">{{E(language.Developers)}}</a> › {{E(language.Section(page.Section))}}</p>

""");

        // a page may place its own heading further down, inside a block of its own
        if (!page.Html.Contains("<h1", StringComparison.Ordinal))
        {
            sb.Append($"<h1>{E(page.Title)}</h1>\n");
        }

        sb.Append(page.Html);
        sb.Append('\n');

        if (page.SourcePath != null)
        {
            sb.Append($"<p class=\"edit\"><a href=\"https://github.com/lorenzoconcas/HSB/edit/main/{page.SourcePath}\" rel=\"noopener\">{E(language.EditPage)}</a></p>\n");
        }

        sb.Append($"<nav class=\"pager\" aria-label=\"{E(language.PagerLabel)}\">");
        sb.Append(previous != null ? $"<a class=\"prev\" href=\"{root}{previous.Url}\"><small>{E(language.Previous)}</small>{E(previous.Title)}</a>" : "<span></span>");
        sb.Append(next != null ? $"<a class=\"next\" href=\"{root}{next.Url}\"><small>{E(language.Next)}</small>{E(next.Title)}</a>" : "<span></span>");
        sb.Append("</nav>\n</article>\n</main>\n");

        var toc = page.Headings.Where(h => h.Level is 2 or 3).ToList();
        sb.Append($"<aside class=\"toc\" aria-label=\"{E(language.OnThisPage)}\">");
        if (toc.Count > 1)
        {
            sb.Append($"<p>{E(language.OnThisPage)}</p><ul>");
            foreach (var h in toc)
            {
                sb.Append($"<li class=\"l{h.Level}\"><a href=\"#{h.Id}\">{E(h.Text)}</a></li>");
            }

            sb.Append("</ul>");
        }

        sb.Append("</aside>\n</div>\n");
        sb.Append($$"""
<footer>
  <span>HSB {{E(site.Version)}} · MPL-2.0</span>
  <span><a href="{{siteRoot}}">{{E(language.ProjectPage)}}</a> · <a href="https://github.com/lorenzoconcas/HSB">{{E(language.Source)}}</a> · <a href="https://github.com/lorenzoconcas/HSB/blob/main/{{language.ChangelogFile}}">{{E(language.Changelog)}}</a></span>
</footer>
<script src="{{root}}assets/docs.js" data-root="{{root}}" defer></script>
</body>
</html>
""");
        return sb.ToString();
    }

    private static string Sidebar(Site site, Page current)
    {
        var sb = new StringBuilder("<nav>\n");
        foreach (var group in site.Pages.GroupBy(p => p.Section))
        {
            var items = group.ToList();
            // the API reference has one page per type: show the section as a single entry, the index lists the rest
            if (group.Key == "API reference")
            {
                var index = items.First(p => p.Slug == "api/index");
                var active = current.Section == "API reference";
                sb.Append($"<p class=\"group\">{E(site.Language.Section(group.Key))}</p><ul>");
                sb.Append($"<li><a href=\"{current.RootPrefix}{index.Url}\"{(active ? " aria-current=\"page\"" : "")}>{E(site.Language.AllTypes)}</a></li></ul>\n");
                continue;
            }

            sb.Append($"<p class=\"group\">{E(site.Language.Section(group.Key))}</p><ul>");
            foreach (var p in items)
            {
                var active = p.Slug == current.Slug ? " aria-current=\"page\"" : "";
                sb.Append($"<li><a href=\"{current.RootPrefix}{p.Url}\"{active}>{E(p.Title)}</a></li>");
            }

            sb.Append("</ul>\n");
        }

        // a language without an API reference of its own points to the English one
        if (site.Language != Language.English)
        {
            sb.Append($"<p class=\"group\">{E(site.Language.Section("API reference"))}</p><ul>");
            sb.Append($"<li><a href=\"{current.RootPrefix}../api/index.html\">{E(site.Language.AllTypes)}</a></li></ul>\n");
        }

        sb.Append("</nav>");
        return sb.ToString();
    }

    private static string E(string s) => WebUtility.HtmlEncode(s);

    private static string Truncate(string s, int length)
    {
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ").Trim();
        return s.Length <= length ? s : s[..length].TrimEnd() + "…";
    }

    public static string Script(Language language) =>
        language.Script.Aggregate(Js, (script, text) => script.Replace(text.Key, text.Value));

    public const string Css = """
:root{--bg:#f8fafc;--text:#0f172a;--muted:#475569;--accent:#7c3aed;--surface:#fff;--surface-2:#f1f5f9;--border:#e2e8f0;--code-bg:#0f172a;--code-fg:#e2e8f0;--k:#c4b5fd;--s:#86efac;--c:#64748b;--n:#fdba74;--t:#7dd3fc;--p:#f9a8d4;--a:#fcd34d}
html.dark{--bg:#020617;--text:#f1f5f9;--muted:#94a3b8;--accent:#a78bfa;--surface:#0f172a;--surface-2:#1e293b80;--border:#1e293b;--code-bg:#0b1224}
*{box-sizing:border-box}html{scroll-behavior:smooth;scroll-padding-top:84px;color-scheme:light}html.dark{color-scheme:dark}
body{margin:0;background:var(--bg);color:var(--text);font:16px/1.7 Inter,system-ui,sans-serif;-webkit-font-smoothing:antialiased}
a{color:var(--accent)}h1,h2,h3,h4{font-family:"Plus Jakarta Sans",Inter,sans-serif;letter-spacing:-.02em;line-height:1.2}
code,pre,kbd{font-family:"JetBrains Mono",ui-monospace,Menlo,monospace}
:focus-visible{outline:2px solid var(--accent);outline-offset:2px;border-radius:6px}
.top{position:fixed;inset:0 0 auto;height:60px;z-index:30;display:flex;align-items:center;gap:14px;padding:0 18px;background:color-mix(in srgb,var(--bg) 85%,transparent);backdrop-filter:blur(10px);border-bottom:1px solid var(--border)}
.brand{display:flex;align-items:center;gap:8px;text-decoration:none;color:var(--text);font:800 1.1rem "Plus Jakarta Sans",sans-serif;white-space:nowrap}
.brand em{font:500 .85rem Inter,sans-serif;color:var(--muted);font-style:normal;padding-left:8px;border-left:1px solid var(--border)}
.search{position:relative;flex:1;max-width:460px;margin-left:12px}
.search input{width:100%;height:38px;border:1px solid var(--border);border-radius:10px;background:var(--surface);color:var(--text);padding:0 12px;font:inherit;font-size:.92rem}
.results{position:absolute;top:44px;left:0;right:0;background:var(--surface);border:1px solid var(--border);border-radius:12px;box-shadow:0 18px 40px #0003;max-height:70vh;overflow:auto}
.results a{display:block;padding:10px 14px;text-decoration:none;color:var(--text);border-bottom:1px solid var(--border)}
.results a:last-child{border:0}.results a:hover,.results a.sel{background:var(--surface-2)}
.results small{display:block;color:var(--muted);font-size:.78rem}.results p{margin:0;padding:12px 14px;color:var(--muted)}
.links{margin-left:auto;display:flex;align-items:center;gap:4px}
.links a{color:var(--muted);text-decoration:none;padding:6px 10px;border-radius:8px;font-size:.92rem}.links a:hover{color:var(--text);background:var(--surface-2)}
.links a.lang{border:1px solid var(--border);padding:2px 8px;font-weight:600;font-size:.78rem;margin-left:4px}
.icon-btn{border:0;background:none;color:var(--muted);font-size:1.15rem;width:36px;height:36px;border-radius:8px;cursor:pointer}.icon-btn:hover{background:var(--surface-2);color:var(--text)}
.menu{display:none}
.layout{display:grid;grid-template-columns:270px minmax(0,1fr) 230px;max-width:1380px;margin:0 auto;padding-top:60px}
.sidebar{position:sticky;top:60px;height:calc(100vh - 60px);overflow:auto;padding:22px 14px 40px 20px;border-right:1px solid var(--border)}
.sidebar .group{margin:18px 0 6px;font:600 .74rem Inter,sans-serif;text-transform:uppercase;letter-spacing:.08em;color:var(--muted)}
.sidebar .group:first-child{margin-top:0}
.sidebar ul{list-style:none;margin:0;padding:0}.sidebar a{display:block;padding:5px 10px;border-radius:8px;color:var(--text);text-decoration:none;font-size:.93rem}
.sidebar a:hover{background:var(--surface-2)}.sidebar a[aria-current]{background:color-mix(in srgb,var(--accent) 14%,transparent);color:var(--accent);font-weight:600}
main{min-width:0;padding:34px 44px 60px}article{max-width:790px}
.crumbs{margin:0 0 6px;color:var(--muted);font-size:.85rem}.crumbs a{color:var(--muted)}
article h1{font-size:2.3rem;margin:.2em 0 .5em}article h2{font-size:1.5rem;margin:2.2em 0 .6em;padding-top:.6em;border-top:1px solid var(--border)}
article h3{font-size:1.15rem;margin:1.8em 0 .5em}article h4{margin:1.4em 0 .4em}
article h1+p,article .lead{font-size:1.1rem;color:var(--muted)}
article p,article li{max-width:75ch}article li{margin:.25em 0}
:not(pre)>code{background:var(--surface-2);border:1px solid var(--border);padding:.1em .38em;border-radius:6px;font-size:.88em}
pre{position:relative;background:var(--code-bg);color:var(--code-fg);padding:16px 18px;border-radius:12px;overflow:auto;font-size:.86rem;line-height:1.6;border:1px solid var(--border)}
pre code{font-size:inherit;background:none;border:0;padding:0}
pre[data-lang]::before{content:attr(data-lang);position:absolute;top:6px;right:12px;font:500 .68rem Inter,sans-serif;text-transform:uppercase;letter-spacing:.08em;color:#94a3b8}
pre .copy{position:absolute;bottom:8px;right:8px;border:1px solid #334155;background:#0f172a;color:#cbd5e1;border-radius:8px;font:500 .72rem Inter,sans-serif;padding:3px 9px;cursor:pointer;opacity:0;transition:opacity .15s}
pre:hover .copy,pre .copy:focus-visible{opacity:1}
.tok-k{color:var(--k)}.tok-s{color:var(--s)}.tok-c{color:var(--c);font-style:italic}.tok-n{color:var(--n)}.tok-t{color:var(--t)}.tok-p{color:var(--p)}.tok-a{color:var(--a)}
table{border-collapse:collapse;width:100%;font-size:.92rem;display:block;overflow-x:auto;margin:1.2em 0}
th,td{text-align:left;padding:8px 12px;border:1px solid var(--border);vertical-align:top}th{background:var(--surface-2);font-weight:600}
td code{white-space:nowrap}
blockquote{margin:1.2em 0;padding:.2em 1.1em;border-left:3px solid var(--accent);color:var(--muted)}
.markdown-alert{margin:1.4em 0;padding:.8em 1.1em;border-radius:12px;border:1px solid var(--border);border-left-width:4px;background:var(--surface)}
.markdown-alert>p{margin:.35em 0}.markdown-alert-title{display:flex;align-items:center;gap:9px;line-height:1.3;font-weight:700;font-family:"Plus Jakarta Sans",sans-serif;color:var(--alert)}
.markdown-alert-title svg{flex:none;width:17px;height:17px;fill:currentColor}
.markdown-alert-note{--alert:#2563eb;border-left-color:#3b82f6}.markdown-alert-tip{--alert:#15803d;border-left-color:#22c55e}.markdown-alert-important{--alert:#7e22ce;border-left-color:#a855f7}
.markdown-alert-warning{--alert:#b45309;border-left-color:#f59e0b}.markdown-alert-caution{--alert:#b91c1c;border-left-color:#ef4444}
html.dark .markdown-alert-note{--alert:#60a5fa}html.dark .markdown-alert-tip{--alert:#4ade80}html.dark .markdown-alert-important{--alert:#c084fc}
html.dark .markdown-alert-warning{--alert:#fbbf24}html.dark .markdown-alert-caution{--alert:#f87171}
.styles{margin:1.2em 0}.style>pre{margin-top:0}
.style-tabs{display:inline-flex;gap:4px;padding:4px;margin-bottom:8px;border:1px solid var(--border);border-radius:10px;background:var(--surface-2)}
.style-tabs button{border:0;background:none;color:var(--muted);font:600 .82rem Inter,sans-serif;padding:5px 12px;border-radius:7px;cursor:pointer}
.style-tabs button[aria-pressed=true]{background:var(--accent);color:var(--bg);box-shadow:0 1px 3px #0003}
html.pref-minimal .style-controller,html.pref-controller .style-minimal{display:none}
.edit{margin-top:2.4em;font-size:.88rem}.edit a{color:var(--muted)}
.pager{display:grid;grid-template-columns:1fr 1fr;gap:14px;margin-top:2em}
.pager a{display:block;padding:14px 16px;border:1px solid var(--border);border-radius:12px;text-decoration:none;color:var(--text);font-weight:600;background:var(--surface)}
.pager a:hover{border-color:var(--accent)}.pager small{display:block;color:var(--muted);font-weight:500;font-size:.78rem}.pager .next{text-align:right}
.toc{position:sticky;top:60px;height:calc(100vh - 60px);overflow:auto;padding:34px 18px;font-size:.85rem}
.toc p{margin:0 0 8px;font:600 .74rem Inter,sans-serif;text-transform:uppercase;letter-spacing:.08em;color:var(--muted)}
.toc ul{list-style:none;margin:0;padding:0;border-left:1px solid var(--border)}.toc li{margin:0}.toc a{display:block;padding:3px 12px;color:var(--muted);text-decoration:none;margin-left:-1px;border-left:2px solid transparent}
.toc .l3 a{padding-left:24px}.toc a:hover{color:var(--text)}.toc a.on{color:var(--accent);border-left-color:var(--accent)}
footer{display:flex;justify-content:space-between;gap:12px;flex-wrap:wrap;padding:22px 28px;border-top:1px solid var(--border);color:var(--muted);font-size:.85rem;max-width:1380px;margin:0 auto}footer a{color:var(--muted)}
.hero{padding:10px 0 24px}.hero .cta{display:flex;gap:10px;flex-wrap:wrap;margin-top:18px}
.btn{display:inline-block;padding:9px 16px;border-radius:10px;border:1px solid var(--border);text-decoration:none;font-weight:600;color:var(--text);background:var(--surface)}
.btn.primary{background:var(--accent);border-color:var(--accent);color:#fff}
.cards{display:grid;grid-template-columns:repeat(auto-fill,minmax(230px,1fr));gap:14px;margin:1.4em 0}
.card{display:block;padding:16px;border:1px solid var(--border);border-radius:14px;text-decoration:none;color:var(--text);background:var(--surface)}
.card:hover{border-color:var(--accent)}.card b{display:block;font-family:"Plus Jakarta Sans",sans-serif;margin-bottom:4px}.card span{color:var(--muted);font-size:.9rem}
.api-sig{font-family:"JetBrains Mono",monospace;font-size:.9rem;background:var(--surface-2);border:1px solid var(--border);border-radius:10px;padding:10px 14px;overflow:auto;white-space:pre-wrap}
.badge{display:inline-block;font:600 .68rem Inter,sans-serif;text-transform:uppercase;letter-spacing:.06em;padding:2px 8px;border-radius:999px;border:1px solid var(--border);color:var(--muted);margin-right:6px;vertical-align:middle}
@media (max-width:1100px){.layout{grid-template-columns:250px minmax(0,1fr)}.toc{display:none}}
@media (max-width:800px){.layout{grid-template-columns:1fr}.menu{display:block}.brand em{display:none}.links a:not(.lang){display:none}
.sidebar{position:fixed;inset:60px auto 0 0;width:290px;z-index:25;background:var(--bg);transform:translateX(-100%);transition:transform .2s}.sidebar.open{transform:none;box-shadow:0 0 40px #0005}
main{padding:24px 18px 50px}.pager{grid-template-columns:1fr}}
""";

    private const string Js = """
(function () {
  var script = document.currentScript || document.querySelector('script[data-root]');
  var root = script ? script.getAttribute('data-root') || '' : '';
  var html = document.documentElement;

  document.getElementById('theme').addEventListener('click', function () {
    var dark = html.classList.toggle('dark');
    try { localStorage.theme = dark ? 'dark' : 'light'; } catch (e) {}
  });

  // headings have the same ids in every language: switching keeps the place
  var lang = document.getElementById('lang');
  lang.addEventListener('click', function () { lang.href = lang.href.split('#')[0] + location.hash; });

  var menu = document.getElementById('menu'), sidebar = document.getElementById('sidebar');
  menu.addEventListener('click', function () {
    var open = sidebar.classList.toggle('open');
    menu.setAttribute('aria-expanded', open);
  });

  // copy buttons on code blocks
  document.querySelectorAll('pre').forEach(function (pre) {
    var b = document.createElement('button');
    b.type = 'button'; b.className = 'copy'; b.textContent = 'Copy';
    b.addEventListener('click', function () {
      var text = pre.querySelector('code').innerText;
      (navigator.clipboard ? navigator.clipboard.writeText(text) : Promise.reject()).then(function () {
        b.textContent = 'Copied'; setTimeout(function () { b.textContent = 'Copy'; }, 1500);
      }, function () { b.textContent = 'Press Ctrl+C'; });
    });
    pre.appendChild(b);
  });

  // minimal routes or controllers: one choice for every example of the site
  var styles = [['minimal', 'Minimal routes'], ['controller', 'Controllers']];
  function current() { return html.classList.contains('pref-controller') ? 'controller' : 'minimal'; }
  function mark() {
    document.querySelectorAll('.style-tabs button').forEach(function (b) { b.setAttribute('aria-pressed', b.dataset.style === current()); });
  }
  document.querySelectorAll('.styles').forEach(function (block) {
    var tabs = document.createElement('div');
    tabs.className = 'style-tabs'; tabs.setAttribute('role', 'group'); tabs.setAttribute('aria-label', 'Routing style');
    styles.forEach(function (style) {
      var b = document.createElement('button');
      b.type = 'button'; b.textContent = style[1]; b.dataset.style = style[0];
      b.addEventListener('click', function () {
        // the other examples change height too: keep the clicked one where it is
        var before = tabs.getBoundingClientRect().top;
        html.classList.remove('pref-minimal', 'pref-controller');
        html.classList.add('pref-' + style[0]);
        try { localStorage.style = style[0]; } catch (e) {}
        mark();
        window.scrollBy({ top: tabs.getBoundingClientRect().top - before, behavior: 'instant' });
      });
      tabs.appendChild(b);
    });
    block.insertBefore(tabs, block.firstChild);
  });
  mark();

  // table of contents: highlight the section being read
  var links = [].slice.call(document.querySelectorAll('.toc a'));
  if (links.length && 'IntersectionObserver' in window) {
    var map = {};
    links.forEach(function (a) { map[a.getAttribute('href').slice(1)] = a; });
    var io = new IntersectionObserver(function (entries) {
      entries.forEach(function (e) {
        if (e.isIntersecting && map[e.target.id]) {
          links.forEach(function (a) { a.classList.remove('on'); });
          map[e.target.id].classList.add('on');
        }
      });
    }, { rootMargin: '-70px 0px -70% 0px' });
    Object.keys(map).forEach(function (id) { var el = document.getElementById(id); if (el) io.observe(el); });
  }

  // search
  var input = document.getElementById('q'), box = document.getElementById('results'), index = null, selected = -1;
  function load() {
    if (index) return Promise.resolve(index);
    return fetch(root + 'assets/search-index.json').then(function (r) { return r.json(); }).then(function (d) { return index = d; });
  }
  function score(item, terms) {
    var s = 0, title = item.title.toLowerCase(), heads = item.headings.toLowerCase(), text = item.text.toLowerCase();
    for (var i = 0; i < terms.length; i++) {
      var t = terms[i], hit = 0;
      if (title.indexOf(t) >= 0) hit += 10;
      if (heads.indexOf(t) >= 0) hit += 4;
      if (text.indexOf(t) >= 0) hit += 1;
      if (!hit) return 0;
      s += hit;
    }
    return s;
  }
  function render(items) {
    box.innerHTML = '';
    if (!items.length) { box.innerHTML = '<p>No results.</p>'; box.hidden = false; return; }
    items.forEach(function (it) {
      var a = document.createElement('a');
      a.href = root + it.url;
      a.innerHTML = '<b></b><small></small>';
      a.firstChild.textContent = it.title; a.lastChild.textContent = it.section;
      box.appendChild(a);
    });
    box.hidden = false; selected = -1;
  }
  input.addEventListener('input', function () {
    var q = input.value.trim().toLowerCase();
    if (!q) { box.hidden = true; return; }
    var terms = q.split(/\s+/);
    load().then(function (data) {
      var ranked = data.map(function (d) { return { d: d, s: score(d, terms) }; })
        .filter(function (x) { return x.s > 0; })
        .sort(function (a, b) { return b.s - a.s; }).slice(0, 8).map(function (x) { return x.d; });
      render(ranked);
    });
  });
  input.addEventListener('keydown', function (e) {
    var items = [].slice.call(box.querySelectorAll('a'));
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
      e.preventDefault();
      selected = (selected + (e.key === 'ArrowDown' ? 1 : -1) + items.length) % (items.length || 1);
      items.forEach(function (a, i) { a.classList.toggle('sel', i === selected); });
    } else if (e.key === 'Enter' && items.length) {
      location.href = (items[selected] || items[0]).href;
    } else if (e.key === 'Escape') { box.hidden = true; input.blur(); }
  });
  document.addEventListener('click', function (e) { if (!e.target.closest('.search')) box.hidden = true; });
  document.addEventListener('keydown', function (e) {
    if (e.key === '/' && !/INPUT|TEXTAREA/.test(document.activeElement.tagName)) { e.preventDefault(); input.focus(); }
  });
})();
""";
}
