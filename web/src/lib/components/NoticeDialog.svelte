<script lang="ts">
  // Esito di un'azione in un popup («Telegram collegato…», «Impostazioni salvate»), al posto della riga verde che
  // compariva in cima alla pagina e spingeva in giù tutto quello che c'era sotto. Regola di Antonio (01/12/2026): un
  // clic non deve mai far muovere gli oggetti della pagina. Esc, «OK» o un clic fuori lo chiudono.
  import Button from './Button.svelte';

  let { text, title = 'Fatto', onclose }: { text: string; title?: string; onclose: () => void } = $props();

  function dialog(node: HTMLDialogElement) {
    node.showModal();
    node.addEventListener('cancel', (e) => { e.preventDefault(); onclose(); });
    node.addEventListener('click', (e) => { if (e.target === node) onclose(); });
    queueMicrotask(() => node.querySelector<HTMLButtonElement>('.actions button')?.focus());
  }
</script>

<dialog use:dialog aria-labelledby="nt-title" aria-describedby="nt-text">
  <div class="box">
    <h2 id="nt-title"><span class="tick" aria-hidden="true">✓</span>{title}</h2>
    <p id="nt-text" role="status">{text}</p>
    <div class="actions"><Button variant="primary" onclick={onclose}>OK</Button></div>
  </div>
</dialog>

<style>
  dialog {
    width: min(460px, calc(100vw - 32px)); padding: 0; border: 1px solid var(--line-strong);
    border-radius: var(--radius-l); background: var(--surface); color: var(--text);
  }
  dialog::backdrop { background: rgba(5, 7, 10, 0.7); }
  .box { display: flex; flex-direction: column; gap: 12px; padding: 22px 24px; }
  h2 { display: flex; align-items: center; gap: 10px; font-size: 20px; margin: 0; }
  .tick {
    display: inline-flex; align-items: center; justify-content: center; width: 26px; height: 26px; border-radius: 50%;
    background: var(--green, #34c77b); color: #0d1015; font-size: 15px; font-weight: 800;
  }
  p { margin: 0; font-size: 15px; line-height: 1.5; color: var(--text-2); }
  .actions { display: flex; justify-content: flex-end; margin-top: 6px; }
</style>
