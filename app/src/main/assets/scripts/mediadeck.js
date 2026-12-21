// Brauzer Media Deck: skaņas pastiprinātājs ar ierobežotāju, 3 joslu ekvalaizeris, kino aptumšošana.
// Ielādējas tikai, kad lietotājs cilnē kaut ko mainījis (window.__bzMDc = {g, b, m, t, dim}).
// Atgriež {n: pievienoto mediju skaits, x: citu domēnu mediji (tos Web Audio padarītu klusus – neaiztiek), v: visi mediji}.
(function () {
  var C = window.__bzMDc || { g: 1, b: 0, m: 0, t: 0, dim: 0 };
  if (window.__bzMD) return window.__bzMD(C);
  var ctx = null, nodes = new WeakMap(), hooked = [], cross = 0, cfg = C, shade = null, raf = 0;
  function sound() { return cfg.g !== 1 || cfg.b || cfg.m || cfg.t; }
  function isCross(v) {
    var s = v.currentSrc || v.src || '';
    if (!s || s.indexOf('blob:') === 0 || s.indexOf('data:') === 0 || s.indexOf('mediastream:') === 0) return false;
    try { return new URL(s, location.href).origin !== location.origin && !v.crossOrigin; } catch (e) { return false; }
  }
  function apply(n) {
    n.g.gain.value = cfg.g; n.lo.gain.value = cfg.b; n.mi.gain.value = cfg.m; n.hi.gain.value = cfg.t;
  }
  function hook(v) {
    if (nodes.has(v) || !sound()) return;
    if (isCross(v)) { if (!v.__bzMDx) { v.__bzMDx = 1; cross++; } return; }
    try {
      ctx = ctx || new (window.AudioContext || window.webkitAudioContext)();
      var src = ctx.createMediaElementSource(v);
      var lo = ctx.createBiquadFilter(); lo.type = 'lowshelf'; lo.frequency.value = 200;
      var mi = ctx.createBiquadFilter(); mi.type = 'peaking'; mi.frequency.value = 1500; mi.Q.value = 0.8;
      var hi = ctx.createBiquadFilter(); hi.type = 'highshelf'; hi.frequency.value = 5000;
      var g = ctx.createGain();
      // ierobežotājs: pastiprinot skaņa nekropļojas
      var lim = ctx.createDynamicsCompressor();
      lim.threshold.value = -2; lim.knee.value = 3; lim.ratio.value = 20; lim.attack.value = 0.002; lim.release.value = 0.12;
      src.connect(lo); lo.connect(mi); mi.connect(hi); hi.connect(g); g.connect(lim); lim.connect(ctx.destination);
      var n = { lo: lo, mi: mi, hi: hi, g: g };
      nodes.set(v, n); hooked.push(n); apply(n);
      if (ctx.state === 'suspended') ctx.resume();
    } catch (e) { }
  }
  function media() { return Array.prototype.slice.call(document.querySelectorAll('video,audio')); }
  document.addEventListener('play', function (e) {
    var v = e.target;
    if (v instanceof HTMLMediaElement) { hook(v); if (ctx && ctx.state === 'suspended') ctx.resume(); }
  }, true);

  // kino režīms: viss ap lielāko video aptumšots (ēna ap rāmi, klikšķi iet cauri)
  function biggest() {
    var best = null, area = 0;
    media().forEach(function (v) {
      if (v.tagName !== 'VIDEO') return;
      var r = v.getBoundingClientRect(), a = r.width * r.height;
      if (a > area && r.width > 120) { area = a; best = r; }
    });
    return best;
  }
  function loop() {
    if (!cfg.dim) return;
    var r = biggest();
    if (r) {
      shade.style.display = 'block';
      shade.style.left = r.left + 'px'; shade.style.top = r.top + 'px';
      shade.style.width = r.width + 'px'; shade.style.height = r.height + 'px';
    } else shade.style.display = 'none';
    raf = setTimeout(function () { requestAnimationFrame(loop); }, 120);
  }
  function dim() {
    if (window.top !== window) return;
    if (cfg.dim && !shade) {
      shade = document.createElement('div');
      shade.style.cssText = 'position:fixed;pointer-events:none;z-index:2147483646;box-shadow:0 0 0 200vmax rgba(0,0,0,.86);border-radius:2px;transition:box-shadow .3s';
      (document.body || document.documentElement).appendChild(shade);
      loop();
    } else if (!cfg.dim && shade) { clearTimeout(raf); shade.remove(); shade = null; }
  }

  window.__bzMD = function (c) {
    cfg = c;
    hooked.forEach(apply);
    if (sound()) media().forEach(hook);
    if (document.body) dim(); else document.addEventListener('DOMContentLoaded', dim);
    return JSON.stringify({ n: hooked.length, x: cross, v: media().length });
  };
  return window.__bzMD(C);
})();
