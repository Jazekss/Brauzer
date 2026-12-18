// Brauzer: YouTube H.264 formātā. Vecos datoros AV1/VP9 video atšifrē procesors (bez videokartes palīdzības) – video raustās.
// H.264 gandrīz visiem datoriem atšifrē videokarte. Lapai pasaka, ka AV1/VP9 nav atbalstīti; augstākā kvalitāte tad parasti 1080p.
(function () {
  if (window.__bzH264 || !/(^|\.)youtube(-nocookie)?\.com$/.test(location.hostname)) return; window.__bzH264 = 1;
  var bad = /av01|vp0?9|vp8/i;
  function wrap(M) {
    if (!M || !M.isTypeSupported) return;
    var o = M.isTypeSupported.bind(M);
    M.isTypeSupported = function (t) { return bad.test(t) ? false : o(t); };
  }
  wrap(window.MediaSource); wrap(window.ManagedMediaSource); wrap(window.WebKitMediaSource);
  try {
    var cp = HTMLMediaElement.prototype.canPlayType;
    HTMLMediaElement.prototype.canPlayType = function (t) { return bad.test(t) ? '' : cp.call(this, t); };
  } catch (e) { }
  try {
    var mc = navigator.mediaCapabilities;
    if (mc && mc.decodingInfo) {
      var d = mc.decodingInfo.bind(mc);
      mc.decodingInfo = function (c) {
        var t = c && c.video && c.video.contentType || '';
        return bad.test(t) ? Promise.resolve({ supported: false, smooth: false, powerEfficient: false }) : d(c);
      };
    }
  } catch (e) { }
})();
