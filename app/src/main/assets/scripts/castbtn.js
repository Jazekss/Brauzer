// Brauzer: poga «Straumēt uz TV» video stūrī (parādās, kad pele virs video; strādā arī iegultos atskaņotājos)
(function () {
  if (window.__bzCastBtn) return; window.__bzCastBtn = 1;
  if (window.top === window) addEventListener('message', function (e) {
    var d = e.data;
    if (d && d.bzCast === 1) try {
      var m = JSON.stringify({ t: 'cast', src: String(d.src || ''), title: String(d.title || '') });
      if (window.chrome && window.chrome.webview) window.chrome.webview.postMessage(m); else if (window.BzCast) window.BzCast.postMessage(m);
    } catch (x) { }
  });
  // straumēšana sākta: video šajā lapā (un iegultajos logos) apstājas, lai neskan divās vietās
  window.__bzCastPause = function () {
    document.querySelectorAll('video,audio').forEach(function (v) { try { v.pause(); } catch (x) { } });
    for (var i = 0; i < window.frames.length; i++) try { window.frames[i].postMessage({ bzPause: 1 }, '*'); } catch (x) { }
  };
  addEventListener('message', function (e) { if (e.data && e.data.bzPause === 1) window.__bzCastPause(); });
  // straumes bez .m3u8 adresē: atskaņotāja pieprasījumi (XHR/fetch), kuru atbilde ir HLS saraksts → paziņo galvenajai lapai
  var seenM3u8 = {}, nSeen = 0;
  function report(url, ct, head) {
    if (nSeen > 20 || !url || url.indexOf('http') !== 0 || seenM3u8[url]) return;
    if (!(/mpegurl/i.test(ct || '') || (head && head.indexOf('#EXTM3U') === 0))) return;
    seenM3u8[url] = 1; nSeen++;
    try { window.top.postMessage({ bzM3u8: 1, url: url }, '*'); } catch (x) { }
  }
  try {
    var xo = XMLHttpRequest.prototype.open;
    XMLHttpRequest.prototype.open = function () {
      this.addEventListener('load', function () {
        try {
          var ct = this.getResponseHeader('content-type') || '';
          var head = (this.responseType === '' || this.responseType === 'text') ? String(this.responseText).slice(0, 7) : '';
          report(this.responseURL, ct, head);
        } catch (x) { }
      });
      return xo.apply(this, arguments);
    };
    var fo = window.fetch;
    if (fo) window.fetch = function () {
      return fo.apply(this, arguments).then(function (r) {
        try { report(r.url, r.headers.get('content-type'), ''); } catch (x) { }
        return r;
      });
    };
  } catch (x) { }
  if (window.top === window) addEventListener('message', function (e) {
    var d = e.data;
    if (d && d.bzM3u8 === 1) try {
      var m = JSON.stringify({ t: 'm3u8', src: String(d.url) });
      if (window.chrome && window.chrome.webview) window.chrome.webview.postMessage(m); else if (window.BzCast) window.BzCast.postMessage(m);
    } catch (x) { }
  });
  var btn = null, cur = null, hideT = 0, last = 0;
  function mk() {
    btn = document.createElement('div');
    btn.title = window.__bzCastLabel || 'TV';
    btn.style.cssText = 'position:fixed;z-index:2147483647;width:36px;height:36px;border-radius:9px;background:rgba(18,18,18,.74);display:none;cursor:pointer;align-items:center;justify-content:center;box-shadow:0 1px 5px rgba(0,0,0,.45)';
    btn.innerHTML = '<svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="#fff" stroke-width="2" stroke-linecap="round"><path d="M2 8V6a2 2 0 0 1 2-2h16a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2h-6"/><path d="M2 12a9 9 0 0 1 8 8"/><path d="M2 16a5 5 0 0 1 4 4"/><path d="M2 20h.01"/></svg>';
    btn.addEventListener('click', function (e) {
      e.preventDefault(); e.stopPropagation();
      if (!cur) return;
      var s = cur.currentSrc || cur.src || '';
      try { window.top.postMessage({ bzCast: 1, src: s.indexOf('http') === 0 ? s : '', title: document.title }, '*'); } catch (x) { }
    }, true);
    (document.body || document.documentElement).appendChild(btn);
  }
  function hide() { if (btn && !btn.matches(':hover')) btn.style.display = 'none'; }
  function place(v) {
    var r = v.getBoundingClientRect();
    if (r.width < 160 || r.height < 90) return;
    if (!btn) mk();
    cur = v;
    btn.style.left = (r.right - 46) + 'px'; btn.style.top = (r.top + 10) + 'px'; btn.style.display = 'flex';
    clearTimeout(hideT); hideT = setTimeout(hide, 2500);
  }
  // telefonā: pieskāriens video parāda pogu
  document.addEventListener('touchstart', function (e) {
    var t = e.touches && e.touches[0]; if (!t) return;
    var vs = document.querySelectorAll('video');
    for (var j = 0; j < vs.length; j++) {
      var r = vs[j].getBoundingClientRect();
      if (t.clientX >= r.left && t.clientX <= r.right && t.clientY >= r.top && t.clientY <= r.bottom) { place(vs[j]); return; }
    }
  }, { passive: true, capture: true });
  document.addEventListener('mousemove', function (e) {
    var n = Date.now(); if (n - last < 200) return; last = n;
    if (!document.querySelector('video')) return;
    var els = document.elementsFromPoint(e.clientX, e.clientY);
    for (var i = 0; i < els.length && i < 10; i++) if (els[i].tagName === 'VIDEO') { place(els[i]); return; }
    // atskaņotāja vadīklas virs video: meklē video zem kursora pēc taisnstūra
    var vs = document.querySelectorAll('video');
    for (var j = 0; j < vs.length; j++) {
      var r = vs[j].getBoundingClientRect();
      if (e.clientX >= r.left && e.clientX <= r.right && e.clientY >= r.top && e.clientY <= r.bottom) { place(vs[j]); return; }
    }
  }, { passive: true, capture: true });
})();
