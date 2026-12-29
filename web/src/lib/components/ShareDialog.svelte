<script lang="ts">
  // «Condividi» dalla Scheda (29/12/2026, Antonio): WhatsApp, Telegram, email e copia. Il messaggio si vede e si può
  // cambiare prima di mandarlo; i pulsanti aprono l'app scelta con il testo pronto, il destinatario si sceglie lì.
  import Button from './Button.svelte';
  import { copyText, mailUrl, telegramUrl, whatsappUrl } from '../share';

  let { title, text, link, onclose }: { title: string; text: string; link: string; onclose: () => void } = $props();

  // svelte-ignore state_referenced_locally (il testo di partenza: poi lo cambia chi scrive)
  let message = $state(text);
  let box: HTMLTextAreaElement | undefined = $state();
  let copied = $state<'' | 'ok' | 'no'>('');
  $effect(() => {
    if (copied !== 'ok') return;
    const t = setTimeout(() => (copied = ''), 2500);
    return () => clearTimeout(t);
  });
  async function copy() { copied = (await copyText(message, box)) ? 'ok' : 'no'; }

  function dialog(node: HTMLDialogElement) {
    node.showModal();
    node.addEventListener('cancel', (e) => { e.preventDefault(); onclose(); });
    node.addEventListener('click', (e) => { if (e.target === node) onclose(); });
  }
</script>

<dialog use:dialog aria-labelledby="share-title">
  <div class="panel">
    <div class="head">
      <div>
        <div class="over">Condividi</div>
        <h2 id="share-title">{title}</h2>
      </div>
      <button type="button" class="x" aria-label="Chiudi" onclick={onclose}>✕</button>
    </div>

    <label class="msg">Messaggio
      <textarea bind:this={box} bind:value={message} rows={Math.min(8, text.split('\n').length + 1)} spellcheck="false"></textarea>
    </label>

    <div class="ways">
      <a class="way" href={whatsappUrl(message)} target="_blank" rel="noopener noreferrer">
        <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 20l1.3-4A8 8 0 1 1 8.3 19z" /><path d="M9 10.5h6M9 13.5h4" /></svg>WhatsApp</a>
      {#if link}
        <a class="way" href={telegramUrl(link, message)} target="_blank" rel="noopener noreferrer">
          <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M21 4 3 11.2l5.5 2.1L10.5 20l3.2-4 4.3 3.2z" /><path d="M8.5 13.3 21 4" /></svg>Telegram</a>
      {/if}
      <a class="way" href={mailUrl(title, message)}>
        <svg viewBox="0 0 24 24" aria-hidden="true"><rect x="3" y="5.5" width="18" height="13" rx="2" /><path d="m4 7.5 8 6 8-6" /></svg>Email</a>
      <button type="button" class="way" class:done={copied === 'ok'} onclick={copy}>
        <svg viewBox="0 0 24 24" aria-hidden="true">{#if copied === 'ok'}<path d="m4.5 12.5 5 5 10-10.5" />{:else}<rect x="8.5" y="8.5" width="11.5" height="11.5" rx="2" /><path d="M15.5 5.5V5a1.5 1.5 0 0 0-1.5-1.5H5.5A2 2 0 0 0 3.5 5.5V14A1.5 1.5 0 0 0 5 15.5h.5" />{/if}</svg><span role="status">{copied === 'ok' ? 'Copiato' : 'Copia'}</span></button>
    </div>

    <p class="hint">{#if copied === 'no'}Il browser non permette la copia: il messaggio è selezionato, copialo da lì.{:else if link}Il link apre la pagina del titolo su TMDB, anche fuori casa. Nel messaggio non ci sono i tuoi abbonamenti né l'indirizzo del tuo server.{:else}Questo titolo non è su TMDB: si manda solo il testo, senza link né anteprima.{/if}</p>
    <div class="actions"><Button onclick={onclose}>Chiudi</Button></div>
  </div>
</dialog>

<style>
  dialog {
    width: min(480px, calc(100vw - 32px)); max-height: calc(100dvh - 48px); padding: 0; border: 1px solid var(--line-strong);
    border-radius: var(--radius-l); background: var(--surface); color: var(--text); overflow: auto;
  }
  dialog::backdrop { background: rgba(5, 7, 10, 0.7); }
  .panel { display: flex; flex-direction: column; gap: 16px; padding: 24px; }
  .head { display: flex; justify-content: space-between; align-items: flex-start; gap: 12px; }
  .over { font-size: 13px; color: var(--muted); }
  h2 { font-size: 22px; line-height: 1.2; overflow-wrap: anywhere; }
  .x { flex: 0 0 auto; width: 36px; height: 36px; border: 0; border-radius: 50%; background: none; color: var(--muted); font-size: 16px; cursor: pointer; }
  .x:hover { background: var(--raised); color: var(--text); }
  .msg { display: flex; flex-direction: column; gap: 6px; font-size: 13px; color: var(--muted); }
  textarea {
    width: 100%; field-sizing: content; max-height: 40dvh; resize: vertical; padding: 10px 12px; border-radius: var(--radius-s); border: 1px solid var(--line-strong);
    background: var(--card); color: var(--text); font: inherit; font-size: 15px; line-height: 1.45; overflow-wrap: anywhere;
  }
  .ways { display: grid; grid-template-columns: repeat(auto-fit, minmax(92px, 1fr)); gap: 10px; }
  .way {
    display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 6px; min-height: 72px; padding: 8px;
    border: 1px solid var(--line-btn); border-radius: 12px; background: var(--card); color: var(--text);
    font: inherit; font-size: 14px; font-weight: 600; text-decoration: none; cursor: pointer;
  }
  .way:hover { background: var(--raised); border-color: var(--text-2); }
  .way.done { border-color: var(--green); color: var(--green-text); }
  .way svg { width: 24px; height: 24px; fill: none; stroke: currentColor; stroke-width: 2; stroke-linecap: round; stroke-linejoin: round; }
  .hint { margin: 0; min-height: 40px; font-size: 13px; line-height: 1.5; color: var(--muted); }
  .actions { display: flex; justify-content: flex-end; }
</style>
