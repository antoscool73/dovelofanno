<script lang="ts">
  // Avvertenze che ogni profilo accetta la prima volta che entra (27/12/2026; dal 24/11 al 27/12 una volta per server).
  // Il testo è in lib/terms.ts.
  import Logo from '../lib/components/Logo.svelte';
  import Button from '../lib/components/Button.svelte';
  import { api, ApiError, type Profile } from '../lib/api/client';
  import { session } from '../lib/session.svelte';
  import { TERMS, TERMS_VERSION } from '../lib/terms';

  let { profile, ondone }: { profile: Profile; ondone: (p: Profile) => void } = $props();
  let ok = $state(false);
  let busy = $state(false);
  let error = $state('');

  async function accept() {
    busy = true;
    error = '';
    try {
      ondone(await api.acceptTerms(profile.id, TERMS_VERSION));
    } catch (e) {
      error = e instanceof ApiError ? e.message : 'Non salvato';
    } finally {
      busy = false;
    }
  }
</script>

<div class="wrap">
  <div class="card">
    <Logo />
    <h1>Prima di cominciare</h1>
    <p class="f-muted">Ciao {profile.name}, sei cose da sapere su DoveLoFanno. Ogni profilo le accetta la prima volta che entra.</p>
    {#if profile.isChild}<p>Questo è un profilo bambino: le avvertenze le legge e le accetta un adulto.</p>{/if}
    <ol>
      {#each TERMS as t (t.title)}
        <li><strong>{t.title}.</strong> {t.text}</li>
      {/each}
    </ol>
    {#if error}<p class="f-error" role="alert">{error}</p>{/if}
    <label class="f-check"><input type="checkbox" bind:checked={ok} /> Ho letto e accetto queste avvertenze</label>
    <div class="actions">
      <Button variant="primary" disabled={busy || !ok} onclick={accept}>Accetto, continua</Button>
      <Button disabled={busy} onclick={() => session.leave()}>Cambia profilo</Button>
    </div>
  </div>
</div>

<style>
  .wrap { min-height: 100vh; display: flex; align-items: center; justify-content: center; padding: 24px; }
  .card { width: min(680px, 100%); display: flex; flex-direction: column; gap: 16px; background: var(--surface); border: 1px solid var(--line); border-radius: var(--radius-l); padding: 28px; }
  .actions { display: flex; flex-wrap: wrap; gap: 12px; }
  h1 { font-size: 26px; margin: 0; }
  p { margin: 0; }
  ol { margin: 0; padding-left: 22px; display: flex; flex-direction: column; gap: 12px; line-height: 1.5; color: var(--text-2); }
  strong { color: var(--text); }
</style>
