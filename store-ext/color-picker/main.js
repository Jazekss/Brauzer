// Krāsu pipete: paņem jebkura ekrāna punkta krāsu (EyeDropper), nokopē HEX, rāda RGB/HSL, lapas krāsu paleti un vēsturi.
(function () {
  if (window.top !== window) return;
  var T = BZX.T({
    en: { title: 'Color picker', pick: 'Pick a color', copied: 'Copied {0}', none: 'This browser has no eyedropper', page: 'Colors on this page', hist: 'Recent', click: 'Click a value to copy it' },
    lv: { title: 'Krāsu pipete', pick: 'Paņemt krāsu', copied: 'Nokopēts {0}', none: 'Šim pārlūkam nav pipetes', page: 'Krāsas šajā lapā', hist: 'Nesen', click: 'Klikšķis uz vērtības to nokopē' },
    ru: { title: 'Пипетка', pick: 'Взять цвет', copied: 'Скопировано {0}', none: 'В этом браузере нет пипетки', page: 'Цвета на странице', hist: 'Недавние', click: 'Щёлкните значение, чтобы скопировать' },
    uk: { title: 'Піпетка', pick: 'Взяти колір', copied: 'Скопійовано {0}', none: 'У цьому браузері немає піпетки', page: 'Кольори на сторінці', hist: 'Нещодавні', click: 'Клацніть значення, щоб скопіювати' },
    de: { title: 'Farbpipette', pick: 'Farbe aufnehmen', copied: '{0} kopiert', none: 'Dieser Browser hat keine Pipette', page: 'Farben auf dieser Seite', hist: 'Zuletzt', click: 'Klick auf einen Wert kopiert ihn' }
  });
  var p = null, hist = [];
  try { chrome.storage.local.get('hist', function (r) { hist = (r && r.hist) || []; }); } catch (e) { }
  function save() { try { chrome.storage.local.set({ hist: hist.slice(0, 16) }); } catch (e) { } }
  function rgb(hex) { var n = parseInt(hex.slice(1), 16); return [n >> 16 & 255, n >> 8 & 255, n & 255]; }
  function hsl(r, g, b) {
    r /= 255; g /= 255; b /= 255; var mx = Math.max(r, g, b), mn = Math.min(r, g, b), h = 0, s = 0, l = (mx + mn) / 2;
    if (mx !== mn) { var d = mx - mn; s = l > .5 ? d / (2 - mx - mn) : d / (mx + mn); h = mx === r ? (g - b) / d + (g < b ? 6 : 0) : mx === g ? (b - r) / d + 2 : (r - g) / d + 4; h *= 60; }
    return 'hsl(' + Math.round(h) + ', ' + Math.round(s * 100) + '%, ' + Math.round(l * 100) + '%)';
  }
  function hexOf(c) { var m = c.match(/\d+(\.\d+)?/g); if (!m || m.length < 3 || (m.length > 3 && +m[3] === 0)) return null; return '#' + m.slice(0, 3).map(function (x) { return (+x | 256).toString(16).slice(1); }).join('').toUpperCase(); }
  function pageColors() {
    var cnt = {}, els = document.querySelectorAll('html, body, body *'), n = Math.min(els.length, 3000);
    for (var i = 0; i < n; i++) { var cs = getComputedStyle(els[i]); [cs.color, cs.backgroundColor].forEach(function (c) { var h = hexOf(c); if (h) cnt[h] = (cnt[h] || 0) + 1; }); }
    return Object.keys(cnt).sort(function (a, b) { return cnt[b] - cnt[a]; }).slice(0, 24);
  }
  function chip(hex) {
    var c = BZX.el('button', 'k'); c.title = hex; c.style.cssText = 'width:26px;height:26px;padding:0;border-radius:6px;background:' + hex;
    c.onclick = function () { show(hex); }; return c;
  }
  var cur;
  function show(hex) {
    cur.textContent = '';
    var sw = BZX.el('div'); sw.style.cssText = 'height:46px;border-radius:8px;margin-bottom:8px;border:1px solid #44444e;background:' + hex; cur.appendChild(sw);
    var c = rgb(hex);
    [hex, 'rgb(' + c.join(', ') + ')', hsl(c[0], c[1], c[2])].forEach(function (v) {
      var b = BZX.el('button', 'k', v); b.style.cssText = 'display:block;width:100%;text-align:left;margin:3px 0;font-family:Consolas,monospace';
      b.onclick = function () { BZX.copy(v); BZX.toast(T('copied').replace('{0}', v)); }; cur.appendChild(b);
    });
  }
  function open() {
    if (p) { p.close(); return; }
    p = BZX.panel(T('title'), function () { p = null; });
    var pick = BZX.el('button', 'k a', '◉ ' + T('pick')); pick.style.width = '100%';
    p.body.appendChild(pick);
    cur = BZX.el('div'); cur.style.margin = '10px 0'; p.body.appendChild(cur);
    p.body.appendChild(BZX.el('div', 'm', T('click')));
    var hh = BZX.el('div', 'm', T('hist')); hh.style.marginTop = '10px'; p.body.appendChild(hh);
    var hw = BZX.el('div', 'row'); hw.style.flexWrap = 'wrap'; p.body.appendChild(hw);
    function drawHist() { hh.style.display = hist.length ? '' : 'none'; hw.textContent = ''; hist.forEach(function (h) { hw.appendChild(chip(h)); }); }
    drawHist();
    p.body.appendChild(BZX.el('div', 'm', T('page')));
    var pw = BZX.el('div', 'row'); pw.style.flexWrap = 'wrap'; p.body.appendChild(pw);
    pageColors().forEach(function (h) { pw.appendChild(chip(h)); });
    pick.onclick = function () {
      if (!window.EyeDropper) { BZX.toast(T('none')); return; }
      p.el.style.visibility = 'hidden';
      new EyeDropper().open().then(function (r) {
        var hex = r.sRGBHex.length === 7 ? r.sRGBHex.toUpperCase() : (hexOf(r.sRGBHex) || r.sRGBHex);
        hist = [hex].concat(hist.filter(function (x) { return x !== hex; })).slice(0, 16); save(); drawHist();
        show(hex); BZX.copy(hex); BZX.toast(T('copied').replace('{0}', hex));
      }).catch(function () { }).finally(function () { if (p) p.el.style.visibility = ''; });
    };
  }
  BZX.onAction('color-picker', open);
})();
