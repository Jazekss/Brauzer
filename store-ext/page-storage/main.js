// Lapas krātuve: sīkdatnes (tās, ko redz lapas skripti), localStorage un sessionStorage – apskatīt, labot, dzēst, pievienot, eksportēt.
(function () {
  if (window.top !== window) return;
  var T = BZX.T({
    en: { title: 'Page storage', cookies: 'Cookies', local: 'localStorage', session: 'sessionStorage', add: 'Add', name: 'Name', value: 'Value', del: 'Delete', save: 'Save', export: 'Export JSON', copied: 'Copied', empty: 'Empty', note: 'HttpOnly cookies are hidden from pages and are not shown.', clear: 'Delete all', sure: 'Delete everything in {0}?' },
    lv: { title: 'Lapas krātuve', cookies: 'Sīkdatnes', local: 'localStorage', session: 'sessionStorage', add: 'Pievienot', name: 'Nosaukums', value: 'Vērtība', del: 'Dzēst', save: 'Saglabāt', export: 'Eksportēt JSON', copied: 'Nokopēts', empty: 'Tukšs', note: 'HttpOnly sīkdatnes lapai nav redzamas un šeit netiek rādītas.', clear: 'Dzēst visu', sure: 'Dzēst visu sadaļā {0}?' },
    ru: { title: 'Хранилище страницы', cookies: 'Cookies', local: 'localStorage', session: 'sessionStorage', add: 'Добавить', name: 'Имя', value: 'Значение', del: 'Удалить', save: 'Сохранить', export: 'Экспорт JSON', copied: 'Скопировано', empty: 'Пусто', note: 'HttpOnly cookies скрыты от страницы и здесь не показаны.', clear: 'Удалить всё', sure: 'Удалить всё в {0}?' },
    uk: { title: 'Сховище сторінки', cookies: 'Cookies', local: 'localStorage', session: 'sessionStorage', add: 'Додати', name: 'Назва', value: 'Значення', del: 'Видалити', save: 'Зберегти', export: 'Експорт JSON', copied: 'Скопійовано', empty: 'Порожньо', note: 'HttpOnly cookies приховані від сторінки й тут не показуються.', clear: 'Видалити все', sure: 'Видалити все в {0}?' },
    de: { title: 'Seitenspeicher', cookies: 'Cookies', local: 'localStorage', session: 'sessionStorage', add: 'Hinzufügen', name: 'Name', value: 'Wert', del: 'Löschen', save: 'Speichern', export: 'JSON exportieren', copied: 'Kopiert', empty: 'Leer', note: 'HttpOnly-Cookies sind für Seiten unsichtbar und werden hier nicht angezeigt.', clear: 'Alles löschen', sure: 'Alles in {0} löschen?' }
  });
  var p = null, tab = 'cookies';
  var stores = {
    cookies: {
      list: function () { return document.cookie ? document.cookie.split('; ').map(function (c) { var i = c.indexOf('='); return [decodeURIComponent(c.slice(0, i)), decodeURIComponent(c.slice(i + 1))]; }) : []; },
      set: function (k, v) { document.cookie = encodeURIComponent(k) + '=' + encodeURIComponent(v) + '; path=/; max-age=31536000'; },
      del: function (k) { var h = location.hostname.split('.'); for (var i = 0; i < h.length; i++) { var d = h.slice(i).join('.'); ['/', location.pathname].forEach(function (pa) { document.cookie = encodeURIComponent(k) + '=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=' + pa + '; domain=' + d; document.cookie = encodeURIComponent(k) + '=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=' + pa; }); } }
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
    b.appendChild(tabs);
    var s = stores[tab], items;
    try { items = s.list(); } catch (e) { b.appendChild(BZX.el('div', 'm', String(e))); return; }
    if (tab === 'cookies') b.appendChild(BZX.el('div', 'm', T('note')));
    if (!items.length) b.appendChild(BZX.el('div', 'm', T('empty')));
    items.sort(function (a, c) { return a[0].localeCompare(c[0]); }).forEach(function (it) {
      var box = BZX.el('div'); box.style.cssText = 'border-top:1px solid #36363e;padding:6px 0';
      var top = BZX.el('div', 'row'); var n = BZX.el('b', '', it[0]); n.style.cssText = 'flex:1;word-break:break-all;font-size:12.5px'; top.appendChild(n);
      var del = BZX.el('button', 'k', T('del')); del.onclick = function () { s.del(it[0]); draw(); }; top.appendChild(del);
      var v = BZX.el('textarea'); v.value = it[1]; v.rows = Math.min(4, Math.max(1, Math.ceil(it[1].length / 46)));
      v.onchange = function () { s.set(it[0], v.value); BZX.toast(T('save') + ' ✓'); };
      box.appendChild(top); box.appendChild(v); b.appendChild(box);
    });
    var add = BZX.el('div', 'row'); add.style.marginTop = '10px';
    var kn = BZX.el('input'); kn.placeholder = T('name'); var kv = BZX.el('input'); kv.placeholder = T('value');
    var ab = BZX.el('button', 'k a', T('add')); ab.onclick = function () { if (kn.value) { s.set(kn.value, kv.value); draw(); } };
    add.appendChild(kn); add.appendChild(kv); add.appendChild(ab); b.appendChild(add);
    var foot = BZX.el('div', 'row'); foot.style.marginTop = '8px';
    var ex = BZX.el('button', 'k', T('export')); ex.onclick = function () { var o = {}; items.forEach(function (i) { o[i[0]] = i[1]; }); BZX.copy(JSON.stringify(o, null, 2)); BZX.toast(T('copied')); };
    var cl = BZX.el('button', 'k', T('clear')); cl.style.color = '#ff8a8e';
    cl.onclick = function () { if (confirm(T('sure').replace('{0}', T(tab)))) { items.forEach(function (i) { s.del(i[0]); }); draw(); } };
    foot.appendChild(ex); foot.appendChild(cl); b.appendChild(foot);
  }
  BZX.onAction('page-storage', function () { if (p) { p.close(); return; } p = BZX.panel(T('title') + ' · ' + location.hostname, function () { p = null; }); draw(); });
})();
