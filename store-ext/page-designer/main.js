// Lapas dizainers: lietotāja CSS un JS katrai vietnei (piemērojas pats, kā Stylus), vizuālais dizaina režīms
// (izvēlies elementu → maini krāsas, atstarpes, fontus), lapas krāsu palete (viena krāsa mainās visur) un izmaiņu kopsavilkums.
// Lapā ieliek tikai <style> elementus un paneli Shadow DOM; lapas skriptus un DOM neaiztiek.
(function () {
  if (window.top !== window) return;
  var T = BZX.T({
    en: { title: 'Page designer', tDesign: 'Design', tPalette: 'Palette', tChanges: 'Changes', tStyles: 'Styles',
      pick: 'Pick element', picking: 'Click an element on the page · Esc – stop', noSel: 'Turn on «Pick element» and click an element on the page.',
      matches: '{0} elements', badSel: 'Invalid selector', scopeEl: 'This element', scopeCls: 'Same class', parent: 'Parent', child: 'First child',
      fColor: 'Text colour', fBg: 'Background', fSize: 'Font size', fWeight: 'Font weight', fLine: 'Line height', fFamily: 'Font', fMargin: 'Margin', fPadding: 'Padding',
      fRadius: 'Corner radius', fBorder: 'Border', fGap: 'Gap', fOpacity: 'Opacity', fWidth: 'Width', other: 'Other property', value: 'value', add: 'Add', reset: 'Reset',
      arrows: '↑/↓ in a field changes the number (Shift ×10, Alt ×0.1).',
      rescan: 'Rescan', palInfo: '{0} colours on the page', palHint: 'Click a colour and change it – it changes everywhere on the page.',
      uText: 'text', uBg: 'background', uBorder: 'border', uGrad: 'gradient', uShadow: 'shadow', uSvg: 'SVG', uOutline: 'outline', uVar: 'variable', uRule: 'CSS rule', highlight: 'Show on page',
      none: 'No changes yet.', imp: 'Add !important', copy: 'Copy CSS', saveStyle: 'Save as user style', download: 'Download .css', resetAll: 'Reset all',
      sure: 'Click again to confirm', copied: 'Copied', saved: 'Saved – applies on every visit to {0}', colors: 'Colours',
      here: 'On this page', others: 'Other sites', empty: 'No user styles yet.', newStyle: 'New style for {0}', name: 'Name', match: 'Sites',
      matchHint: 'example.com (with subdomains) · example.com/blog/* · several, comma-separated · * = all sites · /regex/',
      thisDomain: 'This domain', thisPage: 'This page', matchesNow: '✓ Applies to this page', notNow: 'Does not apply to this page', css: 'CSS', js: 'JavaScript', format: 'Format',
      jsHint: 'Runs in the page itself once the DOM is ready (like the site\'s own script), with access to the page\'s variables. On sites whose security policy (CSP) forbids inline scripts the JS is blocked – CSS still applies.',
      runNow: 'Run now', save: 'Save', cancel: 'Cancel', edit: 'Edit', del: 'Delete', on: 'On',
      jsPage: 'JS ran in the page', jsExt: 'JS ran in the extension world', jsBlocked: 'JS blocked by the page\'s CSP', jsErr: 'JS error: {0}',
      exp: 'Export all', imp2: 'Import', importOk: 'Imported {0}', importBad: 'Invalid JSON', untitled: 'Style', restored: 'Unsaved design changes restored' },
    lv: { title: 'Lapas dizainers', tDesign: 'Dizains', tPalette: 'Palete', tChanges: 'Izmaiņas', tStyles: 'Stili',
      pick: 'Izvēlēties elementu', picking: 'Klikšķini uz elementa lapā · Esc – beigt', noSel: 'Ieslēdz «Izvēlēties elementu» un klikšķini uz elementa lapā.',
      matches: '{0} elementi', badSel: 'Nederīgs selektors', scopeEl: 'Tikai šis', scopeCls: 'Visi ar šo klasi', parent: 'Vecāks', child: 'Pirmais bērns',
      fColor: 'Teksta krāsa', fBg: 'Fons', fSize: 'Fonta izmērs', fWeight: 'Fonta biezums', fLine: 'Rindas augstums', fFamily: 'Fonts', fMargin: 'Ārējā atstarpe', fPadding: 'Iekšējā atstarpe',
      fRadius: 'Stūru noapaļojums', fBorder: 'Apmale', fGap: 'Sprauga (gap)', fOpacity: 'Necaurredzamība', fWidth: 'Platums', other: 'Cita īpašība', value: 'vērtība', add: 'Pievienot', reset: 'Atiestatīt',
      arrows: '↑/↓ laukā maina skaitli (Shift ×10, Alt ×0,1).',
      rescan: 'Skenēt vēlreiz', palInfo: 'Lapā {0} krāsas', palHint: 'Klikšķini uz krāsas un nomaini to – tā mainās visā lapā.',
      uText: 'teksts', uBg: 'fons', uBorder: 'apmale', uGrad: 'gradients', uShadow: 'ēna', uSvg: 'SVG', uOutline: 'kontūra', uVar: 'mainīgais', uRule: 'CSS noteikums', highlight: 'Parādīt lapā',
      none: 'Izmaiņu vēl nav.', imp: 'Pievienot !important', copy: 'Kopēt CSS', saveStyle: 'Saglabāt kā lietotāja stilu', download: 'Lejupielādēt .css', resetAll: 'Atiestatīt visu',
      sure: 'Vēlreiz – apstiprināt', copied: 'Nokopēts', saved: 'Saglabāts – piemērosies katru reizi vietnē {0}', colors: 'Krāsas',
      here: 'Šajā lapā', others: 'Citas vietnes', empty: 'Lietotāja stilu vēl nav.', newStyle: 'Jauns stils vietnei {0}', name: 'Nosaukums', match: 'Vietnes',
      matchHint: 'example.com (ar apakšdomēniem) · example.com/blog/* · vairākas, atdalītas ar komatu · * = visas · /regex/',
      thisDomain: 'Šis domēns', thisPage: 'Šī lapa', matchesNow: '✓ Darbojas šajā lapā', notNow: 'Šajā lapā nedarbojas', css: 'CSS', js: 'JavaScript', format: 'Formatēt',
      jsHint: 'Izpildās pašā lapā, kad DOM gatavs (kā vietnes skripts), redz lapas mainīgos. Vietnēs, kuru drošības politika (CSP) aizliedz iekļautos skriptus, JS ir bloķēts – CSS darbojas vienmēr.',
      runNow: 'Palaist tagad', save: 'Saglabāt', cancel: 'Atcelt', edit: 'Labot', del: 'Dzēst', on: 'Ieslēgts',
      jsPage: 'JS izpildījās lapā', jsExt: 'JS izpildījās paplašinājuma vidē', jsBlocked: 'JS bloķēja lapas CSP', jsErr: 'JS kļūda: {0}',
      exp: 'Eksportēt visu', imp2: 'Importēt', importOk: 'Importēti {0}', importBad: 'Nederīgs JSON', untitled: 'Stils', restored: 'Atjaunotas nesaglabātās dizaina izmaiņas' },
    ru: { title: 'Дизайнер страниц', tDesign: 'Дизайн', tPalette: 'Палитра', tChanges: 'Изменения', tStyles: 'Стили',
      pick: 'Выбрать элемент', picking: 'Щёлкните элемент на странице · Esc – стоп', noSel: 'Включите «Выбрать элемент» и щёлкните элемент на странице.',
      matches: 'элементов: {0}', badSel: 'Неверный селектор', scopeEl: 'Только этот', scopeCls: 'Все с этим классом', parent: 'Родитель', child: 'Первый потомок',
      fColor: 'Цвет текста', fBg: 'Фон', fSize: 'Размер шрифта', fWeight: 'Насыщенность', fLine: 'Высота строки', fFamily: 'Шрифт', fMargin: 'Внешний отступ', fPadding: 'Внутренний отступ',
      fRadius: 'Скругление углов', fBorder: 'Рамка', fGap: 'Промежуток (gap)', fOpacity: 'Непрозрачность', fWidth: 'Ширина', other: 'Другое свойство', value: 'значение', add: 'Добавить', reset: 'Сбросить',
      arrows: '↑/↓ в поле меняет число (Shift ×10, Alt ×0,1).',
      rescan: 'Пересканировать', palInfo: 'Цветов на странице: {0}', palHint: 'Щёлкните цвет и измените его – он изменится на всей странице.',
      uText: 'текст', uBg: 'фон', uBorder: 'рамка', uGrad: 'градиент', uShadow: 'тень', uSvg: 'SVG', uOutline: 'контур', uVar: 'переменная', uRule: 'CSS-правило', highlight: 'Показать на странице',
      none: 'Изменений пока нет.', imp: 'Добавить !important', copy: 'Копировать CSS', saveStyle: 'Сохранить как стиль', download: 'Скачать .css', resetAll: 'Сбросить всё',
      sure: 'Ещё раз – подтвердить', copied: 'Скопировано', saved: 'Сохранено – применяется при каждом посещении {0}', colors: 'Цвета',
      here: 'На этой странице', others: 'Другие сайты', empty: 'Пользовательских стилей пока нет.', newStyle: 'Новый стиль для {0}', name: 'Название', match: 'Сайты',
      matchHint: 'example.com (с поддоменами) · example.com/blog/* · несколько через запятую · * = все · /regex/',
      thisDomain: 'Этот домен', thisPage: 'Эта страница', matchesNow: '✓ Действует на этой странице', notNow: 'На этой странице не действует', css: 'CSS', js: 'JavaScript', format: 'Форматировать',
      jsHint: 'Выполняется в самой странице, когда DOM готов (как скрипт сайта), видит переменные страницы. На сайтах, где политика безопасности (CSP) запрещает встроенные скрипты, JS блокируется – CSS работает всегда.',
      runNow: 'Запустить', save: 'Сохранить', cancel: 'Отмена', edit: 'Изменить', del: 'Удалить', on: 'Вкл.',
      jsPage: 'JS выполнен на странице', jsExt: 'JS выполнен в среде расширения', jsBlocked: 'JS заблокирован CSP страницы', jsErr: 'Ошибка JS: {0}',
      exp: 'Экспорт всех', imp2: 'Импорт', importOk: 'Импортировано: {0}', importBad: 'Неверный JSON', untitled: 'Стиль', restored: 'Несохранённые изменения дизайна восстановлены' },
    uk: { title: 'Дизайнер сторінок', tDesign: 'Дизайн', tPalette: 'Палітра', tChanges: 'Зміни', tStyles: 'Стилі',
      pick: 'Вибрати елемент', picking: 'Клацніть елемент на сторінці · Esc – стоп', noSel: 'Увімкніть «Вибрати елемент» і клацніть елемент на сторінці.',
      matches: 'елементів: {0}', badSel: 'Невірний селектор', scopeEl: 'Лише цей', scopeCls: 'Усі з цим класом', parent: 'Батьківський', child: 'Перший нащадок',
      fColor: 'Колір тексту', fBg: 'Тло', fSize: 'Розмір шрифту', fWeight: 'Товщина шрифту', fLine: 'Висота рядка', fFamily: 'Шрифт', fMargin: 'Зовнішній відступ', fPadding: 'Внутрішній відступ',
      fRadius: 'Заокруглення кутів', fBorder: 'Рамка', fGap: 'Проміжок (gap)', fOpacity: 'Непрозорість', fWidth: 'Ширина', other: 'Інша властивість', value: 'значення', add: 'Додати', reset: 'Скинути',
      arrows: '↑/↓ у полі змінює число (Shift ×10, Alt ×0,1).',
      rescan: 'Сканувати знову', palInfo: 'Кольорів на сторінці: {0}', palHint: 'Клацніть колір і змініть його – він зміниться на всій сторінці.',
      uText: 'текст', uBg: 'тло', uBorder: 'рамка', uGrad: 'градієнт', uShadow: 'тінь', uSvg: 'SVG', uOutline: 'контур', uVar: 'змінна', uRule: 'CSS-правило', highlight: 'Показати на сторінці',
      none: 'Змін поки немає.', imp: 'Додати !important', copy: 'Копіювати CSS', saveStyle: 'Зберегти як стиль', download: 'Завантажити .css', resetAll: 'Скинути все',
      sure: 'Ще раз – підтвердити', copied: 'Скопійовано', saved: 'Збережено – застосовується при кожному відвідуванні {0}', colors: 'Кольори',
      here: 'На цій сторінці', others: 'Інші сайти', empty: 'Користувацьких стилів поки немає.', newStyle: 'Новий стиль для {0}', name: 'Назва', match: 'Сайти',
      matchHint: 'example.com (з піддоменами) · example.com/blog/* · кілька через кому · * = усі · /regex/',
      thisDomain: 'Цей домен', thisPage: 'Ця сторінка', matchesNow: '✓ Діє на цій сторінці', notNow: 'На цій сторінці не діє', css: 'CSS', js: 'JavaScript', format: 'Форматувати',
      jsHint: 'Виконується в самій сторінці, коли DOM готовий (як скрипт сайту), бачить змінні сторінки. На сайтах, де політика безпеки (CSP) забороняє вбудовані скрипти, JS блокується – CSS працює завжди.',
      runNow: 'Запустити', save: 'Зберегти', cancel: 'Скасувати', edit: 'Змінити', del: 'Видалити', on: 'Увімк.',
      jsPage: 'JS виконано на сторінці', jsExt: 'JS виконано в середовищі розширення', jsBlocked: 'JS заблоковано CSP сторінки', jsErr: 'Помилка JS: {0}',
      exp: 'Експорт усіх', imp2: 'Імпорт', importOk: 'Імпортовано: {0}', importBad: 'Невірний JSON', untitled: 'Стиль', restored: 'Незбережені зміни дизайну відновлено' },
    de: { title: 'Seitendesigner', tDesign: 'Design', tPalette: 'Palette', tChanges: 'Änderungen', tStyles: 'Stile',
      pick: 'Element wählen', picking: 'Element auf der Seite anklicken · Esc – beenden', noSel: '«Element wählen» einschalten und ein Element auf der Seite anklicken.',
      matches: '{0} Elemente', badSel: 'Ungültiger Selektor', scopeEl: 'Nur dieses', scopeCls: 'Alle mit dieser Klasse', parent: 'Eltern', child: 'Erstes Kind',
      fColor: 'Textfarbe', fBg: 'Hintergrund', fSize: 'Schriftgröße', fWeight: 'Schriftstärke', fLine: 'Zeilenhöhe', fFamily: 'Schrift', fMargin: 'Außenabstand', fPadding: 'Innenabstand',
      fRadius: 'Eckenradius', fBorder: 'Rahmen', fGap: 'Abstand (gap)', fOpacity: 'Deckkraft', fWidth: 'Breite', other: 'Andere Eigenschaft', value: 'Wert', add: 'Hinzufügen', reset: 'Zurücksetzen',
      arrows: '↑/↓ im Feld ändert die Zahl (Shift ×10, Alt ×0,1).',
      rescan: 'Neu scannen', palInfo: '{0} Farben auf der Seite', palHint: 'Farbe anklicken und ändern – sie ändert sich auf der ganzen Seite.',
      uText: 'Text', uBg: 'Hintergrund', uBorder: 'Rahmen', uGrad: 'Verlauf', uShadow: 'Schatten', uSvg: 'SVG', uOutline: 'Kontur', uVar: 'Variable', uRule: 'CSS-Regel', highlight: 'Auf der Seite zeigen',
      none: 'Noch keine Änderungen.', imp: '!important hinzufügen', copy: 'CSS kopieren', saveStyle: 'Als Benutzerstil speichern', download: '.css herunterladen', resetAll: 'Alles zurücksetzen',
      sure: 'Nochmal – bestätigen', copied: 'Kopiert', saved: 'Gespeichert – gilt bei jedem Besuch von {0}', colors: 'Farben',
      here: 'Auf dieser Seite', others: 'Andere Websites', empty: 'Noch keine Benutzerstile.', newStyle: 'Neuer Stil für {0}', name: 'Name', match: 'Websites',
      matchHint: 'example.com (mit Subdomains) · example.com/blog/* · mehrere, kommagetrennt · * = alle · /regex/',
      thisDomain: 'Diese Domain', thisPage: 'Diese Seite', matchesNow: '✓ Gilt für diese Seite', notNow: 'Gilt nicht für diese Seite', css: 'CSS', js: 'JavaScript', format: 'Formatieren',
      jsHint: 'Läuft in der Seite selbst, sobald das DOM bereit ist (wie ein Skript der Website), mit Zugriff auf die Variablen der Seite. Auf Websites, deren Sicherheitsrichtlinie (CSP) Inline-Skripte verbietet, ist JS blockiert – CSS gilt immer.',
      runNow: 'Jetzt ausführen', save: 'Speichern', cancel: 'Abbrechen', edit: 'Bearbeiten', del: 'Löschen', on: 'An',
      jsPage: 'JS lief in der Seite', jsExt: 'JS lief in der Erweiterungsumgebung', jsBlocked: 'JS durch die CSP der Seite blockiert', jsErr: 'JS-Fehler: {0}',
      exp: 'Alle exportieren', imp2: 'Importieren', importOk: '{0} importiert', importBad: 'Ungültiges JSON', untitled: 'Stil', restored: 'Ungespeicherte Designänderungen wiederhergestellt' }
  });
  function F(k, a) { return T(k).replace('{0}', a); }
  var E = BZX.el, HOST = location.hostname || location.host || 'page', DE = document.documentElement;
  function attach(node) { (document.head || DE).appendChild(node); }
  function pageStyle(tag) { var s = document.createElement('style'); s.setAttribute('data-bz-keep', '1'); s.setAttribute('data-bzpd', tag); attach(s); return s; }

  // ======================= Lietotāja stili un skripti =======================
  var rules = [], styles = {}, jsState = {}, preview = null; // preview: {id, css, match} – rediģēšanas laikā
  function get(keys, cb) { try { chrome.storage.local.get(keys, function (r) { cb(r || {}); }); } catch (e) { cb({}); } }
  function put(o) { try { chrome.storage.local.set(o); } catch (e) { } }
  function saveRules() { put({ rules: rules }); }
  function uid() { return Date.now().toString(36) + Math.random().toString(36).slice(2, 6); }

  // Paraugs: "example.com" (ar apakšdomēniem), "*.example.com", "example.com/blog/*", "https://x.lv/*", "/regex/", "*"; vairāki – ar komatu vai jaunu rindu
  function matchOne(p, href) {
    p = p.trim(); if (!p) return false;
    if (p === '*') return true;
    var m = /^\/(.+)\/([a-z]*)$/.exec(p);
    if (m) { try { return new RegExp(m[1], m[2]).test(href); } catch (e) { return false; } }
    var host = location.hostname, hp = location.host;
    function glob(s) { return new RegExp('^' + s.replace(/[.+?^${}()|[\]\\]/g, '\\$&').replace(/\*/g, '.*') + '$', 'i'); }
    if (p.indexOf('/') < 0) {
      if (p.indexOf('*') < 0) { p = p.toLowerCase(); return host === p || hp === p || host.slice(-p.length - 1) === '.' + p; }
      return glob(p).test(host) || glob(p).test(hp);
    }
    var noProto = href.replace(/^[a-z]+:\/\//i, ''), noPort = noProto.replace(/^([^/:]+):\d+/, '$1');
    var g = glob(p);
    return [href, noProto, noPort].some(function (u) { return g.test(u) || g.test(u.replace(/[?#].*$/, '')); });
  }
  function matches(pat, href) { return (pat || '').split(/[,\n]+/).some(function (p) { return matchOne(p, href || location.href); }); }

  function applyCss() {
    var want = {};
    rules.forEach(function (r) {
      if (D.savedId === r.id) return;           // dizaina režīmā šo stilu nodrošina dzīvās izmaiņas
      var css = r.css, pat = r.match, on = r.on;
      if (preview && preview.id === r.id) { css = preview.css; pat = preview.match; on = true; }
      if (on && css && matches(pat)) want[r.id] = css;
    });
    if (preview && preview.id === '' && preview.css && matches(preview.match)) want['_new'] = preview.css;
    Object.keys(styles).forEach(function (id) { if (!(id in want)) { styles[id].remove(); delete styles[id]; } });
    Object.keys(want).forEach(function (id) {
      var s = styles[id] || (styles[id] = pageStyle('user'));
      if (s.textContent !== want[id]) s.textContent = want[id];
      if (!s.isConnected) attach(s);
    });
  }
  // lapas pašas stili ielādējas pēc mūsējiem – pārliekam savus uz beigām, lai uzvar vienādas specifitātes gadījumā
  function toEnd() { Object.keys(styles).forEach(function (id) { attach(styles[id]); }); if (live) attach(live); }

  // --- lietotāja JS ---
  // WebView2 (pārbaudīts Brauzer 0.2.23): <script>, ko satura skripts ieliek lapā, NEizpildās vispār (arī bez CSP), bet iekļautais
  // notikuma apstrādātājs (onclick atribūts) izpildās lapas pasaulē. Tāpēc atvienotam elementam (klikšķis neaiziet līdz lapai)
  // uzliekam onclick, kas jau lapas pasaulē izveido <script> ar lietotāja kodu – tas izpildās globāli kā vietnes paša skripts.
  // Ja lapas CSP iekļautos skriptus aizliedz, mēģinām paplašinājuma izolētajā pasaulē ar new Function – taču MV3 satura skriptos
  // eval ir aizliegts (arī WebView2), tāpēc praktiski tad ir «bloķēts»; CSS darbojas vienmēr.
  function runMain(code, name) {
    var wrapped = 'document.currentScript.setAttribute("data-r","1");try{\n' + code + '\n}catch(e){console.error(' + JSON.stringify('[' + T('title') + '] ' + name) +
      ',e);document.currentScript.setAttribute("data-e",String(e&&e.message||e))}';
    var d = document.createElement('div'), se = null;
    // sintaksi pārbauda lapas pasaulē ar Function (tikai kompilē, neizpilda); ja lapa aizliedz eval – izlaiž
    d.setAttribute('onclick', 'this.setAttribute("data-h","1");try{Function(' + JSON.stringify(code) + ')}catch(x){if(x instanceof SyntaxError){this.setAttribute("data-s",x.message);return}}var s=document.createElement("script"),n=document.querySelector("script[nonce]");if(n&&n.nonce)s.nonce=n.nonce;' +
      's.textContent=' + JSON.stringify(wrapped) + ';(document.head||document.documentElement).appendChild(s);s.remove();' +
      'this.setAttribute("data-r",s.getAttribute("data-r")||"");this.setAttribute("data-e",s.getAttribute("data-e")||"")');
    function onErr(e) { if (e.filename === location.href || !e.filename) se = e.message || 'SyntaxError'; }
    addEventListener('error', onErr, true);
    try { d.click(); } catch (e) { }
    removeEventListener('error', onErr, true);
    return { ran: d.getAttribute('data-r') === '1', err: d.getAttribute('data-e'), syntax: d.getAttribute('data-s') || (d.getAttribute('data-h') === '1' && d.getAttribute('data-r') !== '1' ? se : null) };
  }
  function runJs(r) {
    if (!r.js || !r.js.trim()) return;
    var m = runMain(r.js, r.name || '');
    if (m.ran) { jsState[r.id] = m.err ? { t: 'err', m: m.err } : { t: 'page' }; return; }
    if (m.syntax) { jsState[r.id] = { t: 'err', m: m.syntax }; return; }
    try { (new Function(r.js))(); jsState[r.id] = { t: 'ext' }; }
    catch (e) { jsState[r.id] = e instanceof EvalError || /unsafe-eval|Content Security/i.test(e.message) ? { t: 'blocked' } : { t: 'err', m: e.message }; }
  }
  function whenReady(fn) { if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', fn, { once: true }); else fn(); }

  get(['rules'], function (r) {
    rules = r.rules || [];
    applyCss();
    whenReady(function () { toEnd(); rules.forEach(function (x) { if (x.on && matches(x.match)) runJs(x); }); });
  });
  try {
    chrome.storage.onChanged.addListener(function (ch, area) {
      if (area === 'local' && ch.rules) { rules = ch.rules.newValue || []; applyCss(); if (p && tab === 'styles' && !editing) draw(); }
    });
  } catch (e) { }
  // vienas lapas lietotnes (SPA): adrese mainās bez ielādes – pārbaudām URL paraugus vēlreiz
  var lastHref = location.href;
  setInterval(function () { if (location.href !== lastHref) { lastHref = location.href; applyCss(); } }, 1000);

  // ======================= Dizaina režīms =======================
  var D = { pick: false, el: null, sel: '', scope: 'el', savedId: null };
  var design = {}, pal = {}, palData = null, live = null, palSel = null, imp = true;
  var p = null, tab = 'design', editing = null, ui = null, root, hostEl;

  function okCls(c) { return /^[a-zA-Z_][\w-]*$/.test(c) && !/^(css|sc|jsx|emotion|svelte|astro)-|(^|-)(active|hover|focus|open|show|visible|selected|current)$|^(is|has)-/.test(c) && !(/\d/.test(c) && /[a-z]\d|\d[a-z]/i.test(c) && c.length > 7 && /[A-Z]|\d{3}/.test(c)); }
  function okId(id) { if (!id || /\d{4,}|^\d|[:.]/.test(id)) return false; try { return document.querySelectorAll('#' + CSS.escape(id)).length === 1; } catch (e) { return false; } }
  function part(el) { return el.localName + [].filter.call(el.classList || [], okCls).slice(0, 3).map(function (c) { return '.' + CSS.escape(c); }).join(''); }
  function count(s) { try { return document.querySelectorAll(s).length; } catch (e) { return -1; } }
  // stabils selektors, kas atrod tieši šo elementu: #id, citādi tag.klase > ... ar :nth-of-type tikai kur vajag
  function uniqueSel(el) {
    if (el === document.body) return 'body'; if (el === DE) return 'html';
    if (okId(el.id)) return '#' + CSS.escape(el.id);
    var path = [], cur = el;
    for (var depth = 0; cur && cur.nodeType === 1 && depth < 12; depth++) {
      if (cur === document.body) { path.unshift('body'); break; }
      var pp = part(cur), par = cur.parentElement;
      if (par) {
        var tag = cur.localName, same = [].filter.call(par.children, function (s) { return s.localName === tag; });
        if (same.length > 1 && [].filter.call(par.children, function (s) { try { return s.matches(pp); } catch (e) { return false; } }).length > 1) pp += ':nth-of-type(' + (same.indexOf(cur) + 1) + ')';
      }
      path.unshift(pp);
      if (count(path.join(' > ')) === 1) return path.join(' > ');
      cur = par;
      if (cur && okId(cur.id)) { path.unshift('#' + CSS.escape(cur.id)); return path.join(' > '); }
    }
    return path.join(' > ');
  }
  function classSel(el) {
    var pp = part(el);
    if (pp !== el.localName) return pp;
    var par = el.parentElement; return par && par !== DE ? part(par) + ' > ' + el.localName : el.localName;
  }

  // --- izmaiņu CSS ---
  function changed() { renderLive(); saveDraft(); }
  // Atslēga: selektors vai "@media a\u0002@media b\u0001selektors". Vērtība {v, imp}: imp 'auto' = pēc lietotāja izvēles,
  // true/false = kā lapas oriģinālajā noteikumā (tos pārrakstām ar to pašu selektoru BEZ !important, lai kaskāde paliek lapas)
  function collect(noUncovered) {
    var out = {}, order = [];
    function set(key, prop, val, imp) { if (!out[key]) { out[key] = {}; order.push(key); } out[key][prop] = { v: val, imp: imp }; }
    if (palData) {
      Object.keys(pal).forEach(function (k) {
        var c = palData.cols[k]; if (!c) return;
        c.vars.forEach(function (v) { set((v.media.length ? v.media.join('\u0002') + '\u0001' : '') + v.sel, v.name, mapAuthored(v.val), v.imp); });
      });
      Object.keys(pal).forEach(function (k) {
        var c = palData.cols[k]; if (!c || (noUncovered && !c.cov)) return;
        c.uses.forEach(function (u) { if (!u.covered) set(selFor(u), u.prop, mapColors(u.orig), 'auto'); });
      });
    }
    Object.keys(design).forEach(function (sel) { Object.keys(design[sel]).forEach(function (pr) { set(sel, pr, design[sel][pr], 'auto'); }); });
    return { map: out, order: order };
  }
  function toCss(important, header, noUncovered) {
    var c = collect(noUncovered), lines = header ? ['/* ' + T('title') + ' · ' + HOST + ' · ' + new Date().toISOString().slice(0, 10) + ' */', ''] : [];
    c.order.forEach(function (key) {
      var parts = key.split('\u0001'), sel = parts.pop(), media = parts.length ? parts[0].split('\u0002') : [], pad = '';
      media.forEach(function (m) { lines.push(pad + m + ' {'); pad += '  '; });
      lines.push(pad + sel + ' {');
      Object.keys(c.map[key]).forEach(function (pr) { var d = c.map[key][pr], im = d.imp === 'auto' ? important : d.imp; lines.push(pad + '  ' + pr + ': ' + d.v + (im ? ' !important' : '') + ';'); });
      lines.push(pad + '}');
      media.forEach(function () { pad = pad.slice(2); lines.push(pad + '}'); });
      lines.push('');
    });
    return lines.join('\n').trim();
  }
  var covSig = '';
  function renderLive() {
    if (!live) live = pageStyle('live');
    if (!live.isConnected) attach(live);
    if (palData) {
      // kuri elementi jau pārkrāsojas no lapas noteikumu pārrakstīšanas – tiem atsevišķs elementa noteikums nav vajadzīgs
      var sig = Object.keys(pal).sort().join(',');
      if (sig !== covSig) { covSig = sig; palData.list.forEach(function (c) { c.cov = false; }); }
      var todo = Object.keys(pal).map(function (k) { return palData.cols[k]; }).filter(function (c) { return c && !c.cov; });
      if (todo.length) {
        live.textContent = toCss(true, false, true);
        todo.forEach(function (c) { c.uses.forEach(function (u) { u.covered = getComputedStyle(u.el).getPropertyValue(u.prop) !== u.orig; }); c.cov = true; });
      }
    }
    live.textContent = toCss(true);
  }
  var draftT;
  function saveDraft() {
    clearTimeout(draftT);
    draftT = setTimeout(function () { var o = {}; o['draft:' + HOST] = Object.keys(design).length || Object.keys(pal).length ? { design: design, pal: pal, savedId: D.savedId } : null; put(o); }, 400);
  }

  // --- krāsas ---
  var COL_RE = /(?:rgba?|hsla?|hwb|lab|lch|oklab|oklch|color)\([^()]*\)/g;
  function hex2(n) { return (Math.round(n) | 256).toString(16).slice(1); }
  function parse(tok) { // → {key, rgb:[r,g,b], a} vai null (caurspīdīgs)
    if (/^rgba?\(/.test(tok)) {
      var m = tok.match(/-?[\d.]+%?/g); if (!m || m.length < 3) return null;
      var a = m.length > 3 ? (/%$/.test(m[3]) ? parseFloat(m[3]) / 100 : +m[3]) : 1; if (a === 0) return null;
      var rgb = m.slice(0, 3).map(function (x) { return +parseFloat(x); });
      return { key: '#' + rgb.map(hex2).join('') + (a < 1 ? hex2(a * 255) : ''), rgb: rgb, a: a };
    }
    if (/\/\s*0\s*\)$/.test(tok)) return null;
    return { key: tok, rgb: null, a: 1 };
  }
  var probe;
  function normAny(v) { // jebkura CSS krāsas vērtība (#0af, hsl, nosaukums) → parse(); ne-krāsa → null
    if (!probe) { probe = E('i'); probe.style.display = 'none'; BZX.root().appendChild(probe); }
    probe.style.color = ''; probe.style.color = v;
    if (!probe.style.color || /var\(|currentcolor|inherit|initial|unset/i.test(v)) return null;
    var c = getComputedStyle(probe).color; return c ? parse(c) : null;
  }
  function newColor(old, nv) { // jaunā krāsa, saglabājot sākotnējo caurspīdīgumu
    var n = /^#[0-9a-f]{6}$/i.test(nv) && old && old.a < 1 ? 'rgba(' + [1, 3, 5].map(function (i) { return parseInt(nv.substr(i, 2), 16); }).join(', ') + ', ' + (+old.a.toFixed(3)) + ')' : nv;
    return n;
  }
  function mapColors(str) { return str.replace(COL_RE, function (t) { var c = parse(t); return c && pal[c.key] ? newColor(c, pal[c.key]) : t; }); }
  var AUTH_RE = /#[0-9a-fA-F]{3,8}\b|(?:rgba?|hsla?|hwb|lab|lch|oklab|oklch|color)\([^()]*\)|\b(?:white|black)\b/g, normCache = {};
  function normC(t) { return t in normCache ? normCache[t] : (normCache[t] = normAny(t)); }
  var MAP_RE = new RegExp('url\\([^)]*\\)|' + AUTH_RE.source, 'g'); // url(#id) nav krāsa
  function mapAuthored(v) { return v.replace(MAP_RE, function (t) { if (/^url\(/.test(t)) return t; var c = normC(t); return c && pal[c.key] ? newColor(c, pal[c.key]) : t; }); }
  function ownText(el) { for (var n = el.firstChild; n; n = n.nextSibling) if (n.nodeType === 3 && n.data.trim()) return true; return /^(input|textarea|select|button)$/.test(el.localName); }

  function scan() {
    if (live) live.disabled = true;                 // skenējam sākotnējo lapu, ne mūsu izmaiņas
    var cols = {}, idx = {}, els = document.querySelectorAll('html, body, body *'), n = Math.min(els.length, 6000);
    function use(el, prop, val, kind, single) {
      var k = prop + '|' + val; (idx[k] || (idx[k] = new Set())).add(el);
      if (single === false) return;
      var toks = val.match(COL_RE) || [], seen = {};
      toks.forEach(function (t) {
        var c = parse(t); if (!c || seen[c.key]) return; seen[c.key] = 1;
        var o = cols[c.key] || (cols[c.key] = { key: c.key, c: c, n: 0, kinds: {}, uses: [], vars: [] });
        o.n++; o.kinds[kind] = (o.kinds[kind] || 0) + 1; o.uses.push({ el: el, prop: prop, orig: val });
      });
    }
    for (var i = 0; i < n; i++) {
      var el = els[i]; if (el === hostEl || /^(script|style|link|meta|head|title|noscript|template|br)$/.test(el.localName)) continue;
      var cs = getComputedStyle(el); if (cs.display === 'none') continue;
      use(el, 'color', cs.color, 'uText', ownText(el) ? undefined : false);
      if (cs.backgroundColor !== 'rgba(0, 0, 0, 0)') use(el, 'background-color', cs.backgroundColor, 'uBg');
      ['top', 'right', 'bottom', 'left'].forEach(function (s) {
        if (parseFloat(cs['border-' + s + '-width']) > 0 && cs['border-' + s + '-style'] !== 'none') use(el, 'border-' + s + '-color', cs['border-' + s + '-color'], 'uBorder');
      });
      if (cs.outlineStyle !== 'none' && parseFloat(cs.outlineWidth) > 0) use(el, 'outline-color', cs.outlineColor, 'uOutline');
      if (/gradient/.test(cs.backgroundImage)) use(el, 'background-image', cs.backgroundImage, 'uGrad');
      if (cs.boxShadow !== 'none') use(el, 'box-shadow', cs.boxShadow, 'uShadow');
      if (cs.textShadow !== 'none') use(el, 'text-shadow', cs.textShadow, 'uShadow');
      if (el instanceof SVGElement) {
        if (/^(rgb|color|ok|hsl|lab|lch|hwb)/.test(cs.fill)) use(el, 'fill', cs.fill, 'uSvg');
        if (/^(rgb|color|ok|hsl|lab|lch|hwb)/.test(cs.stroke)) use(el, 'stroke', cs.stroke, 'uSvg');
      }
    }
    // lapas CSS noteikumi (tikai tās pašas izcelsmes lapas stili; citu domēnu – CSSOM nedod): katra deklarācija ar krāsu
    // tiek pārrakstīta ar autora selektoru un @media – tā mainās arī :hover, :visited, mainīgie un citi stāvokļi
    var seen = {};
    function walk(rs, media) {
      [].forEach.call(rs, function (r) {
        if (r.media && r.cssRules) { walk(r.cssRules, media.concat('@media ' + r.media.mediaText)); return; }
        if (!r.selectorText && r.cssRules) { if (r.conditionText != null) walk(r.cssRules, media.concat('@supports ' + r.conditionText)); else walk(r.cssRules, media); return; }
        if (!r.style || !r.selectorText) return;
        for (var j = 0; j < r.style.length; j++) {
          var nm = r.style[j], v = r.style.getPropertyValue(nm); if (!v) continue;
          var toks = v.replace(/url\([^)]*\)/g, '').match(AUTH_RE); if (!toks) continue;
          var id = media.join('|') + r.selectorText + nm; if (seen[id]) continue; seen[id] = 1;
          var done = {};
          toks.forEach(function (t) {
            var c = normC(t); if (!c || done[c.key]) return; done[c.key] = 1;
            var o = cols[c.key] || (cols[c.key] = { key: c.key, c: c, n: 0, kinds: {}, uses: [], vars: [] });
            o.vars.push({ media: media, sel: r.selectorText.trim(), name: nm, val: v.trim(), imp: r.style.getPropertyPriority(nm) === 'important' });
            var kd = nm.indexOf('--') === 0 ? 'uVar' : 'uRule'; o.kinds[kd] = (o.kinds[kd] || 0) + 1;
          });
        }
      });
    }
    [].forEach.call(document.styleSheets, function (sh) {
      var rs; try { rs = sh.cssRules; } catch (e) { return; }
      if (!rs || sh.disabled || sh.ownerNode && sh.ownerNode.getAttribute && sh.ownerNode.getAttribute('data-bzpd')) return;
      walk(rs, sh.media && sh.media.mediaText && sh.media.mediaText !== 'all' ? ['@media ' + sh.media.mediaText] : []);
    });
    if (live) live.disabled = false;
    palData = { cols: cols, idx: idx, list: Object.keys(cols).map(function (k) { return cols[k]; }).sort(function (a, b) { return (b.n - a.n) || (b.vars.length - a.vars.length); }), cache: {} };
    covSig = '';
  }
  // selektors krāsas lietojumam: klases selektors, ja visi tā elementi lieto tieši to pašu vērtību, citādi unikālais
  function selFor(u) {
    if (u.sel) return u.sel;
    var cand = classSel(u.el), key = cand + '|' + u.prop + '|' + u.orig, ok = palData.cache[key];
    if (ok == null) {
      var set = palData.idx[u.prop + '|' + u.orig];
      try { var m = document.querySelectorAll(cand); ok = m.length > 0 && [].every.call(m, function (x) { return set && set.has(x) || x.matches(':hover,:focus,:focus-within,:active'); }); } catch (e) { ok = false; }
      palData.cache[key] = ok;
    }
    return (u.sel = ok ? cand : uniqueSel(u.el));
  }

  // --- izcelšana lapā ---
  var boxes = [], hoverBox, selBox, label, raf = 0, shown = [];
  function mkBox(c, bg) { var b = E('div'); b.style.cssText = 'position:fixed;pointer-events:none;z-index:1;border:2px solid ' + c + ';background:' + bg + ';border-radius:2px;display:none;transition:none'; root.appendChild(b); return b; }
  function place(b, el) {
    if (!el || !el.isConnected) { b.style.display = 'none'; return null; }
    var r = el.getBoundingClientRect();
    b.style.display = 'block'; b.style.left = r.left - 2 + 'px'; b.style.top = r.top - 2 + 'px'; b.style.width = r.width + 4 + 'px'; b.style.height = r.height + 4 + 'px';
    return r;
  }
  var hoverEl = null;
  function frame() {
    raf = 0;
    if (!p) return;
    var r = place(hoverBox, D.pick ? hoverEl : null);
    if (r && hoverEl) {
      label.style.display = 'block'; label.textContent = part(hoverEl) + '  ' + Math.round(r.width) + '×' + Math.round(r.height);
      label.style.left = Math.max(0, r.left) + 'px'; label.style.top = (r.top > 24 ? r.top - 24 : r.bottom + 4) + 'px';
    } else label.style.display = 'none';
    place(selBox, D.el);
    shown.forEach(function (el, i) { place(boxes[i] || (boxes[i] = mkBox('#f2a93b', 'rgba(242,169,59,.12)')), el); });
    for (var i = shown.length; i < boxes.length; i++) boxes[i].style.display = 'none';
    if (D.pick || D.el || shown.length) raf = requestAnimationFrame(frame);
  }
  function redraw() { if (!raf) raf = requestAnimationFrame(frame); }
  function showMany(list) { shown = [].slice.call(list || [], 0, 60); redraw(); }

  function isOurs(e) { var t = e.composedPath ? e.composedPath()[0] : e.target; return t === hostEl || (hostEl && hostEl.contains(t)) || (root && root.contains && root.contains(t)); }
  function onMove(e) { if (isOurs(e)) { hoverEl = null; redraw(); return; } var t = e.target; if (t && t.nodeType === 1 && t !== hoverEl) { hoverEl = t; redraw(); } }
  function block(e) {
    if (isOurs(e)) return;
    e.preventDefault(); e.stopImmediatePropagation();
    if (e.type === 'click' && e.target && e.target.nodeType === 1) select(e.target);
  }
  function onKey(e) { if (e.key === 'Escape' && D.pick) { e.preventDefault(); e.stopImmediatePropagation(); setPick(false); } }
  var EVS = ['click', 'mousedown', 'mouseup', 'pointerdown', 'pointerup', 'dblclick', 'auxclick', 'contextmenu', 'touchstart', 'touchend'];
  function setPick(on) {
    if (D.pick === on) return; D.pick = on;
    var f = on ? addEventListener : removeEventListener;
    f('mousemove', onMove, true); f('keydown', onKey, true);
    EVS.forEach(function (t) { f(t, block, { capture: true, passive: false }); });
    if (!on) hoverEl = null;
    redraw(); if (tab === 'design') draw();
  }
  function select(el) {
    D.el = el; D.sel = D.scope === 'cls' ? classSel(el) : uniqueSel(el);
    showMany(D.scope === 'cls' ? document.querySelectorAll(D.sel) : []);
    tab = 'design'; draw();
  }

  // --- panelis ---
  var FIELDS = [
    ['color', 'fColor', 'color'], ['background-color', 'fBg', 'color'], ['font-size', 'fSize'], ['font-weight', 'fWeight', ['100', '200', '300', '400', '500', '600', '700', '800', '900']],
    ['line-height', 'fLine'], ['font-family', 'fFamily'], ['margin', 'fMargin'], ['padding', 'fPadding'], ['border-radius', 'fRadius'], ['border', 'fBorder'],
    ['gap', 'fGap'], ['opacity', 'fOpacity'], ['width', 'fWidth']
  ];
  function cssCol(v) { var c = parse(v); return c && c.rgb ? '#' + c.rgb.map(hex2).join('') : '#000000'; }
  function computed(el, prop) {
    var cs = getComputedStyle(el);
    if (prop === 'margin' || prop === 'padding') return ['top', 'right', 'bottom', 'left'].map(function (s) { return cs[prop + '-' + s]; }).join(' ').replace(/^(\S+) \1 \1 \1$/, '$1').replace(/^(\S+) (\S+) \1 \2$/, '$1 $2');
    if (prop === 'border-radius') return [cs.borderTopLeftRadius, cs.borderTopRightRadius, cs.borderBottomRightRadius, cs.borderBottomLeftRadius].join(' ').replace(/^(\S+) \1 \1 \1$/, '$1');
    if (prop === 'border') return cs.borderTopWidth + ' ' + cs.borderTopStyle + ' ' + cs.borderTopColor;
    if (prop === 'gap') return cs.rowGap === cs.columnGap ? cs.rowGap : cs.rowGap + ' ' + cs.columnGap;
    return cs.getPropertyValue(prop);
  }
  function setProp(prop, val) {
    var s = D.sel; if (!s) return;
    if (val === '' || val == null) { if (design[s]) { delete design[s][prop]; if (!Object.keys(design[s]).length) delete design[s]; } }
    else (design[s] || (design[s] = {}))[prop] = val;
    changed();
  }
  // ↑/↓ maina skaitli zem kursora (vai visus), Shift ×10, Alt ×0.1
  function nudge(inp) {
    inp.addEventListener('keydown', function (e) {
      if (e.key !== 'ArrowUp' && e.key !== 'ArrowDown') return;
      var d = (e.key === 'ArrowUp' ? 1 : -1) * (e.shiftKey ? 10 : e.altKey ? 0.1 : 1), v = inp.value, pos = inp.selectionStart, re = /-?\d*\.?\d+/g, m, hit = null;
      while ((m = re.exec(v))) if (pos >= m.index && pos <= m.index + m[0].length) { hit = m; break; }
      if (!/\d/.test(v)) return;
      e.preventDefault();
      function f(n) { return String(+(+n + d).toFixed(2)); }
      inp.value = hit ? v.slice(0, hit.index) + f(hit[0]) + v.slice(hit.index + hit[0].length) : v.replace(/-?\d*\.?\d+/g, f);
      if (hit) { var np = hit.index + f(hit[0]).length; inp.setSelectionRange(np, np); }
      inp.dispatchEvent(new Event('input'));
    });
  }
  function sureBtn(btn, label, fn) {
    btn.onclick = function () {
      if (btn.dataset.sure !== '1') { btn.dataset.sure = '1'; btn.textContent = T('sure'); setTimeout(function () { if (btn.isConnected) { btn.dataset.sure = ''; btn.textContent = label; } }, 4000); return; }
      fn();
    };
  }
  function grow(b) { var s = E('span'); s.style.flex = '1'; b.appendChild(s); }

  function draw() {
    if (!p) return;
    var b = p.body; b.textContent = '';
    var tabs = E('div', 'row tabs');
    [['design', 'tDesign'], ['palette', 'tPalette'], ['changes', 'tChanges'], ['styles', 'tStyles']].forEach(function (t) {
      var n = t[0] === 'changes' ? Object.keys(collect().map).length : t[0] === 'styles' ? rules.filter(function (r) { return r.on && matches(r.match); }).length : 0;
      var x = E('button', 'k' + (tab === t[0] ? ' a' : ''), T(t[1]) + (n ? ' · ' + n : '')); x.onclick = function () { tab = t[0]; editing = null; preview = null; applyCss(); if (tab !== 'design') showMany([]); draw(); }; tabs.appendChild(x);
    });
    b.appendChild(tabs);
    ({ design: drawDesign, palette: drawPalette, changes: drawChanges, styles: drawStyles })[tab](b);
  }

  function drawDesign(b) {
    var top = E('div', 'row');
    var pk = E('button', 'k' + (D.pick ? ' a' : ''), '⌖ ' + T('pick')); pk.onclick = function () { setPick(!D.pick); };
    top.appendChild(pk); b.appendChild(top);
    if (D.pick) b.appendChild(E('div', 'm', T('picking')));
    if (!D.el || !D.el.isConnected) { D.el = null; if (!D.pick) b.appendChild(E('div', 'm', T('noSel'))); return; }
    var el = D.el;
    // selektors (labojams) + elementu skaits
    var sr = E('div', 'row'); var si = E('input'); si.value = D.sel; si.style.fontFamily = 'Consolas,monospace';
    var cnt = E('span', 'm'); cnt.style.whiteSpace = 'nowrap';
    function upd() { var c = count(si.value); cnt.textContent = c < 0 ? T('badSel') : F('matches', c); cnt.style.color = c < 0 ? '#ff8a8e' : ''; }
    si.oninput = function () { upd(); if (count(si.value) > 0) { D.sel = si.value; showMany(D.scope === 'cls' || count(si.value) > 1 ? document.querySelectorAll(si.value) : []); } };
    si.onchange = function () { if (count(si.value) > 0) drawFields(); };
    upd(); sr.appendChild(si); sr.appendChild(cnt); b.appendChild(sr);
    var sc = E('div', 'row');
    [['el', 'scopeEl'], ['cls', 'scopeCls']].forEach(function (o) {
      var x = E('button', 'k' + (D.scope === o[0] ? ' a' : ''), T(o[1])); x.onclick = function () { D.scope = o[0]; select(el); }; sc.appendChild(x);
    });
    grow(sc);
    var up = E('button', 'ib', '⤴'); up.title = T('parent'); up.onclick = function () { if (el.parentElement && el.parentElement !== DE) select(el.parentElement); };
    var dn = E('button', 'ib', '⤵'); dn.title = T('child'); dn.onclick = function () { if (el.firstElementChild) select(el.firstElementChild); };
    sc.appendChild(up); sc.appendChild(dn); b.appendChild(sc);
    var box = E('div'); b.appendChild(box);
    function drawFields() {
      box.textContent = '';
      var g = E('div', 'g'), cur = design[D.sel] || {};
      FIELDS.forEach(function (f) {
        var prop = f[0], lab = E('label', '', T(f[1])); lab.title = prop; if (cur[prop]) lab.className = 'chg';
        var cell = E('div', 'row'); cell.style.margin = '0';
        var val = cur[prop] || computed(el, prop), inp, ci;
        if (f[2] === 'color' && !cur[prop]) { var pc = parse(val); val = !pc ? 'transparent' : pc.rgb ? pc.key.toUpperCase() : val; }
        if (Array.isArray(f[2])) {
          inp = E('select'); f[2].forEach(function (o) { var op = E('option', '', o); inp.appendChild(op); });
          inp.value = String(val).trim(); inp.onchange = function () { setProp(prop, inp.value); lab.className = 'chg'; };
          cell.appendChild(inp);
        } else {
          if (f[2] === 'color') {
            ci = E('input'); ci.type = 'color'; ci.className = 'sw'; ci.value = cssCol(val);
            ci.oninput = function () { inp.value = ci.value.toUpperCase(); setProp(prop, inp.value); lab.className = 'chg'; };
            cell.appendChild(ci);
          }
          inp = E('input'); inp.value = val; nudge(inp);
          inp.oninput = function () { setProp(prop, inp.value.trim()); lab.className = inp.value.trim() ? 'chg' : ''; if (ci && f[2] === 'color') ci.value = cssCol(normAny(inp.value) ? getComputedStyle(probe).color : ''); };
          cell.appendChild(inp);
        }
        var rs = E('button', 'ib', '↺'); rs.title = T('reset'); rs.onclick = function () { setProp(prop, ''); drawFields(); };
        rs.style.visibility = cur[prop] ? '' : 'hidden'; cell.appendChild(rs);
        g.appendChild(lab); g.appendChild(cell);
      });
      box.appendChild(g);
      // brīva īpašība
      var o = E('div', 'row'); o.style.marginTop = '8px';
      var on = E('input'); on.placeholder = T('other'); on.setAttribute('list', 'bzpd-props');
      var ov = E('input'); ov.placeholder = T('value'); nudge(ov);
      on.onchange = function () { if (on.value && !ov.value) ov.value = getComputedStyle(el).getPropertyValue(on.value.trim()); };
      var oa = E('button', 'k', T('add')); oa.onclick = function () { if (on.value.trim() && ov.value.trim()) { setProp(on.value.trim().toLowerCase(), ov.value.trim()); drawFields(); } };
      o.appendChild(on); o.appendChild(ov); o.appendChild(oa); box.appendChild(o);
      // pārējās šī selektora izmaiņas (ne no saraksta)
      Object.keys(cur).forEach(function (pr) {
        if (FIELDS.some(function (f) { return f[0] === pr; })) return;
        var r = E('div', 'row'); var t = E('code', '', pr + ': ' + cur[pr]); t.style.flex = '1'; r.appendChild(t);
        var x = E('button', 'ib', '✕'); x.onclick = function () { setProp(pr, ''); drawFields(); }; r.appendChild(x); box.appendChild(r);
      });
      box.appendChild(E('div', 'm', T('arrows')));
    }
    drawFields();
  }

  function drawPalette(b) {
    if (!palData) scan();
    var top = E('div', 'row');
    var info = E('span', 'm', F('palInfo', palData.list.length)); info.style.flex = '1'; top.appendChild(info);
    var rs = E('button', 'k', '⟳ ' + T('rescan')); rs.onclick = function () { scan(); palSel = null; renderLive(); draw(); }; top.appendChild(rs);
    b.appendChild(top); b.appendChild(E('div', 'm', T('palHint')));
    var grid = E('div', 'pal'); b.appendChild(grid);
    var ed = E('div'); b.appendChild(ed);
    palData.list.slice(0, 80).forEach(function (c) {
      var s = E('button', 'chip' + (palSel === c.key ? ' on' : '')); var vn = c.vars.filter(function (v) { return v.name.indexOf('--') === 0; }).map(function (v) { return v.name; });
      s.title = c.key + ' · ' + c.n + (vn.length ? ' · ' + vn.join(' ') : '');
      var old = c.c.rgb ? 'rgba(' + c.c.rgb.join(',') + ',' + c.c.a + ')' : c.key;
      s.style.background = pal[c.key] ? 'linear-gradient(135deg,' + old + ' 50%,' + pal[c.key] + ' 50%)' : old;
      if (vn.length) s.appendChild(E('i', '', '--'));
      s.onclick = function () { palSel = c.key; draw(); };
      grid.appendChild(s);
    });
    var c = palSel && palData.cols[palSel]; if (!c) { showMany([]); return; }
    ed.className = 'card';
    var r = E('div', 'row');
    var ci = E('input'); ci.type = 'color'; ci.className = 'sw'; ci.value = pal[c.key] && /^#[0-9a-f]{6}$/i.test(pal[c.key]) ? pal[c.key] : c.c.rgb ? '#' + c.c.rgb.map(hex2).join('') : '#000000';
    var ti = E('input'); ti.value = pal[c.key] || (c.c.rgb ? c.key.slice(0, 7).toUpperCase() : c.key);
    function setCol(v) { if (v && v.toLowerCase() !== c.key.slice(0, 7)) pal[c.key] = v; else delete pal[c.key]; changed(); }
    ci.oninput = function () { ti.value = ci.value.toUpperCase(); setCol(ci.value); };
    ti.onchange = function () { setCol(ti.value.trim()); draw(); };
    var rb = E('button', 'ib', '↺'); rb.title = T('reset'); rb.onclick = function () { delete pal[c.key]; changed(); draw(); };
    r.appendChild(ci); r.appendChild(ti); r.appendChild(rb); ed.appendChild(r);
    var k = Object.keys(c.kinds).map(function (x) { return T(x) + ' ' + c.kinds[x]; }).join(' · ');
    ed.appendChild(E('div', 'm', c.key + ' — ' + k));
    if (c.vars.length) { var vl = E('div', 'm', c.vars.slice(0, 8).map(function (v) { return v.sel + ' { ' + v.name + ' }'; }).join('\n') + (c.vars.length > 8 ? '\n…' : '')); vl.style.whiteSpace = 'pre-wrap'; vl.style.fontFamily = 'Consolas,monospace'; ed.appendChild(vl); }
    var hl = E('button', 'k', '◎ ' + T('highlight')); hl.onclick = function () { showMany(c.uses.map(function (u) { return u.el; }).filter(function (e, i, a) { return a.indexOf(e) === i; })); };
    ed.appendChild(hl);
  }

  function drawChanges(b) {
    var c = collect(), dsels = Object.keys(design), pk = Object.keys(pal);
    if (!c.order.length) { b.appendChild(E('div', 'm', T('none'))); return; }
    if (pk.length) {
      b.appendChild(E('div', 'sub', T('colors')));
      pk.forEach(function (k) {
        var r = E('div', 'row'), o = palData && palData.cols[k];
        var a = E('span', 'dot'); a.style.background = o && o.c.rgb ? 'rgba(' + o.c.rgb.join(',') + ',' + o.c.a + ')' : k;
        var z = E('span', 'dot'); z.style.background = pal[k];
        r.appendChild(a); r.appendChild(E('span', 'm', '→')); r.appendChild(z);
        var t = E('code', '', k + ' → ' + pal[k] + (o ? '  (' + (o.uses.length + o.vars.length) + ')' : '')); t.style.flex = '1'; r.appendChild(t);
        var x = E('button', 'ib', '✕'); x.title = T('reset'); x.onclick = function () { delete pal[k]; changed(); draw(); }; r.appendChild(x);
        b.appendChild(r);
      });
    }
    dsels.forEach(function (sel) {
      var h = E('div', 'sub', sel); h.style.fontFamily = 'Consolas,monospace'; h.style.cursor = 'pointer';
      h.onmouseenter = function () { try { showMany(document.querySelectorAll(sel)); } catch (e) { } };
      h.onmouseleave = function () { showMany([]); };
      b.appendChild(h);
      Object.keys(design[sel]).forEach(function (pr) {
        var r = E('div', 'row'); r.style.margin = '1px 0 1px 10px';
        var t = E('code', '', pr + ': ' + design[sel][pr]); t.style.flex = '1'; r.appendChild(t);
        var x = E('button', 'ib', '✕'); x.title = T('reset'); x.onclick = function () { delete design[sel][pr]; if (!Object.keys(design[sel]).length) delete design[sel]; changed(); draw(); };
        r.appendChild(x); b.appendChild(r);
      });
    });
    var opt = E('label', 'row'); var cb = E('input'); cb.type = 'checkbox'; cb.checked = imp; cb.style.width = 'auto';
    cb.onchange = function () { imp = cb.checked; ta.value = toCss(imp, true); };
    opt.appendChild(cb); opt.appendChild(E('span', '', T('imp'))); opt.style.marginTop = '10px'; b.appendChild(opt);
    var ta = E('textarea'); ta.rows = 10; ta.readOnly = true; ta.value = toCss(imp, true); b.appendChild(ta);
    var f = E('div', 'row'); f.style.flexWrap = 'wrap';
    var cp = E('button', 'k a', '⧉ ' + T('copy')); cp.onclick = function () { BZX.copy(ta.value); BZX.toast(T('copied')); };
    var sv = E('button', 'k', '💾 ' + T('saveStyle')); sv.onclick = function () {
      var r = D.savedId && rules.filter(function (x) { return x.id === D.savedId; })[0];
      if (!r) { r = { id: uid(), name: T('title') + ' · ' + HOST, match: HOST, css: '', js: '', on: true }; rules.push(r); D.savedId = r.id; }
      r.css = ta.value; saveRules(); saveDraft(); BZX.toast(F('saved', r.match), 2600);
    };
    var dl = E('button', 'k', '⭳ ' + T('download')); dl.onclick = function () {
      var a = document.createElement('a'); a.href = URL.createObjectURL(new Blob([ta.value + '\n'], { type: 'text/css' }));
      a.download = HOST.replace(/[^\w.-]/g, '_') + '-design.css'; a.click(); setTimeout(function () { URL.revokeObjectURL(a.href); }, 5000);
    };
    var rs = E('button', 'k', T('resetAll')); rs.style.color = '#ff8a8e';
    sureBtn(rs, T('resetAll'), function () { design = {}; pal = {}; D.savedId = null; changed(); applyCss(); draw(); });
    f.appendChild(cp); f.appendChild(sv); f.appendChild(dl); grow(f); f.appendChild(rs); b.appendChild(f);
  }

  function drawStyles(b) {
    if (editing) { drawEditor(b); return; }
    var add = E('button', 'k a', '＋ ' + F('newStyle', HOST)); add.style.width = '100%';
    add.onclick = function () { editing = { id: '', name: HOST, match: HOST, css: '', js: '', on: true }; draw(); };
    b.appendChild(add);
    if (!rules.length) { b.appendChild(E('div', 'm', T('empty'))); }
    var here = rules.filter(function (r) { return matches(r.match); }), other = rules.filter(function (r) { return !matches(r.match); });
    [[here, 'here'], [other, 'others']].forEach(function (g) {
      if (!g[0].length) return;
      b.appendChild(E('div', 'sub', T(g[1])));
      g[0].forEach(function (r) {
        var it = E('div', 'item');
        var top = E('div', 'row'); top.style.margin = '0';
        var cb = E('input'); cb.type = 'checkbox'; cb.checked = !!r.on; cb.style.width = 'auto'; cb.title = T('on');
        cb.onchange = function () { r.on = cb.checked; saveRules(); applyCss(); };
        var nm = E('b', '', r.name || T('untitled')); nm.style.flex = '1'; nm.style.wordBreak = 'break-all';
        var ed = E('button', 'ib', '✎'); ed.title = T('edit'); ed.onclick = function () { editing = JSON.parse(JSON.stringify(r)); draw(); };
        var dl = E('button', 'ib', '🗑'); dl.title = T('del'); dl.style.color = '#ff8a8e';
        sureBtn(dl, '🗑', function () { rules = rules.filter(function (x) { return x !== r; }); if (D.savedId === r.id) D.savedId = null; saveRules(); applyCss(); draw(); });
        top.appendChild(cb); top.appendChild(nm); top.appendChild(ed); top.appendChild(dl); it.appendChild(top);
        var meta = (r.match || '') + ' · ' + [r.css && r.css.trim() ? 'CSS' : '', r.js && r.js.trim() ? 'JS' : ''].filter(Boolean).join(' + ');
        it.appendChild(E('div', 'm', meta));
        var st = jsState[r.id];
        if (st) { var s = E('div', 'm', st.t === 'page' ? T('jsPage') : st.t === 'ext' ? T('jsExt') : st.t === 'blocked' ? T('jsBlocked') : F('jsErr', st.m)); s.style.color = st.t === 'page' || st.t === 'ext' ? '#7fd49b' : '#ff8a8e'; it.appendChild(s); }
        b.appendChild(it);
      });
    });
    var f = E('div', 'row'); f.style.marginTop = '10px';
    var ex = E('button', 'k', T('exp')); ex.onclick = function () { BZX.copy(JSON.stringify(rules, null, 2)); BZX.toast(T('copied')); };
    var im = E('button', 'k', T('imp2')); var area = E('div');
    im.onclick = function () {
      area.textContent = ''; var ta = E('textarea'); ta.rows = 6; ta.placeholder = '[{"name":"…","match":"example.com","css":"…","js":"","on":true}]';
      var ok = E('button', 'k a', T('imp2'));
      ok.onclick = function () {
        try {
          var arr = JSON.parse(ta.value); if (!Array.isArray(arr)) arr = [arr];
          var n = 0; arr.forEach(function (x) { if (x && typeof x === 'object' && (x.css || x.js)) { rules.push({ id: uid(), name: String(x.name || T('untitled')), match: String(x.match || HOST), css: String(x.css || ''), js: String(x.js || ''), on: x.on !== false }); n++; } });
          saveRules(); applyCss(); BZX.toast(F('importOk', n)); draw();
        } catch (e) { BZX.toast(T('importBad')); }
      };
      area.appendChild(ta); area.appendChild(ok);
    };
    f.appendChild(ex); f.appendChild(im); b.appendChild(f); b.appendChild(area);
  }

  function drawEditor(b) {
    var r = editing;
    function lab(t) { var l = E('div', 'sub', t); b.appendChild(l); return l; }
    lab(T('name')); var nm = E('input'); nm.value = r.name; nm.oninput = function () { r.name = nm.value; }; b.appendChild(nm);
    lab(T('match')); var mr = E('div', 'row');
    var mi = E('input'); mi.value = r.match; mr.appendChild(mi);
    var d1 = E('button', 'k', T('thisDomain')); d1.onclick = function () { mi.value = HOST.replace(/^www\./, ''); mi.oninput(); };
    var d2 = E('button', 'k', T('thisPage')); d2.onclick = function () { mi.value = location.href.replace(/^[a-z]+:\/\//i, '').replace(/[?#].*$/, ''); mi.oninput(); };
    mr.appendChild(d1); mr.appendChild(d2); b.appendChild(mr);
    var mh = E('div', 'm'); b.appendChild(mh); b.appendChild(E('div', 'm', T('matchHint')));
    function pv() {
      var ok = matches(r.match); mh.textContent = ok ? T('matchesNow') : T('notNow'); mh.style.color = ok ? '#7fd49b' : '';
      preview = { id: r.id, css: r.css, match: r.match }; applyCss();
    }
    mi.oninput = function () { r.match = mi.value; pv(); };
    function codeBox(title, key, mode, rows) {
      var h = E('div', 'row'); var t = E('div', 'sub', title); t.style.flex = '1'; h.appendChild(t);
      var fm = E('button', 'k', '{ } ' + T('format')); h.appendChild(fm); b.appendChild(h);
      var ta = E('textarea'); ta.rows = rows; ta.value = r[key]; ta.spellcheck = false; ta.placeholder = mode === 'css' ? 'body { … }' : 'document.querySelector(…)';
      ta.oninput = function () { r[key] = ta.value; if (key === 'css') pv(); };
      ta.addEventListener('keydown', function (e) { if (e.key === 'Tab' && !e.shiftKey) { e.preventDefault(); var s = ta.selectionStart; ta.setRangeText('  ', s, ta.selectionEnd, 'end'); ta.oninput(); } });
      fm.onclick = function () { if (!window.BZFMT || !ta.value.trim()) return; var o = BZFMT.format(ta.value, mode, '  '); if (o.err) BZX.toast(o.err, 3000); else { ta.value = o.out; ta.oninput(); } };
      b.appendChild(ta); return ta;
    }
    codeBox(T('css'), 'css', 'css', 12);
    var jt = codeBox(T('js'), 'js', 'js', 6);
    b.appendChild(E('div', 'm', T('jsHint')));
    var f = E('div', 'row'); f.style.marginTop = '8px';
    var sv = E('button', 'k a', T('save')); sv.onclick = function () {
      if (!r.id) { r.id = uid(); rules.push(r); } else rules = rules.map(function (x) { return x.id === r.id ? r : x; });
      editing = null; preview = null; saveRules(); applyCss(); BZX.toast(T('save') + ' ✓'); draw();
    };
    var cn = E('button', 'k', T('cancel')); cn.onclick = function () { editing = null; preview = null; applyCss(); draw(); };
    var rn = E('button', 'k', '▶ ' + T('runNow')); rn.onclick = function () { var id = r.id || '_new'; runJs({ id: id, name: r.name, js: jt.value }); var st = jsState[id]; BZX.toast(st ? (st.t === 'page' ? T('jsPage') : st.t === 'ext' ? T('jsExt') : st.t === 'blocked' ? T('jsBlocked') : F('jsErr', st.m)) : '–', 2600); };
    f.appendChild(sv); f.appendChild(cn); grow(f); f.appendChild(rn); b.appendChild(f);
    pv();
  }

  var CSS_UI =
    '.tabs{flex-wrap:wrap;margin-bottom:8px}.tabs .k{padding:5px 9px}' +
    '.g{display:grid;grid-template-columns:112px 1fr;gap:4px 8px;align-items:center;margin-top:8px}.g label{color:#b8b8c4;font-size:12px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}.g label.chg{color:#f2a93b}' +
    '.g .row input,.g .row select{min-width:0}' +
    'input.sw{width:30px;height:28px;padding:2px;flex:none;cursor:pointer}' +
    '.pal{display:flex;flex-wrap:wrap;gap:5px;margin:8px 0}.chip{width:30px;height:30px;border-radius:7px;border:1px solid #55555f;cursor:pointer;position:relative;padding:0}.chip.on{outline:2px solid #1a8cff;outline-offset:2px}' +
    '.chip i{position:absolute;right:1px;bottom:0;font:700 9px Consolas,monospace;color:#fff;text-shadow:0 0 2px #000;font-style:normal}' +
    '.card{border:1px solid #3a3a44;border-radius:8px;padding:8px;margin-top:6px}.card .m{margin:4px 0;word-break:break-all}' +
    '.sub{font-weight:600;margin:10px 0 4px;font-size:12.5px;word-break:break-all}.item{border-top:1px solid #36363e;padding:6px 0}' +
    'code{font-family:Consolas,"Cascadia Mono",monospace;font-size:12px;word-break:break-all}.dot{width:16px;height:16px;border-radius:4px;border:1px solid #55555f;flex:none}' +
    '.lbl{position:fixed;pointer-events:none;background:#1a8cff;color:#fff;font:12px Consolas,monospace;padding:2px 6px;border-radius:4px;white-space:nowrap;display:none;z-index:2}';

  function open() {
    if (p) { p.close(); return; }
    root = BZX.root(); hostEl = root.host;
    if (!ui) { ui = E('style'); ui.textContent = CSS_UI; root.appendChild(ui);
      var dlist = E('datalist'); dlist.id = 'bzpd-props';
      ['letter-spacing', 'text-transform', 'text-align', 'text-decoration', 'box-shadow', 'text-shadow', 'max-width', 'height', 'min-height', 'display', 'justify-content', 'align-items', 'flex-direction', 'grid-template-columns', 'transform', 'transition', 'filter', 'backdrop-filter', 'outline', 'cursor', 'z-index', 'background', 'background-image', 'border-color', 'border-width', 'margin-top', 'margin-bottom', 'padding-left', 'padding-right', 'font-style', 'white-space', 'overflow']
        .forEach(function (x) { var o = E('option'); o.value = x; dlist.appendChild(o); });
      root.appendChild(dlist);
    }
    hoverBox = mkBox('#1a8cff', 'rgba(26,140,255,.10)'); selBox = mkBox('#f2a93b', 'transparent'); selBox.style.borderStyle = 'dashed';
    label = E('div', 'lbl'); root.appendChild(label);
    p = BZX.panel(T('title') + ' · ' + HOST, function () {
      setPick(false); p = null; D.el = null; shown = []; preview = null; editing = null; applyCss();
      [hoverBox, selBox, label].concat(boxes).forEach(function (x) { x.remove(); }); boxes = [];
    }, { w: '420px', h: '78vh' });
    // taustiņi panelī neaiziet līdz lapas īsinājumtaustiņiem
    ['keydown', 'keyup', 'keypress'].forEach(function (t) { p.el.addEventListener(t, function (e) { if (e.key !== 'Escape' || !D.pick) e.stopPropagation(); }); });
    get(['draft:' + HOST], function (r) {
      var d = r['draft:' + HOST];
      if (d && !Object.keys(design).length && !Object.keys(pal).length) {
        design = d.design || {}; pal = d.pal || {}; D.savedId = d.savedId || null;
        applyCss();                               // saglabātais dizaina stils izslēdzas (savedId) – skenē sākotnējo lapu
        if (Object.keys(pal).length) scan();
        renderLive(); BZX.toast(T('restored'));
      }
      draw();
    });
  }
  BZX.onAction('page-designer', open);
})();
