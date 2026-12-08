// Video promozionale della home (07/12/2026): un clic sull'immagine fa partire o fermare il video, senza cercare il
// piccolo pulsante Play dei controlli. Chrome e Edge col mouse non lo fanno da soli; Firefox sì: per non fermarlo
// subito dopo averlo avviato, si guarda dopo il clic se il browser ha già cambiato stato e solo se no lo si cambia qui.
// I clic sulla barra dei controlli in basso (volume, schermo intero, avanzamento) restano ai controlli.
(function () {
  var v = document.querySelector('.h-promo video');
  if (!v) return;
  var BAR = 56; // altezza della barra dei controlli, in pixel
  v.addEventListener('click', function (e) {
    var r = v.getBoundingClientRect();
    if (e.clientY > r.bottom - BAR) return;
    var was = v.paused;
    setTimeout(function () {
      if (v.paused !== was) return; // ci ha già pensato il browser
      if (was) v.play().catch(function () {}); else v.pause();
    }, 0);
  });
})();
