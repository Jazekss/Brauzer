// Brauzer Smart Dark: gaišām lapām ieslēdz tumšo režīmu (vietnes ar savu tumšo dizainu jau ir tumšas – tās neaiztiek)
(function () {
  if (window.top !== window || !/^(https?|file):$/.test(location.protocol)) return; // Brauzer paša lapām savas krāsas
  function lum(c) {
    var m = c.match(/rgba?\(([\d.]+),\s*([\d.]+),\s*([\d.]+)(?:,\s*([\d.]+))?/);
    if (!m || (m[4] !== undefined && +m[4] < 0.1)) return -1;
    return (0.2126 * m[1] + 0.7152 * m[2] + 0.0722 * m[3]) / 255;
  }
  function light() {
    var h = lum(getComputedStyle(document.documentElement).backgroundColor);
    var b = document.body ? lum(getComputedStyle(document.body).backgroundColor) : -1;
    var v = b >= 0 ? b : h >= 0 ? h : 1;
    return v > 0.55;
  }
  function run() {
    if (!window.__bzDark || (window.__bzDo && window.__bzDo(location.hostname))) return;
    if (document.getElementById('__bzdark') || !light()) return;
    var s = document.createElement('style');
    s.id = '__bzdark';
    s.textContent = 'html{filter:invert(.92) hue-rotate(180deg)!important;background:#fff!important}' +
      'img,video,picture,canvas,iframe,embed,object,[style*="background-image"]{filter:invert(1) hue-rotate(180deg)!important}';
    document.documentElement.appendChild(s);
  }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', function () { setTimeout(run, 50); });
  else setTimeout(run, 50);
  setTimeout(run, 1500);
})();
