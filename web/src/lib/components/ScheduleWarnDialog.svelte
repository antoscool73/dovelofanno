<script lang="ts">
  // Avvisi dopo aver programmato una registrazione (10/12/2026): limite di registrazioni contemporanee e spazio su disco,
  // con «Libera spazio» che porta alla pagina Spazio su disco. Un popup, non righe che spingono giù la pagina.
  import Button from './Button.svelte';
  import WarnTriangle from './WarnTriangle.svelte';
  import { scheduleWarn } from '../space.svelte';
  import { router } from '../router.svelte';
  import { session } from '../session.svelte';

  const w = $derived(scheduleWarn.shown);
  // da un profilo bambino non si cancellano registrazioni: niente «Libera spazio»
  const canFree = $derived(!!w && w.space !== 'ok' && !session.profile?.isChild);

  function dialog(node: HTMLDialogElement) {
    node.showModal();
    node.addEventListener('cancel', (e) => { e.preventDefault(); scheduleWarn.close(); });
    node.addEventListener('click', (e) => { if (e.target === node) scheduleWarn.close(); });
    queueMicrotask(() => node.querySelector<HTMLButtonElement>('.actions button:last-child')?.focus());
  }

  function free() {
    scheduleWarn.close();
    router.go('/spazio');
  }

  const cap = (s: string) => s.charAt(0).toUpperCase() + s.slice(1);
</script>

{#if w}
  <dialog use:dialog aria-labelledby="sw-title">
    <div class="box">
      <h2 id="sw-title"><WarnTriangle size={26} />{w.title}, ma attenzione</h2>
      {#each w.warnings as x (x)}<p>{cap(x)}.</p>{/each}
      <div class="actions">
        {#if canFree}<Button variant="secondary" onclick={scheduleWarn.close.bind(scheduleWarn)}>OK</Button><Button variant="primary" onclick={free}>Libera spazio</Button>
        {:else}<Button variant="primary" onclick={scheduleWarn.close.bind(scheduleWarn)}>OK</Button>{/if}
      </div>
    </div>
  </dialog>
{/if}

<style>
  dialog {
    width: min(500px, calc(100vw - 32px)); padding: 0; border: 1px solid var(--line-strong);
    border-radius: var(--radius-l); background: var(--surface); color: var(--text);
  }
  dialog::backdrop { background: rgba(5, 7, 10, 0.7); }
  .box { display: flex; flex-direction: column; gap: 12px; padding: 22px 24px; }
  h2 { display: flex; align-items: center; gap: 10px; font-size: 20px; margin: 0; }
  p { margin: 0; font-size: 15px; line-height: 1.5; color: var(--text-2); }
  .actions { display: flex; justify-content: flex-end; gap: 10px; margin-top: 6px; }
</style>
