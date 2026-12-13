// Brauzer: lielāks video buferis lēnam / nevienmērīgam internetam.
// Daudzi atskaņotāji (arī tiešsaistes kino vietnēs) izmanto hls.js, kas pēc noklusējuma uz priekšu uzkrāj tikai ~30 s.
// Kad internets uz brīdi kļūst lēnāks, buferis iztukšojas un video raustās. Šeit hls.js tiek pateikts krāt līdz 2 min uz priekšu,
// bet atpakaļ paturēt tikai 30 s (lai atmiņa neaug). Video kvalitāte netiek mainīta.
(function () {
  if (window.__bzVideoBuf) return; window.__bzVideoBuf = 1;
  var AHEAD = 120, BACK = 30, BYTES = 200 * 1000 * 1000;
  function patch(H) {
    try {
      if (!H || H.__bzBuf || !H.DefaultConfig) return;
      H.__bzBuf = 1;
      var c = H.DefaultConfig;
      c.maxBufferLength = Math.max(c.maxBufferLength || 30, AHEAD);
      c.maxMaxBufferLength = Math.max(c.maxMaxBufferLength || 600, AHEAD * 2);
      c.maxBufferSize = Math.max(c.maxBufferSize || 0, BYTES);
      c.backBufferLength = BACK;
    } catch (e) { }
  }
  var cur = window.Hls;
  try {
    Object.defineProperty(window, 'Hls', { configurable: true, enumerable: true,
      get: function () { return cur; }, set: function (v) { cur = v; patch(v); } });
  } catch (e) { }
  patch(cur);
  // Atskaņotāji, kas hls.js ielādē kā moduli (bez window.Hls): pārbauda vēlāk vēlreiz
  var n = 0, t = setInterval(function () { patch(window.Hls); if (++n > 20) clearInterval(t); }, 1500);
})();
