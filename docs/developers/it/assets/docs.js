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
    b.type = 'button'; b.className = 'copy'; b.textContent = 'Copia';
    b.addEventListener('click', function () {
      var text = pre.querySelector('code').innerText;
      (navigator.clipboard ? navigator.clipboard.writeText(text) : Promise.reject()).then(function () {
        b.textContent = 'Copiato'; setTimeout(function () { b.textContent = 'Copia'; }, 1500);
      }, function () { b.textContent = 'Premi Ctrl+C'; });
    });
    pre.appendChild(b);
  });

  // minimal routes or controllers: one choice for every example of the site
  var styles = [['minimal', 'Minimal routes'], ['controller', 'Controller']];
  function current() { return html.classList.contains('pref-controller') ? 'controller' : 'minimal'; }
  function mark() {
    document.querySelectorAll('.style-tabs button').forEach(function (b) { b.setAttribute('aria-pressed', b.dataset.style === current()); });
  }
  document.querySelectorAll('.styles').forEach(function (block) {
    var tabs = document.createElement('div');
    tabs.className = 'style-tabs'; tabs.setAttribute('role', 'group'); tabs.setAttribute('aria-label', 'Stile delle route');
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
    if (!items.length) { box.innerHTML = '<p>Nessun risultato.</p>'; box.hidden = false; return; }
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