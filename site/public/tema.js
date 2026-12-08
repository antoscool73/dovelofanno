// Tema del sito: scuro, chiaro o come il sistema (08/12/2026, richiesta di Antonio). Caricato nel <head> senza defer,
// così il tema giusto c'è già al primo disegno. Usa la stessa chiave di Starlight («starlight-theme»: 'dark', 'light'
// o '' per il sistema), quindi la scelta vale anche nella Guida Operativa e viceversa. Senza script il sito resta scuro.
(function () {
  'use strict';
  var KEY = 'starlight-theme';
  var root = document.documentElement;
  var light = window.matchMedia ? window.matchMedia('(prefers-color-scheme: light)') : null;

  function stored() {
    try {
      var v = localStorage.getItem(KEY);
      return v === 'light' || v === 'dark' ? v : 'auto';
    } catch (e) { return 'auto'; }
  }
  function apply(choice) {
    var t = choice === 'auto' ? (light && light.matches ? 'light' : 'dark') : choice;
    root.setAttribute('data-theme', t);
  }
  apply(stored());

  if (light) {
    var onSystem = function () { if (stored() === 'auto') apply('auto'); };
    if (light.addEventListener) light.addEventListener('change', onSystem);
    else if (light.addListener) light.addListener(onSystem);
  }

  // il selettore nella barra (class="tema", nascosto finché lo script non c'è)
  document.addEventListener('DOMContentLoaded', function () {
    var boxes = document.querySelectorAll('.tema');
    Array.prototype.forEach.call(boxes, function (box) {
      var sel = box.querySelector('select');
      if (!sel) return;
      sel.value = stored();
      box.setAttribute('data-choice', sel.value);
      box.hidden = false;
      sel.addEventListener('change', function () {
        var v = sel.value === 'light' || sel.value === 'dark' ? sel.value : 'auto';
        try { localStorage.setItem(KEY, v === 'auto' ? '' : v); } catch (e) { /* navigazione privata: vale solo qui */ }
        box.setAttribute('data-choice', v);
        apply(v);
      });
    });
  });
})();
