<script lang="ts">
  // Togliere un titolo da «Continua a guardare» (08/12/2026, Antonio: «Abbandonato prima del 20% dipende, magari è solo in
  // pausa»): la pausa non conta nei gusti; togliendolo si dice il perché. «Non mi è piaciuto» pesa nel profilo dei gusti,
  // «Lo vedrò più avanti» no (il punto di ripresa si perde), «Già visto altrove» lo segna come visto.
  let { title, onclose }: { title: string; onclose: (reason: 'dislike' | 'later' | 'seen' | null) => void } = $props();

  function dialog(node: HTMLDialogElement) {
    node.showModal();
    node.addEventListener('cancel', (e) => { e.preventDefault(); onclose(null); });
    node.addEventListener('click', (e) => { if (e.target === node) onclose(null); });
    queueMicrotask(() => node.querySelector<HTMLButtonElement>('button[data-cancel]')?.focus());
  }
</script>

<dialog use:dialog aria-labelledby="cd-title" aria-describedby="cd-text">
  <div class="box">
    <h2 id="cd-title">Togliere «{title}» da Continua a guardare?</h2>
    <p id="cd-text">Dimmi perché: serve a capire i tuoi gusti. Il punto in cui eri arrivato si perde.</p>
    <div class="choices">
      <button type="button" class="choice" onclick={() => onclose('dislike')}><strong>Non mi è piaciuto</strong><span>Ne terrò conto nelle proposte</span></button>
      <button type="button" class="choice" onclick={() => onclose('later')}><strong>Lo vedrò più avanti</strong><span>Nessun effetto sui tuoi gusti</span></button>
      <button type="button" class="choice" onclick={() => onclose('seen')}><strong>Già visto altrove</strong><span>Lo segno come visto</span></button>
    </div>
    <div class="actions">
      <button type="button" class="cancel" data-cancel onclick={() => onclose(null)}>Annulla</button>
    </div>
  </div>
</dialog>

<style>
  dialog {
    width: min(460px, calc(100vw - 32px)); padding: 0; border: 1px solid var(--line-strong);
    border-radius: var(--radius-l); background: var(--surface); color: var(--text);
  }
  dialog::backdrop { background: rgba(5, 7, 10, 0.7); }
  .box { display: flex; flex-direction: column; gap: 12px; padding: 22px 24px; }
  h2 { font-size: 20px; margin: 0; }
  p { margin: 0; font-size: 15px; line-height: 1.5; color: var(--text-2); }
  .choices { display: flex; flex-direction: column; gap: 8px; }
  .choice {
    display: flex; flex-direction: column; align-items: flex-start; gap: 2px; min-height: 52px; padding: 10px 14px; text-align: left;
    border: 1px solid var(--line-btn); border-radius: var(--radius); background: none; color: var(--text); font: inherit; cursor: pointer;
  }
  .choice:hover { background: var(--raised); }
  .choice strong { font-size: 15px; }
  .choice span { font-size: 13px; color: var(--text-2); }
  .actions { display: flex; justify-content: flex-end; }
  .cancel {
    min-height: 44px; padding: 0 18px; border-radius: var(--radius); font: inherit; font-size: 15px; font-weight: 600; cursor: pointer;
    border: 1px solid var(--line-btn); background: none; color: var(--text);
  }
  .cancel:hover { background: var(--raised); }
</style>
