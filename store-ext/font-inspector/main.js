// Fontu noteicējs: uzbraucot ar peli uz teksta, rāda fontu, izmēru, biezumu, rindas augstumu un krāsu; klikšķis nokopē CSS. Esc – beigt.
(function () {
  if (window.top !== window) return;
  var T = BZX.T({
    en: { tap: 'Font inspector: tap text to see the font and copy CSS; run it again to stop', on: 'Font inspector: hover over text, click to copy CSS, Esc to stop', copied: 'CSS copied', font: 'Font', rendered: 'Shown with', size: 'Size', weight: 'Weight', lh: 'Line height', color: 'Color' },
    lv: { tap: 'Fontu noteicējs: pieskaries tekstam – redzēsi fontu un nokopēs CSS; beigt – palaid vēlreiz', on: 'Fontu noteicējs: uzbrauc uz teksta, klikšķis nokopē CSS, Esc – beigt', copied: 'CSS nokopēts', font: 'Fonts', rendered: 'Rāda ar', size: 'Izmērs', weight: 'Biezums', lh: 'Rindas augstums', color: 'Krāsa' },
    ru: { tap: 'Определитель шрифтов: коснитесь текста – покажет шрифт и скопирует CSS; выход – запустите ещё раз', on: 'Определитель шрифтов: наведите на текст, щелчок копирует CSS, Esc – выход', copied: 'CSS скопирован', font: 'Шрифт', rendered: 'Показан', size: 'Размер', weight: 'Насыщенность', lh: 'Высота строки', color: 'Цвет' },
    uk: { tap: 'Визначник шрифтів: торкніться тексту – покаже шрифт і скопіює CSS; вихід – запустіть ще раз', on: 'Визначник шрифтів: наведіть на текст, клацання копіює CSS, Esc – вихід', copied: 'CSS скопійовано', font: 'Шрифт', rendered: 'Показано', size: 'Розмір', weight: 'Товщина', lh: 'Висота рядка', color: 'Колір' },
    de: { tap: 'Schrift-Inspektor: Text antippen zeigt die Schrift und kopiert CSS; zum Beenden erneut starten', on: 'Schrift-Inspektor: über Text fahren, Klick kopiert CSS, Esc beendet', copied: 'CSS kopiert', font: 'Schrift', rendered: 'Angezeigt mit', size: 'Größe', weight: 'Stärke', lh: 'Zeilenhöhe', color: 'Farbe' }
  });
  var on = false, tip = null, last = null;
  function firstAvailable(list) {
    var fams = list.split(',').map(function (f) { return f.trim().replace(/^["']|["']$/g, ''); });
    for (var i = 0; i < fams.length; i++) {
      var f = fams[i];
      if (/^(serif|sans-serif|monospace|cursive|fantasy|system-ui|ui-\w+|-apple-system|BlinkMacSystemFont)$/i.test(f)) return f;
      try { if (document.fonts.check('12px "' + f + '"')) return f; } catch (e) { }
    }
    return fams[0];
  }
  function info(el) {
    var cs = getComputedStyle(el);
    return { family: cs.fontFamily, shown: firstAvailable(cs.fontFamily), size: cs.fontSize, weight: cs.fontWeight, lh: cs.lineHeight, color: cs.color, style: cs.fontStyle };
  }
  function css(i) { return 'font-family: ' + i.family + ';\nfont-size: ' + i.size + ';\nfont-weight: ' + i.weight + ';\nline-height: ' + i.lh + ';\ncolor: ' + i.color + ';' + (i.style !== 'normal' ? '\nfont-style: ' + i.style + ';' : ''); }
  function move(e) {
    var el = e.target; if (!el || el === document.documentElement) return;
    if (last && last !== el) last.style.outline = last.__bzo || '';
    if (last !== el) { el.__bzo = el.style.outline; el.style.outline = '1px dashed #1a8cff'; last = el; }
    var i = info(el);
    tip.textContent = '';
    var t = BZX.el('div'); t.style.cssText = 'font-weight:600;margin-bottom:4px;font-size:14px'; t.textContent = i.shown; tip.appendChild(t);
    [[T('font'), i.family], [T('size'), i.size], [T('weight'), i.weight], [T('lh'), i.lh], [T('color'), i.color]].forEach(function (r) {
      var d = BZX.el('div'); d.style.cssText = 'display:flex;gap:8px'; var a = BZX.el('span', 'm', r[0]); a.style.minWidth = '92px'; d.appendChild(a);
      var b = BZX.el('span', '', r[1]); b.style.cssText = 'overflow:hidden;text-overflow:ellipsis;white-space:nowrap;max-width:200px'; d.appendChild(b); tip.appendChild(d);
    });
    var x = e.clientX + 16, y = e.clientY + 16;
    if (x + 320 > innerWidth) x = Math.max(8, Math.min(innerWidth - 318, e.clientX - 330)); if (y + 150 > innerHeight) y = e.clientY - 160;
    tip.style.left = x + 'px'; tip.style.top = y + 'px';
  }
  function click(e) { e.preventDefault(); e.stopPropagation(); BZX.copy(css(info(e.target))); BZX.toast(T('copied')); }
  function key(e) { if (e.key === 'Escape') stop(); }
  function start() {
    on = true;
    tip = BZX.el('div', 'p'); tip.style.cssText = 'position:fixed;width:310px;padding:10px 12px;pointer-events:none;font-size:12.5px;right:auto;max-height:none';
    BZX.root().appendChild(tip);
    document.addEventListener('mousemove', move, true); document.addEventListener('click', click, true); document.addEventListener('keydown', key, true);
    BZX.toast(T(matchMedia('(pointer:coarse)').matches ? 'tap' : 'on'), 3500);
  }
  function stop() {
    on = false; if (tip) tip.remove(); tip = null;
    if (last) { last.style.outline = last.__bzo || ''; last = null; }
    document.removeEventListener('mousemove', move, true); document.removeEventListener('click', click, true); document.removeEventListener('keydown', key, true);
  }
  BZX.onAction('font-inspector', function () { on ? stop() : start(); });
})();
