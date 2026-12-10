<script lang="ts">
  import NoticeDialog from '../lib/components/NoticeDialog.svelte';
  // Impostazioni › Limiti e Impostazioni › Telegram. Dal 10/12/2026 un bot per profilo (niente bot di famiglia),
  // collegato qui, solo quello del profilo attivo (per un altro si cambia profilo, 10/12 Antonio); in Preferenze › Notifiche restano le scelte del profilo (scelta di Antonio).
  import TelegramBotCard from '../lib/components/TelegramBotCard.svelte';
  import { session } from '../lib/session.svelte';
  import Button from '../lib/components/Button.svelte';
  import { api, ApiError, type GeneralSettings } from '../lib/api/client';
  import { navigate } from '../lib/router.svelte';
  import { services } from '../lib/services.svelte';

  let { section }: { section: 'limiti' | 'notifiche' } = $props();

  let general = $state<GeneralSettings | null>(null);
  let error = $state('');
  let message = $state('');
  let busy = $state(false);

  let maxParallel = $state(''), minFree = $state(''), lowSpace = $state('');

  async function load() {
    try {
      [general] = await Promise.all([api.generalSettings(), services.load()]);
      maxParallel = String(general.maxParallel);
      minFree = String(general.minFreeGb);
      lowSpace = String(general.lowSpaceGb ?? 10);
      error = '';
    } catch (e) {
      error = e instanceof ApiError ? e.message : 'Impostazioni non lette';
    }
  }
  load();

  async function act(fn: () => Promise<unknown>, ok: string) {
    busy = true;
    message = '';
    try { await fn(); await load(); message = ok; error = ''; }
    catch (e) { error = e instanceof ApiError ? e.message : 'Non salvato'; }
    finally { busy = false; }
  }
</script>

{#if section === 'limiti'}
  <div class="head"><h2>Limiti</h2></div>
  <p class="f-muted">Prima di programmare, DoveLoFanno avvisa se si supera uno di questi limiti (si può procedere lo stesso). Le proposte scelgono il passaggio che li rispetta.</p>
  {#if error}<p class="f-error" role="alert">{error}</p>{/if}
  {#if message}<NoticeDialog text={message} onclose={() => (message = '')} />{/if}
  {#if general}
    <form class="card" onsubmit={(e) => { e.preventDefault(); act(() => api.updateGeneralSettings({ maxParallel: Number(maxParallel), minFreeGb: Number(minFree), lowSpaceGb: Number(lowSpace) }), 'Limiti salvati.'); }}>
      <div class="f-row">
        <label class="f-field">Registrazioni contemporanee al massimo (0 = nessun limite)<input bind:value={maxParallel} inputmode="numeric" size="4" /></label>
        <label class="f-field">Spazio libero da lasciare (GB)<input bind:value={minFree} inputmode="numeric" size="5" /></label>
        <label class="f-field">Triangolo giallo nella barra sotto (GB)<input bind:value={lowSpace} inputmode="numeric" size="5" /></label>
      </div>
      <p class="f-muted">Spazio libero adesso: {general.freeGb != null ? `${general.freeGb} GB` : 'non leggibile'} nella cartella {general.recordingsDir}. La stima di quanto occupa una registrazione viene dalle registrazioni già fatte sullo stesso canale (senza, 2,5 GB all'ora).</p>
      <div><Button variant="primary" type="submit" disabled={busy}>Salva</Button></div>
    </form>
  {/if}
{:else}
  <div class="head"><h2>Telegram</h2></div>
  <p class="f-muted">Ogni profilo ha il suo bot Telegram: qui si collega quello del profilo attivo. Per collegare il bot di un altro profilo, cambia profilo in alto a sinistra. Cosa arriva su Telegram e gli orari di silenzio li sceglie ogni profilo in <a href="/preferenze#notifiche" onclick={navigate}>Preferenze › Notifiche</a>. Le notifiche per tutta la famiglia (registrazioni finite) arrivano al bot di ogni profilo che le vuole. Dal bot, il pulsante «🔴 Registra» sotto proposte e avvisi programma una registrazione anche fuori casa.</p>
  {#if error}<p class="f-error" role="alert">{error}</p>{/if}
  {#if session.profile}{#key session.profile.id}<TelegramBotCard profile={session.profile} />{/key}{/if}
  <p class="f-muted">Un bot va collegato a un solo profilo e a un solo server DoveLoFanno: se due server leggono lo stesso bot, Telegram lascia leggere i messaggi a uno solo e il pulsante «Registra» smette di funzionare sull'altro.</p>
{/if}

<style>
  .head { display: flex; align-items: baseline; justify-content: space-between; }
  h2 { font-size: 24px; }
  .card { display: flex; flex-direction: column; gap: 14px; background: var(--surface); border: 1px solid var(--line); border-radius: var(--radius-l); padding: 18px 20px; }
</style>
