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

  // il selettore nella barra (class="tema", nascosto finché lo script non c'è): pulsante + menu
  document.addEventListener('DOMContentLoaded', function () {
    var boxes = document.querySelectorAll('.tema');
    Array.prototype.forEach.call(boxes, function (box) {
      var btn = box.querySelector('.tema-btn');
      var menu = box.querySelector('.tema-menu');
      if (!btn || !menu || box.getAttribute('data-ready')) return; // lo script può essere caricato due volte (Guida Operativa)
      box.setAttribute('data-ready', '1');
      var items = menu.querySelectorAll('[data-value]');

      function mark(v) {
        box.setAttribute('data-choice', v);
        Array.prototype.forEach.call(items, function (it) {
          it.setAttribute('aria-checked', it.getAttribute('data-value') === v ? 'true' : 'false');
        });
      }
      function open() {
        menu.hidden = false;
        btn.setAttribute('aria-expanded', 'true');
        var cur = menu.querySelector('[aria-checked="true"]') || items[0];
        cur.focus();
        document.addEventListener('pointerdown', outside, true);
      }
      function close(focusBtn) {
        menu.hidden = true;
        btn.setAttribute('aria-expanded', 'false');
        document.removeEventListener('pointerdown', outside, true);
        if (focusBtn) btn.focus();
      }
      function outside(e) { if (!box.contains(e.target)) close(false); }

      mark(stored());
      box.hidden = false;

      btn.addEventListener('click', function () { if (menu.hidden) open(); else close(true); });
      Array.prototype.forEach.call(items, function (it) {
        it.addEventListener('click', function () {
          var v = it.getAttribute('data-value');
          try { localStorage.setItem(KEY, v === 'auto' ? '' : v); } catch (e) { /* navigazione privata: vale solo qui */ }
          mark(v);
          apply(v);
          close(true);
        });
      });
      box.addEventListener('keydown', function (e) {
        if (menu.hidden) return;
        var list = Array.prototype.slice.call(items);
        var i = list.indexOf(document.activeElement);
        if (e.key === 'Escape') { e.preventDefault(); close(true); }
        else if (e.key === 'ArrowDown') { e.preventDefault(); list[(i + 1) % list.length].focus(); }
        else if (e.key === 'ArrowUp') { e.preventDefault(); list[(i - 1 + list.length) % list.length].focus(); }
        else if (e.key === 'Tab') { close(false); }
      });
    });
  });
})();
