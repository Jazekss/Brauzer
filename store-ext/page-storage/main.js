// Lapas krātuve: sīkdatnes (tās, ko redz lapas skripti), localStorage un sessionStorage – apskatīt, labot, dzēst, pievienot, eksportēt.
(function () {
  if (window.top !== window) return;
  var T = BZX.T({
    en: { title: 'Page storage', cookies: 'Cookies', local: 'localStorage', session: 'sessionStorage', add: 'Add', name: 'Name', value: 'Value', del: 'Delete', save: 'Save', export: 'Export JSON', copied: 'Copied', empty: 'Empty', note: 'HttpOnly cookies are hidden from pages and are not shown.', clear: 'Delete all', sure: 'Delete everything in {0}?', left: '{0} could not be deleted from the page (HttpOnly or another path/domain)', del1: 'Deleted', pretty: 'Format JSON', copy: 'Copy value', sure2: 'Click again to delete' },
    lv: { title: 'Lapas krātuve', cookies: 'Sīkdatnes', local: 'localStorage', session: 'sessionStorage', add: 'Pievienot', name: 'Nosaukums', value: 'Vērtība', del: 'Dzēst', save: 'Saglabāt', export: 'Eksportēt JSON', copied: 'Nokopēts', empty: 'Tukšs', note: 'HttpOnly sīkdatnes lapai nav redzamas un šeit netiek rādītas.', clear: 'Dzēst visu', sure: 'Dzēst visu sadaļā {0}?', left: '{0} nevarēja izdzēst no lapas (HttpOnly vai cits ceļš/domēns)', del1: 'Izdzēsts', pretty: 'Formatēt JSON', copy: 'Kopēt vērtību', sure2: 'Vēlreiz – dzēst' },
    ru: { title: 'Хранилище страницы', cookies: 'Cookies', local: 'localStorage', session: 'sessionStorage', add: 'Добавить', name: 'Имя', value: 'Значение', del: 'Удалить', save: 'Сохранить', export: 'Экспорт JSON', copied: 'Скопировано', empty: 'Пусто', note: 'HttpOnly cookies скрыты от страницы и здесь не показаны.', clear: 'Удалить всё', sure: 'Удалить всё в {0}?', left: '{0} не удалось удалить со страницы (HttpOnly или другой путь/домен)', del1: 'Удалено', pretty: 'Форматировать JSON', copy: 'Копировать значение', sure2: 'Ещё раз – удалить' },
    uk: { title: 'Сховище сторінки', cookies: 'Cookies', local: 'localStorage', session: 'sessionStorage', add: 'Додати', name: 'Назва', value: 'Значення', del: 'Видалити', save: 'Зберегти', export: 'Експорт JSON', copied: 'Скопійовано', empty: 'Порожньо', note: 'HttpOnly cookies приховані від сторінки й тут не показуються.', clear: 'Видалити все', sure: 'Видалити все в {0}?', left: '{0} не вдалося видалити зі сторінки (HttpOnly або інший шлях/домен)', del1: 'Видалено', pretty: 'Форматувати JSON', copy: 'Копіювати значення', sure2: 'Ще раз – видалити' },
    de: { title: 'Seitenspeicher', cookies: 'Cookies', local: 'localStorage', session: 'sessionStorage', add: 'Hinzufügen', name: 'Name', value: 'Wert', del: 'Löschen', save: 'Speichern', export: 'JSON exportieren', copied: 'Kopiert', empty: 'Leer', note: 'HttpOnly-Cookies sind für Seiten unsichtbar und werden hier nicht angezeigt.', clear: 'Alles löschen', sure: 'Alles in {0} löschen?', left: '{0} konnten nicht von der Seite gelöscht werden (HttpOnly oder anderer Pfad/Domain)', del1: 'Gelöscht', pretty: 'JSON formatieren', copy: 'Wert kopieren', sure2: 'Nochmal – löschen' }
  });
  var p = null, tab = 'cookies';
  var stores = {
    cookies: {
      list: function () { return document.cookie ? document.cookie.split('; ').map(function (c) { var i = c.indexOf('='); return [decodeURIComponent(c.slice(0, i)), decodeURIComponent(c.slice(i + 1))]; }) : []; },
      set: function (k, v) { document.cookie = encodeURIComponent(k) + '=' + encodeURIComponent(v) + '; path=/; max-age=31536000'; },
      del: function (k) {
        var h = location.hostname.split('.'), seg = location.pathname.split('/'), paths = ['/'], ex = '=; expires=Thu, 01 Jan 1970 00:00:00 GMT; max-age=0';
        for (var j = 1; j < seg.length; j++) { var pp = seg.slice(0, j + 1).join('/'); if (pp) { paths.push(pp); paths.push(pp + '/'); } }
        [encodeURIComponent(k), k].forEach(function (nm) {
          paths.forEach(function (pa) {
            document.cookie = nm + ex + '; path=' + pa;
            for (var i = 0; i < h.length - 1; i++) { var d = h.slice(i).join('.'); document.cookie = nm + ex + '; path=' + pa + '; domain=' + d; document.cookie = nm + ex + '; path=' + pa + '; domain=.' + d; }
            ['; secure', '; secure; samesite=none', '; partitioned; secure'].forEach(function (x) { document.cookie = nm + ex + '; path=' + pa + x; });
          });
        });
      }
    },
    local: storage(function () { return localStorage; }),
    session: storage(function () { return sessionStorage; })
  };
  function storage(get) {
    return {
      list: function () { var s = get(), r = []; for (var i = 0; i < s.length; i++) { var k = s.key(i); r.push([k, s.getItem(k)]); } return r; },
      set: function (k, v) { get().setItem(k, v); }, del: function (k) { get().removeItem(k); }
    };
  }
  function draw() {
    var b = p.body; b.textContent = '';
    var tabs = BZX.el('div', 'row');
    ['cookies', 'local', 'session'].forEach(function (k) { var t = BZX.el('button', 'k' + (k === tab ? ' a' : ''), T(k)); t.onclick = function () { tab = k; draw(); }; tabs.appendChild(t); });
    var sp = BZX.el('span'); sp.style.flex = '1'; tabs.appendChild(sp);
    b.appendChild(tabs);
    var s = stores[tab], items;
    try { items = s.list(); } catch (e) { b.appendChild(BZX.el('div', 'm', String(e))); return; }
    // "Dzēst visu" uzreiz augšā – ar vienu pogu (apstiprinājums lapā, nevis pārlūka dialogā)
    var cl = BZX.el('button', 'k', '🗑 ' + T('clear') + (items.length ? ' (' + items.length + ')' : '')); cl.style.color = '#ff8a8e'; cl.disabled = !items.length;
    cl.onclick = function () {
      if (cl.dataset.sure !== '1') { cl.dataset.sure = '1'; cl.textContent = T('sure2'); cl.style.background = '#5a1f24'; setTimeout(function () { if (cl.isConnected) { cl.dataset.sure = ''; cl.textContent = '🗑 ' + T('clear') + ' (' + items.length + ')'; cl.style.background = ''; } }, 4000); return; }
      items.forEach(function (i) { s.del(i[0]); }); report(items.length); draw();
    };
    tabs.appendChild(cl);
    if (tab === 'cookies') b.appendChild(BZX.el('div', 'm', T('note')));
    if (!items.length) b.appendChild(BZX.el('div', 'm', T('empty')));
    items.sort(function (a, c) { return a[0].localeCompare(c[0]); }).forEach(function (it) {
      var box = BZX.el('div'); box.style.cssText = 'border-top:1px solid #36363e;padding:6px 0';
      var top = BZX.el('div', 'row'); var n = BZX.el('b', '', it[0]); n.style.cssText = 'flex:1;word-break:break-all;font-size:12.5px'; top.appendChild(n);
      var cp = BZX.el('button', 'ib', '⧉'); cp.title = T('copy'); cp.onclick = function () { BZX.copy(v.value); BZX.toast(T('copied')); }; top.appendChild(cp);
      var js = null; try { js = /^\s*[\[{]/.test(it[1]) ? JSON.parse(it[1]) : null; } catch (e) { }
      if (js) { var pf = BZX.el('button', 'ib', '{ }'); pf.title = T('pretty'); pf.style.fontSize = '11px'; pf.onclick = function () { v.value = JSON.stringify(js, null, 2); v.rows = Math.min(18, v.value.split('\n').length + 1); }; top.appendChild(pf); }
      var del = BZX.el('button', 'ib', '🗑'); del.title = T('del'); del.style.color = '#ff8a8e'; del.onclick = function () { s.del(it[0]); report(1); draw(); }; top.appendChild(del);
      var v = BZX.el('textarea'); v.value = it[1]; v.rows = Math.min(10, Math.max(1, Math.ceil(it[1].length / 60), it[1].split('\n').length));
      v.onchange = function () { s.set(it[0], v.value); BZX.toast(T('save') + ' ✓'); };
      box.appendChild(top); box.appendChild(v); b.appendChild(box);
    });
    var add = BZX.el('div', 'row'); add.style.marginTop = '10px';
    var kn = BZX.el('input'); kn.placeholder = T('name'); var kv = BZX.el('input'); kv.placeholder = T('value');
    var ab = BZX.el('button', 'k a', T('add')); ab.onclick = function () { if (kn.value) { s.set(kn.value, kv.value); draw(); } };
    add.appendChild(kn); add.appendChild(kv); add.appendChild(ab); b.appendChild(add);
    var foot = BZX.el('div', 'row'); foot.style.marginTop = '8px';
    var ex = BZX.el('button', 'k', T('export')); ex.onclick = function () { var o = {}; items.forEach(function (i) { o[i[0]] = i[1]; }); BZX.copy(JSON.stringify(o, null, 2)); BZX.toast(T('copied')); };
    foot.appendChild(ex); b.appendChild(foot);
  }
  // Pēc dzēšanas: cik palika (sīkdatnes ar citu ceļu/domēnu vai HttpOnly lapa izdzēst nevar)
  function report(n) {
    if (tab !== 'cookies') { BZX.toast(T('del1') + ' ✓'); return; }
    var left = stores.cookies.list().length, before = left + n;
    BZX.toast(left && n > 1 ? T('left').replace('{0}', left) : T('del1') + ' ✓', 3200);
  }
  BZX.onAction('page-storage', function () { if (p) { p.close(); return; } p = BZX.panel(T('title') + ' · ' + location.hostname, function () { p = null; }, { w: '480px' }); draw(); });
})();
