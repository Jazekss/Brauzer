// Satura lejupielādētājs: meklē <video>/<audio>/<source> un saites uz mediju failiem.
// `brauzer.send(tips, dati)` – Brauzer paplašinājumu API (sk. extensions/README.md).
var seen = new Set();
var MEDIA = /\.(mp3|mp4|m4a|m4v|webm|ogg|oga|ogv|wav|flac|aac|opus|mov|m3u8)(\?|#|$)/i;

function add(url, kind, label) {
  if (!url || url.indexOf('blob:') === 0 || url.indexOf('data:') === 0) return;
  try { url = new URL(url, location.href).href; } catch (e) { return; }
  if (seen.has(url)) return;
  seen.add(url);
  brauzer.send('media', { url: url, kind: kind, label: (label || '').trim().slice(0, 80) });
}

function scan() {
  document.querySelectorAll('video, audio').forEach(function (m) {
    var kind = m.tagName.toLowerCase();
    add(m.currentSrc || m.src, kind, document.title);
    m.querySelectorAll('source').forEach(function (s) { add(s.src, kind, document.title); });
  });
  document.querySelectorAll('a[href]').forEach(function (a) {
    if (MEDIA.test(a.href)) add(a.href, 'link', a.textContent || a.title);
  });
}

var timer = 0;
function later() { if (!timer) timer = setTimeout(function () { timer = 0; scan(); }, 1200); }

document.addEventListener('DOMContentLoaded', function () {
  scan();
  new MutationObserver(later).observe(document.documentElement, { childList: true, subtree: true });
});
// atskaņošanas sākumā avots bieži parādās tikai tagad
document.addEventListener('play', function (e) {
  var m = e.target;
  if (m && (m.tagName === 'VIDEO' || m.tagName === 'AUDIO')) add(m.currentSrc || m.src, m.tagName.toLowerCase(), document.title);
}, true);
