// JSON skatītājs un koda formatētājs: JSON lapas (API atbildes) automātiski parāda kā sakļaujamu koku;
// paplašinājuma poga jebkurā lapā atver formatētāju (JSON / CSS / JavaScript / HTML) ar kopēšanu.
(function () {
  if (window.top !== window) return;
  var T = BZX.T({
    en: { tree: 'Tree', raw: 'Raw', copy: 'Copy', copied: 'Copied', search: 'Search keys and values…', expand: 'Expand all', collapse: 'Collapse all', items: 'items', keys: 'keys' },
    lv: { tree: 'Koks', raw: 'Teksts', copy: 'Kopēt', copied: 'Nokopēts', search: 'Meklēt atslēgās un vērtībās…', expand: 'Izvērst visu', collapse: 'Sakļaut visu', items: 'elementi', keys: 'atslēgas' },
    ru: { tree: 'Дерево', raw: 'Текст', copy: 'Копировать', copied: 'Скопировано', search: 'Поиск по ключам и значениям…', expand: 'Развернуть всё', collapse: 'Свернуть всё', items: 'элементов', keys: 'ключей' },
    uk: { tree: 'Дерево', raw: 'Текст', copy: 'Копіювати', copied: 'Скопійовано', search: 'Пошук у ключах і значеннях…', expand: 'Розгорнути все', collapse: 'Згорнути все', items: 'елементів', keys: 'ключів' },
    de: { tree: 'Baum', raw: 'Roh', copy: 'Kopieren', copied: 'Kopiert', search: 'In Schlüsseln und Werten suchen…', expand: 'Alles aufklappen', collapse: 'Alles zuklappen', items: 'Elemente', keys: 'Schlüssel' }
  });
  var F = BZX.T({
    en: { title: 'Code formatter', input: 'Paste code here – JSON, CSS, JavaScript or HTML', auto: 'Auto', format: 'Format', minify: 'Minify', clear: 'Clear', out: 'Result', copy: 'Copy result', copied: 'Copied', detected: 'Detected: {0}', fixed: 'Fixed small errors: {0}', spaces: '{0} spaces', tab: 'Tab', nomin: 'JavaScript is only formatted (minifying could break the code)', fromPage: 'Formatter' },
    lv: { title: 'Koda formatētājs', input: 'Ielīmē kodu šeit – JSON, CSS, JavaScript vai HTML', auto: 'Automātiski', format: 'Formatēt', minify: 'Saspiest', clear: 'Notīrīt', out: 'Rezultāts', copy: 'Kopēt rezultātu', copied: 'Nokopēts', detected: 'Noteikts: {0}', fixed: 'Izlabotas sīkas kļūdas: {0}', spaces: '{0} atstarpes', tab: 'Tabulators', nomin: 'JavaScript tikai formatē (saspiešana var sabojāt kodu)', fromPage: 'Formatētājs' },
    ru: { title: 'Форматирование кода', input: 'Вставьте код – JSON, CSS, JavaScript или HTML', auto: 'Авто', format: 'Форматировать', minify: 'Сжать', clear: 'Очистить', out: 'Результат', copy: 'Копировать результат', copied: 'Скопировано', detected: 'Определено: {0}', fixed: 'Исправлены мелкие ошибки: {0}', spaces: '{0} пробела', tab: 'Табуляция', nomin: 'JavaScript только форматируется (сжатие может сломать код)', fromPage: 'Форматирование' },
    uk: { title: 'Форматування коду', input: 'Вставте код – JSON, CSS, JavaScript або HTML', auto: 'Авто', format: 'Форматувати', minify: 'Стиснути', clear: 'Очистити', out: 'Результат', copy: 'Копіювати результат', copied: 'Скопійовано', detected: 'Визначено: {0}', fixed: 'Виправлено дрібні помилки: {0}', spaces: '{0} пробіли', tab: 'Табуляція', nomin: 'JavaScript лише форматується (стиснення може зламати код)', fromPage: 'Форматування' },
    de: { title: 'Code-Formatierer', input: 'Code hier einfügen – JSON, CSS, JavaScript oder HTML', auto: 'Automatisch', format: 'Formatieren', minify: 'Minimieren', clear: 'Leeren', out: 'Ergebnis', copy: 'Ergebnis kopieren', copied: 'Kopiert', detected: 'Erkannt: {0}', fixed: 'Kleine Fehler behoben: {0}', spaces: '{0} Leerzeichen', tab: 'Tabulator', nomin: 'JavaScript wird nur formatiert (Minimieren könnte den Code beschädigen)', fromPage: 'Formatierer' }
  });
  var NAMES = { json: 'JSON', css: 'CSS', js: 'JavaScript', html: 'HTML' };
  var fp = null;
  // Formatētāja logs: kreisajā pusē ielīmē, labajā – formatēts rezultāts ar kopēšanas pogu
  function formatter(initial) {
    if (fp) { fp.close(); return; }
    fp = BZX.panel(F('title'), function () { fp = null; }, { w: 'min(1100px, 94vw)', h: '78vh' });
    var b = fp.body; b.style.cssText = 'display:flex;flex-direction:column;gap:8px;flex:1;min-height:0';
    var bar = BZX.el('div', 'row'); bar.style.flexWrap = 'wrap';
    var mode = BZX.el('select'); mode.style.width = 'auto';
    [['auto', F('auto')], ['json', 'JSON'], ['css', 'CSS'], ['js', 'JavaScript'], ['html', 'HTML']].forEach(function (o) { var op = BZX.el('option', '', o[1]); op.value = o[0]; mode.appendChild(op); });
    var ind = BZX.el('select'); ind.style.width = 'auto';
    [['  ', F('spaces').replace('{0}', 2)], ['    ', F('spaces').replace('{0}', 4)], ['\t', F('tab')]].forEach(function (o) { var op = BZX.el('option', '', o[1]); op.value = o[0]; ind.appendChild(op); });
    var bF = BZX.el('button', 'k a', F('format')), bM = BZX.el('button', 'k', F('minify')), bC = BZX.el('button', 'k', F('clear'));
    var info = BZX.el('span', 'm'); info.style.flex = '1';
    [mode, ind, bF, bM, bC, info].forEach(function (x) { bar.appendChild(x); });
    var panes = BZX.el('div'); panes.style.cssText = 'display:flex;gap:8px;flex:1;min-height:0' + (innerWidth < 640 ? ';flex-direction:column' : '');
    var inp = BZX.el('textarea'); inp.placeholder = F('input'); inp.spellcheck = false;
    var right = BZX.el('div'); right.style.cssText = 'flex:1;position:relative;display:flex;min-width:0;min-height:0';
    var out = BZX.el('textarea'); out.readOnly = true; out.spellcheck = false; out.placeholder = F('out');
    [inp, out].forEach(function (t) { t.style.cssText = 'flex:1;resize:none;min-width:0;height:100%;white-space:pre;overflow:auto;tab-size:4'; });
    var cp = BZX.el('button', 'ib', '⧉'); cp.title = F('copy'); cp.style.cssText += ';position:absolute;top:6px;right:18px';
    right.appendChild(out); right.appendChild(cp);
    panes.appendChild(inp); panes.appendChild(right);
    b.appendChild(bar); b.appendChild(panes);
    var min = false, tm = 0;
    try { chrome.storage.local.get(['mode', 'ind'], function (r) { if (r && r.mode) mode.value = r.mode; if (r && r.ind) ind.value = r.ind; }); } catch (e) { }
    function run() {
      try { chrome.storage.local.set({ mode: mode.value, ind: ind.value }); } catch (e) { }
      if (!inp.value.trim()) { out.value = ''; info.textContent = ''; info.style.color = ''; return; }
      var r = BZFMT.format(inp.value, mode.value, ind.value, min);
      if (r.err) { info.textContent = '⚠ ' + r.err; info.style.color = '#ff8a8e'; return; }
      out.value = r.out;
      var msg = F('detected').replace('{0}', NAMES[r.mode]);
      if (r.warn) msg += ' · ' + F('fixed').replace('{0}', r.warn);
      if (min && r.mode === 'js') msg += ' · ' + F('nomin');
      info.textContent = msg; info.style.color = '';
    }
    inp.oninput = function () { clearTimeout(tm); tm = setTimeout(run, 250); };
    mode.onchange = ind.onchange = run;
    bF.onclick = function () { min = false; run(); };
    bM.onclick = function () { min = true; run(); };
    bC.onclick = function () { inp.value = ''; run(); inp.focus(); };
    cp.onclick = function () { if (out.value) BZX.copy(out.value).then(function () { BZX.toast(F('copied')); }); };
    inp.onkeydown = function (e) { if (e.key === 'Tab') { e.preventDefault(); var s = inp.selectionStart; inp.setRangeText('  ', s, inp.selectionEnd, 'end'); } };
    if (initial) { inp.value = initial; run(); }
    setTimeout(function () { inp.focus(); }, 0);
  }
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
  if (!found) { BZX.onAction('json-viewer', function () { formatter(''); }); return; }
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
  var bFmt = BZX.el('button', '', F('fromPage'));
  bFmt.onclick = function () { formatter(found.text); };
  [bTree, bRaw, bExp, bCol, q, bCopy, bFmt].forEach(function (x) { bar.appendChild(x); });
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
  BZX.onAction('json-viewer', function () { formatter(found.text); });
})();
