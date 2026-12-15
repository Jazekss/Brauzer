// Krāsu pipete: paņem jebkura ekrāna punkta krāsu (EyeDropper), nokopē HEX, rāda RGB/HSL, lapas krāsu paleti un vēsturi.
(function () {
  if (window.top !== window) return;
  var T = BZX.T({
    en: { title: 'Color picker', pick: 'Pick a color', copied: 'Copied {0}', none: 'This browser has no eyedropper', page: 'Colors on this page', hist: 'Recent', click: 'Click a value to copy it', old: 'Update Brauzer to the latest version to use the eyedropper' },
    lv: { title: 'Krāsu pipete', pick: 'Paņemt krāsu', copied: 'Nokopēts {0}', none: 'Šim pārlūkam nav pipetes', page: 'Krāsas šajā lapā', hist: 'Nesen', click: 'Klikšķis uz vērtības to nokopē', old: 'Atjaunini Brauzer uz jaunāko versiju, lai lietotu pipeti' },
    ru: { title: 'Пипетка', pick: 'Взять цвет', copied: 'Скопировано {0}', none: 'В этом браузере нет пипетки', page: 'Цвета на странице', hist: 'Недавние', click: 'Щёлкните значение, чтобы скопировать', old: 'Обновите Brauzer до последней версии, чтобы пользоваться пипеткой' },
    uk: { title: 'Піпетка', pick: 'Взяти колір', copied: 'Скопійовано {0}', none: 'У цьому браузері немає піпетки', page: 'Кольори на сторінці', hist: 'Нещодавні', click: 'Клацніть значення, щоб скопіювати', old: 'Оновіть Brauzer до останньої версії, щоб користуватися піпеткою' },
    de: { title: 'Farbpipette', pick: 'Farbe aufnehmen', copied: '{0} kopiert', none: 'Dieser Browser hat keine Pipette', page: 'Farben auf dieser Seite', hist: 'Zuletzt', click: 'Klick auf einen Wert kopiert ihn', old: 'Aktualisiere Brauzer auf die neueste Version, um die Pipette zu nutzen' }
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
    for (var i = 0; i < n; i++) {
      var cs = getComputedStyle(els[i]), list = [cs.color, cs.backgroundColor];
      if (parseFloat(cs.borderTopWidth) > 0) list.push(cs.borderTopColor);
      if (cs.backgroundImage !== 'none') list = list.concat(cs.backgroundImage.match(/rgba?\([^)]*\)/g) || []); // gradienti
      if (els[i] instanceof SVGElement) { list.push(cs.fill); list.push(cs.stroke); }
      list.forEach(function (c) { var h = c && hexOf(c); if (h) cnt[h] = (cnt[h] || 0) + 1; });
    }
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
    function got(hex) {
      if (p) p.el.style.visibility = '';
      if (!hex) return;
      hex = hex.length === 7 ? hex.toUpperCase() : (hexOf(hex) || hex);
      hist = [hex].concat(hist.filter(function (x) { return x !== hex; })).slice(0, 16); save(); drawHist();
      show(hex); BZX.copy(hex); BZX.toast(T('copied').replace('{0}', hex));
    }
    pick.onclick = function () {
      p.el.style.visibility = 'hidden';
      if (BZX.brauzer) {
        // Brauzer: pipete pašā pārlūkā (WebView2 EyeDropper uzreiz atceļas); atpakaļ nāk tikai krāsa
        // bez atbildes 1,5 s laikā – vecāka Brauzer versija bez pipetes
        var done = false, tm = setTimeout(function () { finish(null); BZX.toast(T('old'), 3500); }, 1500);
        function finish(c) { if (done) return; done = true; clearTimeout(tm); removeEventListener('message', on); got(c); }
        function on(e) {
          if (e.source !== window || !e.data) return;
          if (e.data.bzEyeAck) { clearTimeout(tm); tm = setTimeout(function () { finish(null); }, 300000); }
          if ('bzEyeColor' in e.data) finish(e.data.bzEyeColor);
        }
        addEventListener('message', on);
        requestAnimationFrame(function () { requestAnimationFrame(function () { window.postMessage({ bzEyeDrop: 1 }, '*'); }); });
        return;
      }
      if (!window.EyeDropper) { got(null); BZX.toast(T('none')); return; }
      new EyeDropper().open().then(function (r) { got(r.sRGBHex); }).catch(function () { got(null); });
    };
  }
  BZX.onAction('color-picker', open);
})();
