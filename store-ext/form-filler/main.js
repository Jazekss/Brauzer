// Formu aizpildītājs testēšanai: ar vienu klikšķi aizpilda redzamos laukus ar izdomātiem, bet ticamiem datiem. Neko nenosūta.
(function () {
  if (window.top !== window) return;
  var T = BZX.T({
    en: { done: 'Filled {0} fields with test data (nothing was sent)', none: 'No fields to fill on this page' },
    lv: { done: 'Aizpildīti {0} lauki ar testa datiem (nekas netika nosūtīts)', none: 'Šajā lapā nav aizpildāmu lauku' },
    ru: { done: 'Заполнено полей: {0}, тестовыми данными (ничего не отправлено)', none: 'На этой странице нет полей для заполнения' },
    uk: { done: 'Заповнено полів: {0}, тестовими даними (нічого не надіслано)', none: 'На цій сторінці немає полів для заповнення' },
    de: { done: '{0} Felder mit Testdaten gefüllt (nichts wurde gesendet)', none: 'Auf dieser Seite gibt es keine Felder zum Ausfüllen' }
  });
  var first = ['Jānis', 'Anna', 'Pēteris', 'Laura', 'Mārtiņš', 'Elīna', 'Oskars', 'Katrīna', 'Emma', 'Lucas', 'Olivia', 'Noah'];
  var last = ['Bērziņš', 'Kalniņa', 'Ozols', 'Liepiņa', 'Krūmiņš', 'Smith', 'Johnson', 'Brown', 'Weber'];
  var cities = ['Rīga', 'Liepāja', 'Cēsis', 'Valmiera', 'Berlin', 'Tallinn', 'Vilnius'];
  var streets = ['Brīvības iela', 'Elizabetes iela', 'Lāčplēša iela', 'Main Street', 'Park Avenue'];
  function pick(a) { return a[Math.floor(Math.random() * a.length)]; }
  function num(n) { var s = ''; for (var i = 0; i < n; i++) s += Math.floor(Math.random() * 10); return s; }
  function ascii(s) { return s.normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase(); }
  function fill() {
    var fn = pick(first), ln = pick(last), user = ascii(fn) + '.' + ascii(ln) + num(2);
    var hint = function (el) { return [el.name, el.id, el.placeholder, el.autocomplete, el.getAttribute('aria-label'), (el.labels && el.labels[0] && el.labels[0].textContent) || ''].join(' ').toLowerCase(); };
    function value(el) {
      var t = (el.type || 'text').toLowerCase(), h = hint(el);
      if (t === 'email' || /e-?mail|e-pasts/.test(h)) return user + '@example.com';
      if (t === 'password') return 'Test-' + num(4) + '-Aa!';
      if (t === 'tel' || /phone|tel|tālr/.test(h)) return '+371 2' + num(7);
      if (t === 'number' || t === 'range') { var mn = +el.min || 1, mx = +el.max || mn + 99; return String(Math.floor(mn + Math.random() * (mx - mn + 1))); }
      if (t === 'date') return '199' + num(1) + '-0' + (1 + Math.floor(Math.random() * 9)) + '-1' + num(1);
      if (t === 'url' || /website|url|mājaslap/.test(h)) return 'https://example.com';
      if (t === 'color') return '#' + num(6).replace(/[89]/g, 'a');
      if (/last|uzvārd|uzvard|surname|lname|family/.test(h)) return ln;
      if (/first|vārds|given|fname|vards/.test(h)) return fn;
      if (/user|login|lietotāj/.test(h)) return user;
      if (/name|vārd/.test(h)) return fn + ' ' + ln;
      if (/city|pilsēt|town/.test(h)) return pick(cities);
      if (/zip|post|pasta/.test(h)) return 'LV-10' + num(2);
      if (/addr|adres|street|iela/.test(h)) return pick(streets) + ' ' + (1 + Math.floor(Math.random() * 120));
      if (/company|uzņēm|firma/.test(h)) return 'SIA Testa Uzņēmums';
      if (el.tagName === 'TEXTAREA') return 'Šis ir testa teksts. Lorem ipsum dolor sit amet, consectetur adipiscing elit.';
      return fn + ' ' + num(3);
    }
    function set(el, v) {
      var proto = el.tagName === 'TEXTAREA' ? HTMLTextAreaElement.prototype : el.tagName === 'SELECT' ? HTMLSelectElement.prototype : HTMLInputElement.prototype;
      var d = Object.getOwnPropertyDescriptor(proto, 'value'); d && d.set ? d.set.call(el, v) : (el.value = v); // React u.c. ievēro tikai šādi
      el.dispatchEvent(new Event('input', { bubbles: true })); el.dispatchEvent(new Event('change', { bubbles: true }));
    }
    var n = 0, radios = {};
    document.querySelectorAll('input, textarea, select').forEach(function (el) {
      if (el.disabled || el.readOnly || !el.getClientRects().length) return;
      var t = (el.type || '').toLowerCase();
      if (/^(hidden|submit|button|reset|image|file|search)$/.test(t)) return;
      if (el.tagName === 'SELECT') { var opts = Array.prototype.filter.call(el.options, function (o) { return !o.disabled && o.value; }); if (opts.length) { set(el, pick(opts).value); n++; } return; }
      if (t === 'checkbox') { if (!el.checked && (el.required || Math.random() < .5)) { el.click(); } n++; return; }
      if (t === 'radio') { if (!radios[el.name]) { radios[el.name] = 1; var g = document.querySelectorAll('input[type=radio][name="' + CSS.escape(el.name) + '"]'); var r = pick(Array.prototype.slice.call(g)); if (!r.checked) r.click(); n++; } return; }
      if (el.value && el.value.length) return;
      set(el, value(el)); n++;
    });
    BZX.toast(n ? T('done').replace('{0}', n) : T('none'), 2600);
  }
  BZX.onAction('form-filler', fill);
})();
