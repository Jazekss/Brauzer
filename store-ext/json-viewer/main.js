// JSON skatītājs: neapstrādātu JSON atbildi pārvērš sakļaujamā kokā ar krāsām, meklēšanu un kopēšanu.
(function () {
  if (window.top !== window) return;
  var T = BZX.T({
    en: { tree: 'Tree', raw: 'Raw', copy: 'Copy', copied: 'Copied', search: 'Search keys and values…', expand: 'Expand all', collapse: 'Collapse all', items: 'items', keys: 'keys' },
    lv: { tree: 'Koks', raw: 'Teksts', copy: 'Kopēt', copied: 'Nokopēts', search: 'Meklēt atslēgās un vērtībās…', expand: 'Izvērst visu', collapse: 'Sakļaut visu', items: 'elementi', keys: 'atslēgas' },
    ru: { tree: 'Дерево', raw: 'Текст', copy: 'Копировать', copied: 'Скопировано', search: 'Поиск по ключам и значениям…', expand: 'Развернуть всё', collapse: 'Свернуть всё', items: 'элементов', keys: 'ключей' },
    uk: { tree: 'Дерево', raw: 'Текст', copy: 'Копіювати', copied: 'Скопійовано', search: 'Пошук у ключах і значеннях…', expand: 'Розгорнути все', collapse: 'Згорнути все', items: 'елементів', keys: 'ключів' },
    de: { tree: 'Baum', raw: 'Roh', copy: 'Kopieren', copied: 'Kopiert', search: 'In Schlüsseln und Werten suchen…', expand: 'Alles aufklappen', collapse: 'Alles zuklappen', items: 'Elemente', keys: 'Schlüssel' }
  });
  function detect() {
    var ct = document.contentType || '';
    var b = document.body;
    if (!b) return null;
    var pre = b.children.length === 1 && b.firstElementChild.tagName === 'PRE' ? b.firstElementChild : null;
    if (!/json/i.test(ct) && !(pre && /^\s*[\[{]/.test(pre.textContent))) return null;
    var text = (pre || b).textContent;
    if (text.length > 20e6) return null;
    try { return { data: JSON.parse(text), text: text, pre: pre }; } catch (e) { return null; }
  }
  var found = detect();
  if (!found) return;
  var css = document.createElement('style');
  css.textContent =
    'body.bzj{margin:0;background:#1c1c20;color:#e8e8ee;font:13px/1.55 Consolas,"Cascadia Mono",monospace}' +
    '.bzj-bar{position:sticky;top:0;display:flex;gap:6px;align-items:center;padding:8px 12px;background:#26262c;border-bottom:1px solid #36363e;font-family:"Segoe UI",sans-serif;z-index:1}' +
    '.bzj-bar button{border:1px solid #44444e;background:#303037;color:#e8e8ee;border-radius:6px;padding:4px 10px;cursor:pointer}.bzj-bar button.on{background:#1a8cff;border-color:#1a8cff;color:#fff}' +
    '.bzj-bar input{flex:1;max-width:340px;background:#1c1c20;color:#e8e8ee;border:1px solid #44444e;border-radius:6px;padding:4px 8px}' +
    '.bzj-tree{padding:10px 16px}.bzj-n{margin-left:18px}.bzj-t{cursor:pointer;user-select:none;color:#9a9aa6;display:inline-block;width:14px}' +
    '.k{color:#7cc4ff}.s{color:#a5d6a7;word-break:break-all}.n{color:#f2a93b}.b{color:#d69aff}.z{color:#9a9aa6}.c{color:#9a9aa6;font-style:italic}' +
    '.bzj-hit{background:#5a4a00;border-radius:2px}.bzj-shut>.bzj-n{display:none}.bzj-raw{white-space:pre-wrap;padding:10px 16px;margin:0}' +
    'a.s{color:#a5d6a7}';
  document.head.appendChild(css);
  document.body.textContent = '';
  document.body.className = 'bzj';
  var bar = BZX.el('div', 'bzj-bar');
  var bTree = BZX.el('button', 'on', T('tree')), bRaw = BZX.el('button', '', T('raw')), bCopy = BZX.el('button', '', T('copy'));
  var bExp = BZX.el('button', '', T('expand')), bCol = BZX.el('button', '', T('collapse'));
  var q = BZX.el('input'); q.placeholder = T('search');
  [bTree, bRaw, bExp, bCol, q, bCopy].forEach(function (x) { bar.appendChild(x); });
  var tree = BZX.el('div', 'bzj-tree'), raw = BZX.el('pre', 'bzj-raw');
  raw.textContent = JSON.stringify(found.data, null, 2); raw.style.display = 'none';
  document.body.appendChild(bar); document.body.appendChild(tree); document.body.appendChild(raw);
  function val(v) {
    if (v === null) return BZX.el('span', 'z', 'null');
    if (typeof v === 'string') {
      if (/^https?:\/\/\S+$/.test(v)) { var a = BZX.el('a', 's', '"' + v + '"'); a.href = v; a.target = '_blank'; a.rel = 'noopener'; return a; }
      return BZX.el('span', 's', JSON.stringify(v));
    }
    if (typeof v === 'number') return BZX.el('span', 'n', String(v));
    return BZX.el('span', 'b', String(v));
  }
  function node(key, v, last) {
    var d = BZX.el('div');
    var obj = v && typeof v === 'object';
    var tg = BZX.el('span', 'bzj-t', obj ? '▾' : '');
    d.appendChild(tg);
    if (key !== null) { d.appendChild(BZX.el('span', 'k', JSON.stringify(key))); d.appendChild(document.createTextNode(': ')); }
    if (!obj) { d.appendChild(val(v)); if (!last) d.appendChild(document.createTextNode(',')); return d; }
    var arr = Array.isArray(v), keys = arr ? v : Object.keys(v);
    d.appendChild(document.createTextNode(arr ? '[' : '{'));
    var cnt = BZX.el('span', 'c', ' ' + keys.length + ' ' + (arr ? T('items') : T('keys')) + ' ');
    d.appendChild(cnt);
    var kids = BZX.el('div', 'bzj-n');
    var list = arr ? v.map(function (x, i) { return [null, x]; }) : keys.map(function (k) { return [k, v[k]]; });
    list.forEach(function (p, i) { kids.appendChild(node(p[0], p[1], i === list.length - 1)); });
    d.appendChild(kids);
    d.appendChild(document.createTextNode((arr ? ']' : '}') + (last ? '' : ',')));
    tg.onclick = function () { d.classList.toggle('bzj-shut'); tg.textContent = d.classList.contains('bzj-shut') ? '▸' : '▾'; };
    return d;
  }
  tree.appendChild(node(null, found.data, true));
  function all(open) { tree.querySelectorAll('.bzj-t').forEach(function (t) { if (!t.textContent) return; var d = t.parentElement; d.classList.toggle('bzj-shut', !open); t.textContent = open ? '▾' : '▸'; }); }
  bExp.onclick = function () { all(true); }; bCol.onclick = function () { all(false); };
  bTree.onclick = function () { tree.style.display = ''; raw.style.display = 'none'; bTree.className = 'on'; bRaw.className = ''; };
  bRaw.onclick = function () { tree.style.display = 'none'; raw.style.display = ''; bRaw.className = 'on'; bTree.className = ''; };
  bCopy.onclick = function () { BZX.copy(JSON.stringify(found.data, null, 2)).then(function () { BZX.toast(T('copied')); }); };
  var qt = 0;
  q.oninput = function () {
    clearTimeout(qt); qt = setTimeout(function () {
      tree.querySelectorAll('.bzj-hit').forEach(function (h) { h.classList.remove('bzj-hit'); });
      var s = q.value.trim().toLowerCase(); if (!s) return;
      var first = null;
      tree.querySelectorAll('.k,.s,.n,.b').forEach(function (e) {
        if (e.textContent.toLowerCase().indexOf(s) < 0) return;
        e.classList.add('bzj-hit'); first = first || e;
        for (var p = e.parentElement; p && p !== tree; p = p.parentElement) if (p.classList.contains('bzj-shut')) { p.classList.remove('bzj-shut'); p.firstChild.textContent = '▾'; }
      });
      if (first) first.scrollIntoView({ block: 'center' });
    }, 200);
  };
  BZX.onAction('json-viewer', function () { (raw.style.display === 'none' ? bRaw : bTree).onclick(); });
})();
