<script lang="ts">
  // Impostazioni › Registro attività (02/12/2026): le azioni fatte sul server (programmare, cancellare, cambiare
  // impostazioni, accessi…) con chi, quando, da quale dispositivo ed esito. Solo per i profili adulti: la scheda non
  // compare ai bambini e il server risponde 403. Le letture non si registrano; si tengono 90 giorni.
  import Badge from '../lib/components/Badge.svelte';
  import Button from '../lib/components/Button.svelte';
  import { api, ApiError, type AuditRow, type Profile } from '../lib/api/client';
  import { day, time } from '../lib/format';

  let rows = $state<AuditRow[]>([]);
  let next = $state<number | null>(null);
  let profiles = $state<Profile[]>([]);
  let who = $state(0);
  let days = $state(7);
  let onlyErrors = $state(false);
  let error = $state('');
  let loading = $state(true);
  let busy = $state(false);

  api.profiles().then((p) => (profiles = p)).catch(() => {});

  async function load(more = false) {
    busy = true;
    error = '';
    try {
      const page = await api.audit({ profileId: who || undefined, days, before: more ? (next ?? undefined) : undefined, errors: onlyErrors });
      rows = more ? [...rows, ...page.items] : page.items;
      next = page.next ?? null;
    } catch (e) {
      error = e instanceof ApiError ? e.message : 'Registro non letto';
    } finally {
      busy = false;
      loading = false;
    }
  }
  $effect(() => {
    void who; void days; void onlyErrors;
    load();
  });

  /** «Chrome · Windows» dal browser della richiesta; vuoto se non si riconosce. */
  function device(ua: string): string {
    const b = /Edg\//.test(ua) ? 'Edge' : /OPR\//.test(ua) ? 'Opera' : /Firefox\//.test(ua) ? 'Firefox' : /Chrome\//.test(ua) ? 'Chrome'
      : /Safari\//.test(ua) ? 'Safari' : /curl\//.test(ua) ? 'curl' : '';
    const o = /Windows/.test(ua) ? 'Windows' : /Android/.test(ua) ? 'Android' : /iPhone|iPad/.test(ua) ? 'iOS' : /Mac OS X/.test(ua) ? 'Mac'
      : /Tizen|Web0S|SMART-TV|TV/.test(ua) ? 'TV' : /Linux/.test(ua) ? 'Linux' : '';
    return [b, o].filter(Boolean).join(' · ');
  }

  function outcome(s: number): { label: string; tone: 'green' | 'orange' | 'red' | 'neutral' } {
    if (s < 400) return { label: 'Fatto', tone: 'green' };
    if (s === 401 || s === 403 || s === 429) return { label: 'Negato', tone: 'orange' };
    if (s === 404) return { label: 'Non trovato', tone: 'neutral' };
    if (s < 500) return { label: 'Rifiutato', tone: 'orange' };
    return { label: 'Errore', tone: 'red' };
  }
</script>

<div class="head">
  <h2>Registro attività</h2>
  <span class="muted small">Le azioni che cambiano qualcosa sul server, degli ultimi 90 giorni. Le letture non si registrano.</span>
</div>

<div class="filters">
  <label class="field">Chi
    <select bind:value={who}>
      <option value={0}>Tutti</option>
      {#each profiles as p (p.id)}<option value={p.id}>{p.name}</option>{/each}
    </select>
  </label>
  <label class="field">Periodo
    <select bind:value={days}>
      <option value={1}>Ultimo giorno</option>
      <option value={7}>Ultimi 7 giorni</option>
      <option value={30}>Ultimi 30 giorni</option>
      <option value={90}>Ultimi 90 giorni</option>
    </select>
  </label>
  <label class="check"><input type="checkbox" bind:checked={onlyErrors} /> Solo quelle non riuscite</label>
</div>

{#if error}<p class="error" role="alert">{error}</p>{/if}

<div class="list" aria-busy={busy}>
  {#if !loading && rows.length === 0 && !error}
    <div class="empty">Nessuna azione in questo periodo.</div>
  {:else}
    <div class="row th" aria-hidden="true"><span>Quando</span><span>Chi</span><span>Azione</span><span>Dispositivo</span><span>Esito</span></div>
    {#each rows as r (r.id)}
      {@const o = outcome(r.status)}
      <div class="row">
        <span class="when">{day(r.at)} {time(r.at)}</span>
        <span class="who" class:none={!r.profileName}>{r.profileName || 'Nessun profilo'}</span>
        <span class="what">
          <span class="action">{r.action || r.method + ' ' + r.path}</span>
          <span class="path">{r.method} {r.path}</span>
        </span>
        <span class="dev" title={r.device}>{device(r.device) || 'Sconosciuto'}<span class="ip">{r.ip}</span></span>
        <span class="st" title={'Codice ' + r.status}><Badge tone={o.tone}>{o.label}</Badge></span>
      </div>
    {/each}
  {/if}
</div>
{#if next}<div><Button disabled={busy} onclick={() => load(true)}>{busy ? 'Un momento…' : 'Mostra le precedenti'}</Button></div>{/if}
<p class="muted small">Il profilo è quello scelto sul dispositivo in «Chi guarda?»: il server non ha utenti con password personali, quindi indica chi stava usando l’app, non lo prova.</p>

<style>
  .head { display: flex; flex-wrap: wrap; align-items: baseline; justify-content: space-between; gap: 12px; }
  h2 { font-size: 24px; }
  .muted { color: var(--muted); margin: 0; }
  .small { font-size: 13px; }
  .error { color: var(--rec-text); margin: 0; }
  .filters { display: flex; flex-wrap: wrap; align-items: flex-end; gap: 12px 16px; }
  .field { display: flex; flex-direction: column; gap: 6px; font-size: 13px; color: var(--muted); }
  .field select { min-height: 42px; min-width: 180px; padding: 0 10px; border-radius: var(--radius-s); border: 1px solid var(--line-strong); background: var(--card); color: var(--text); font-size: 15px; }
  .check { display: flex; align-items: center; gap: 8px; min-height: 42px; font-size: 15px; }
  .list { min-height: 240px; background: var(--surface); border: 1px solid var(--line); border-radius: 12px; overflow: hidden; }
  .row { display: grid; grid-template-columns: 110px 130px minmax(0, 1fr) 190px 110px; gap: 12px; align-items: center; padding: 10px 16px; border-bottom: 1px solid var(--line-soft); font-size: 14px; }
  .row:last-child { border-bottom: 0; }
  .th { font-size: 12px; font-weight: 700; color: var(--muted); text-transform: uppercase; letter-spacing: 0.03em; }
  .when { color: var(--text-2); white-space: nowrap; }
  .who { font-weight: 600; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
  .who.none { font-weight: 400; color: var(--muted); }
  .what { display: flex; flex-direction: column; gap: 2px; min-width: 0; }
  .action { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
  .path { font-size: 12px; color: var(--muted); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
  .dev { display: flex; flex-direction: column; gap: 2px; color: var(--text-2); min-width: 0; }
  .ip { font-size: 12px; color: var(--muted); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
  .empty { padding: 18px; color: var(--text-2); }
  @media (max-width: 900px) {
    .row { grid-template-columns: 90px minmax(0, 1fr) 100px; }
    .row .who, .row .dev { display: none; }
  }
</style>
