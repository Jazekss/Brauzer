// Neļauj lapai bloķēt iezīmēšanu, kopēšanu un turēšanas izvēlni.
['copy', 'cut', 'selectstart', 'contextmenu', 'dragstart'].forEach(function (ev) {
  document.addEventListener(ev, function (e) { e.stopImmediatePropagation(); }, true);
});
