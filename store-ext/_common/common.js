// Brauzer paplašinājumu kopīgā daļa: tulkojumi, panelis lapā (Shadow DOM – lapas stili to neietekmē),
// paziņojums un darbības palaišana (Brauzer: window.postMessage {bzExtAction}; Chrome/Edge: fona skripts → runtime ziņa).
var BZX = (function () {
  var lang = (navigator.language || 'en').slice(0, 2).toLowerCase();
  function T(dict) { return function (k) { var d = dict[lang] || dict.en; return (d && d[k]) || dict.en[k] || k; }; }
  var host, root;
  function shadow() {
    if (root) return root;
    host = document.createElement('div');
    host.setAttribute('data-bz-keep', '1');
    host.style.cssText = 'all:initial;position:fixed;z-index:2147483647;top:0;left:0;width:0;height:0';
    (document.body || document.documentElement).appendChild(host);
    root = host.attachShadow({ mode: 'closed' });
    var st = document.createElement('style');
    st.textContent =
      '*{box-sizing:border-box;font-family:"Segoe UI",system-ui,sans-serif}' +
      '.p{position:fixed;top:16px;right:16px;width:380px;max-width:calc(100vw - 16px);max-height:80vh;min-width:280px;min-height:120px;resize:both;display:flex;flex-direction:column;background:#232328;color:#e8e8ee;border:1px solid #3a3a44;border-radius:10px;box-shadow:0 10px 30px rgba(0,0,0,.45);font-size:13px;overflow:hidden}' +
      '.h{display:flex;align-items:center;gap:8px;padding:10px 12px;background:#2b2b31;cursor:move;touch-action:none;user-select:none;font-weight:600}' +
      '.h span{flex:1}.x{border:0;background:none;color:#aaa;font-size:16px;cursor:pointer;padding:2px 6px;border-radius:5px}.x:hover{background:#3a3a44;color:#fff}' +
      '.b{padding:10px 12px;overflow:auto}' +
      '@media (pointer:coarse){.p{top:8px;right:8px}.x{font-size:20px;padding:6px 12px}button.k{padding:9px 14px;font-size:14px}input,textarea,select{font-size:16px}.ib{width:38px;height:38px}}' +
      'button.k{border:1px solid #44444e;background:#303037;color:#e8e8ee;border-radius:6px;padding:5px 10px;cursor:pointer;font-size:12.5px}button.k:hover{background:#3a3a44}button.a,button.a:hover{background:#1a8cff;border-color:#1a8cff;color:#fff}button.a:hover{background:#3d9bff}' +
      'input,textarea,select{background:#1c1c20;color:#e8e8ee;border:1px solid #44444e;border-radius:6px;padding:5px 7px;font-size:12.5px;width:100%}' +
      'textarea{resize:vertical;font-family:Consolas,"Cascadia Mono",monospace;line-height:1.45}.m{color:#9a9aa6;font-size:12px}'+
      '.ib{border:0;background:#303037;color:#cfcfd8;border-radius:6px;width:28px;height:28px;cursor:pointer;font-size:14px;display:inline-grid;place-items:center;flex:none}.ib:hover{background:#3a3a44;color:#fff}'+
      '.row{display:flex;gap:6px;align-items:center;margin:4px 0}' +
      '.hd{background-image:linear-gradient(90deg,rgba(255,90,100,.55) var(--hp,0%),transparent var(--hp,0%))!important;touch-action:none;user-select:none}' +
      '.t{position:fixed;bottom:20px;left:50%;transform:translateX(-50%);background:#1a8cff;color:#fff;padding:8px 14px;border-radius:8px;font-size:13px;box-shadow:0 6px 18px rgba(0,0,0,.35);pointer-events:none}';
    root.appendChild(st);
    return root;
  }
  function panel(title, onClose, opt) {
    var r = shadow();
    var p = document.createElement('div'); p.className = 'p';
    if (opt) { if (opt.w) p.style.width = opt.w; if (opt.h) { p.style.height = opt.h; p.style.maxHeight = '94vh'; } }
    var h = document.createElement('div'); h.className = 'h';
    var s = document.createElement('span'); s.textContent = title;
    var x = document.createElement('button'); x.className = 'x'; x.textContent = '✕';
    var b = document.createElement('div'); b.className = 'b';
    h.appendChild(s); h.appendChild(x); p.appendChild(h); p.appendChild(b); r.appendChild(p);
    function close() { p.remove(); onClose && onClose(); }
    x.onclick = close;
    var dx, dy;
    h.onpointerdown = function (e) {
      if (e.target === x || e.button) return;
      var rc = p.getBoundingClientRect(); dx = e.clientX - rc.left; dy = e.clientY - rc.top;
      function mv(ev) { p.style.left = Math.min(innerWidth - 60, Math.max(60 - rc.width, ev.clientX - dx)) + 'px'; p.style.top = Math.min(innerHeight - 40, Math.max(0, ev.clientY - dy)) + 'px'; p.style.right = 'auto'; }
      function up() { ['pointerup', 'pointercancel'].forEach(function (n) { removeEventListener(n, up, true); }); removeEventListener('pointermove', mv, true); }
      addEventListener('pointermove', mv, true); ['pointerup', 'pointercancel'].forEach(function (n) { addEventListener(n, up, true); });
    };
    return { el: p, body: b, close: close };
  }
  function el(tag, cls, text) { var e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; return e; }
  function toast(msg, ms) {
    var r = shadow(), t = el('div', 't', msg); r.appendChild(t);
    setTimeout(function () { t.remove(); }, ms || 1800);
  }
  function copy(text) {
    if (navigator.clipboard && navigator.clipboard.writeText) return navigator.clipboard.writeText(text).catch(fallback);
    fallback(); return Promise.resolve();
    function fallback() { var ta = document.createElement('textarea'); ta.value = text; document.body.appendChild(ta); ta.select(); try { document.execCommand('copy'); } catch (e) { } ta.remove(); }
  }
  // «Turi, lai dzēstu»: poga pildās, kamēr to tur; atlaižot agrāk – nekas nenotiek (bez apstiprinājuma teksta)
  var HT = T({ en: { h: 'Hold to delete' }, lv: { h: 'Turi, lai dzēstu' }, ru: { h: 'Удерживайте, чтобы удалить' }, uk: { h: 'Утримуйте, щоб видалити' }, de: { h: 'Zum Löschen gedrückt halten' } });
  function hold(btn, fn, ms) {
    ms = ms || 700; var t0 = 0, raf = 0, fired = false;
    btn.classList.add('hd'); btn.title = (btn.title ? btn.title + ' · ' : '') + HT('h');
    function set(p) { btn.style.setProperty('--hp', (p * 100).toFixed(1) + '%'); }
    function stop() { t0 = 0; cancelAnimationFrame(raf); set(0); }
    function start() {
      if (t0 || btn.disabled) return; t0 = performance.now(); fired = false;
      (function tick() { if (!t0) return; var p = (performance.now() - t0) / ms; if (p >= 1) { stop(); fired = true; fn(); return; } set(p); raf = requestAnimationFrame(tick); })();
    }
    btn.addEventListener('pointerdown', function (e) { if (e.button === 0) start(); });
    ['pointerup', 'pointerleave', 'pointercancel', 'keyup', 'blur'].forEach(function (ev) { btn.addEventListener(ev, stop); });
    btn.addEventListener('keydown', function (e) { if ((e.key === 'Enter' || e.key === ' ') && !e.repeat) { e.preventDefault(); start(); } });
    btn.addEventListener('click', function () { if (!fired) toast(HT('h'), 1200); fired = false; });
  }
  function onAction(id, fn) {
    if (window.top !== window) return;
    addEventListener('message', function (e) { if (e.source === window && e.data && e.data.bzExtAction === id) { api.brauzer = true; fn(); } });
    try { chrome.runtime.onMessage.addListener(function (m) { if (m && m.bzAction) fn(); }); } catch (e) { }
  }
  var api = { T: T, root: shadow, panel: panel, el: el, toast: toast, copy: copy, hold: hold, onAction: onAction, lang: lang, brauzer: false };
  return api;
})();
