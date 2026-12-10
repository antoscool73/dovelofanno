<script lang="ts">
  // Impostazioni › Plex e Jellyfin (10/12/2026): a fine registrazione DoveLoFanno avvisa Plex e Jellyfin, così il file
  // compare subito nella loro libreria. Plex si collega con il codice di plex.tv, Jellyfin con Quick Connect (scelta di
  // Antonio del 28/11/2026: niente token da copiare). Esiti in popup, scollega con il bidone e la conferma.
  import NoticeDialog from '../lib/components/NoticeDialog.svelte';
  import Button from '../lib/components/Button.svelte';
  import { ask } from '../lib/confirm.svelte';
  import { api, ApiError, type MediaServersStatus, type MediaServerLibrary } from '../lib/api/client';

  let s = $state<MediaServersStatus | null>(null);
  let error = $state('');
  let message = $state('');
  let busy = $state(false);
  let plexCode = $state('');
  let plexUrl = $state('');
  let jfCode = $state('');
  let jfAddress = $state('');
  let path = $state('');

  async function load() {
    try { s = await api.mediaServers(); path = s.recordingsPath; error = ''; resume(); }
    catch (e) { error = e instanceof ApiError ? e.message : 'Stato di Plex e Jellyfin non letto'; }
  }
  load();

  // collegamento cominciato prima di ricaricare la pagina (10/12/2026, Antonio l'aveva ricaricata subito): il server se
  // lo ricorda, la pagina riprende ad aspettare
  function resume() {
    if (s?.plexLinking && !stopPlex) {
      plexCode = s.plexLinking.code;
      plexUrl = s.plexLinking.authUrl;
      stopPlex = poll(api.checkPlex, () => { plexCode = ''; stopPlex = null; });
    }
    if (s?.jellyfinLinking && !stopJf) {
      jfCode = s.jellyfinLinking.code;
      stopJf = poll(api.checkJellyfin, () => { jfCode = ''; stopJf = null; });
    }
  }

  async function act(f: () => Promise<unknown>, ok: string) {
    busy = true;
    error = '';
    try { await f(); if (ok) message = ok; await load(); }
    catch (e) { error = e instanceof ApiError ? e.message : 'Operazione non riuscita'; }
    finally { busy = false; }
  }

  // controllo ogni 2 secondi finché il codice non è approvato (al massimo 10 minuti, come i codici di plex.tv)
  function poll(check: () => Promise<{ state: string; message: string }>, done: () => void) {
    const until = Date.now() + 10 * 60_000;
    const t = setInterval(async () => {
      let r;
      try { r = await check(); } catch { return; }
      if (r.state === 'waiting' && Date.now() < until) return;
      clearInterval(t);
      done();
      if (r.state === 'connected') { message = r.message + '. Da adesso ogni registrazione finita viene segnalata.'; await load(); }
      else error = r.state === 'waiting' ? 'Codice scaduto: ricomincia il collegamento.' : r.message;
    }, 2000);
    return () => clearInterval(t);
  }

  let stopPlex: (() => void) | null = null;
  async function linkPlex() {
    // la finestra di plex.tv si apre subito, nel clic: aperta dopo la risposta del server il browser la bloccherebbe
    const w = window.open('about:blank', '_blank');
    busy = true;
    error = '';
    try {
      const l = await api.linkPlex();
      plexCode = l.code;
      plexUrl = l.authUrl;
      if (w) w.location.href = l.authUrl;
      stopPlex?.();
      stopPlex = poll(api.checkPlex, () => { plexCode = ''; stopPlex = null; });
    } catch (e) {
      w?.close();
      error = e instanceof ApiError ? e.message : 'plex.tv non risponde';
    } finally { busy = false; }
  }

  let stopJf: (() => void) | null = null;
  async function linkJellyfin(e: SubmitEvent) {
    e.preventDefault();
    busy = true;
    error = '';
    try {
      const l = await api.linkJellyfin(jfAddress.trim());
      jfCode = l.code;
      stopJf?.();
      stopJf = poll(api.checkJellyfin, () => { jfCode = ''; stopJf = null; });
    } catch (err) { error = err instanceof ApiError ? err.message : 'Jellyfin non risponde'; }
    finally { busy = false; }
  }

  $effect(() => () => { stopPlex?.(); stopJf?.(); });

  async function unlink(name: 'Plex' | 'Jellyfin') {
    const ok = await ask({ title: `Scollegare ${name}?`, text: `${name} non verrà più avvisato a fine registrazione. Le registrazioni e la libreria di ${name} restano come sono.`, ok: 'Scollega' });
    if (!ok) return;
    act(() => (name === 'Plex' ? api.unlinkPlex() : api.unlinkJellyfin()), `${name} scollegato.`);
  }

  async function refresh() {
    busy = true;
    error = '';
    try { message = (await api.refreshMediaServers()).message; await load(); }
    catch (e) { error = e instanceof ApiError ? e.message : 'Avviso non riuscito'; }
    finally { busy = false; }
  }

  const kinds: Record<string, string> = { movie: 'Film', show: 'Serie', other: 'Altro' };
</script>

{#snippet libs(list: MediaServerLibrary[])}
  {#if list.length > 0}
    <ul class="libs">
      {#each list as l (l.title + l.locations.join())}
        <li class:hit={l.recordings}>
          <span class="t">{l.title} <span class="muted small">· {kinds[l.kind] ?? l.kind}</span></span>
          <span class="muted small path">{l.locations.join(' · ')}</span>
          {#if l.recordings}<span class="ok small">qui arrivano le registrazioni</span>{/if}
        </li>
      {/each}
    </ul>
  {/if}
{/snippet}

{#snippet trash(label: string, onclick: () => void)}
  <span class="trash" title={label}>
    <Button {label} disabled={busy} {onclick}>
      <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M3 6h18M8 6V4a1 1 0 0 1 1-1h6a1 1 0 0 1 1 1v2M19 6l-1 14a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2L5 6M10 11v6M14 11v6" /></svg>
    </Button>
  </span>
{/snippet}

<div class="head">
  <h2>Plex e Jellyfin</h2>
  {#if s?.plexConnected || s?.jellyfinConnected}<Button disabled={busy} onclick={refresh}>Avvisa adesso</Button>{/if}
</div>
<p class="muted">Se usi Plex o Jellyfin per guardare le registrazioni, DoveLoFanno li avvisa quando una registrazione finisce: il
  file compare subito nella loro libreria, senza aspettare la loro scansione. Non serve: la libreria di DoveLoFanno funziona
  anche senza.</p>
{#if error}<p class="error" role="alert">{error}</p>{/if}
{#if message}<NoticeDialog text={message} onclose={() => (message = '')} />{/if}

{#if s}
  <section class="card">
    <div class="row">
      <h3>Plex</h3>
      {#if s.plexConnected}{@render trash('Scollega Plex', () => unlink('Plex'))}{/if}
    </div>
    {#if s.plexConnected}
      <p class="state on">● Collegato a {s.plexName} ({s.plexUrl})</p>
      {@render libs(s.plexLibraries)}
    {:else if plexCode}
      <p class="wait" role="status"><span class="spinner" aria-hidden="true"></span>Collegamento in corso: aspetto che approvi
        DoveLoFanno su plex.tv…</p>
      <p>Nella pagina di plex.tv che si è aperta entra con il tuo account Plex e approva DoveLoFanno. Poi torna qui: il
        collegamento si completa da solo, non serve ricaricare la pagina.</p>
      <p class="muted small">La pagina di plex.tv non si è aperta? <a href={plexUrl} target="_blank" rel="noopener">Aprila da qui</a>.</p>
    {:else}
      <p class="muted">Si apre plex.tv: entri con il tuo account Plex e approvi. DoveLoFanno trova da solo il server di
        casa e le sue librerie.</p>
      <div><Button variant="primary" disabled={busy} onclick={linkPlex}>Collega Plex</Button></div>
    {/if}
  </section>

  <section class="card">
    <div class="row">
      <h3>Jellyfin</h3>
      {#if s.jellyfinConnected}{@render trash('Scollega Jellyfin', () => unlink('Jellyfin'))}{/if}
    </div>
    {#if s.jellyfinConnected}
      <p class="state on">● Collegato a {s.jellyfinUrl} come {s.jellyfinUser}</p>
      {@render libs(s.jellyfinLibraries)}
    {:else if jfCode}
      <p class="wait" role="status"><span class="spinner" aria-hidden="true"></span>Collegamento in corso: aspetto il codice in
        Jellyfin…</p>
      <p>In Jellyfin apri il menu del tuo utente › <strong>Quick Connect</strong> e scrivi il codice
        <strong class="code">{jfCode}</strong>. Il collegamento si completa da solo, non serve ricaricare la pagina.</p>
      <p class="muted small">Serve un utente amministratore di Jellyfin.</p>
    {:else}
      <form class="f-row" onsubmit={linkJellyfin}>
        <label class="f-field grow">Indirizzo di Jellyfin<input bind:value={jfAddress} placeholder="http://192.168.1.10:8096" required /></label>
        <Button variant="primary" type="submit" disabled={busy || jfAddress.trim() === ''}>Collega Jellyfin</Button>
      </form>
      <p class="muted small">Ti darò un codice di 6 cifre da scrivere in Jellyfin (Quick Connect), con un utente
        amministratore. Se Quick Connect è spento, attivalo nelle impostazioni generali del server Jellyfin.</p>
    {/if}
  </section>

  {#if s.plexConnected || s.jellyfinConnected}
    <form class="card" onsubmit={(e) => { e.preventDefault(); act(() => api.setMediaRecordingsPath(path.trim()), 'Cartella salvata.'); }}>
      <h3>Dove Plex e Jellyfin vedono le registrazioni</h3>
      <p class="muted small">Di solito non serve: DoveLoFanno capisce da solo quale libreria contiene le registrazioni
        dalle cartelle (qui sopra «qui arrivano le registrazioni»). Se nessuna libreria è segnata, scrivi la cartella delle
        registrazioni come la vede Plex o Jellyfin, per esempio <code>/media/registrazioni</code>; senza, a ogni
        registrazione si fanno rileggere tutte le librerie di film o di serie.</p>
      <div class="f-row">
        <label class="f-field grow">Cartella vista da Plex e Jellyfin<input bind:value={path} placeholder="/media/registrazioni" /></label>
        <Button type="submit" disabled={busy || path.trim() === (s.recordingsPath ?? '')}>Salva</Button>
      </div>
    </form>
    {#if s.lastNotice}<p class="muted small">Ultimo avviso: {s.lastNotice}</p>{/if}
    {#if s.error}<p class="warn small">{s.error}</p>{/if}
  {/if}
{/if}

<style>
  .head { display: flex; flex-wrap: wrap; align-items: baseline; justify-content: space-between; gap: 12px; }
  h2 { font-size: 24px; }
  h3 { font-size: 17px; margin: 0; }
  p { margin: 0; }
  .muted { color: var(--muted); }
  .small { font-size: 13px; }
  .error { color: var(--rec-text); }
  .warn { color: var(--orange-text); }
  .ok { color: var(--green-text); }
  code { font-size: 13px; background: var(--raised); border-radius: 4px; padding: 1px 5px; }
  .card { display: flex; flex-direction: column; gap: 12px; background: var(--surface); border: 1px solid var(--line); border-radius: var(--radius-l); padding: 18px 20px; }
  .row { display: flex; align-items: center; justify-content: space-between; gap: 12px; min-height: 40px; }
  .state { font-weight: 600; color: var(--muted); overflow-wrap: anywhere; }
  .state.on { color: var(--green-text); }
  .code { font-size: 20px; letter-spacing: 2px; }
  .wait { display: flex; align-items: center; gap: 10px; font-weight: 600; color: var(--text); }
  .spinner { flex: none; width: 20px; height: 20px; border-radius: 50%; border: 3px solid var(--line-btn); border-top-color: var(--green); animation: spin 0.9s linear infinite; }
  @keyframes spin { to { transform: rotate(360deg); } }
  /* chi ha chiesto meno animazioni: la rotellina pulsa piano invece di girare */
  @media (prefers-reduced-motion: reduce) { .spinner { animation: breathe 2s ease-in-out infinite; } }
  @keyframes breathe { 50% { opacity: 0.4; } }
  .grow { flex: 1 1 320px; }
  .libs { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 8px; }
  .libs li { display: flex; flex-wrap: wrap; align-items: baseline; gap: 4px 12px; background: var(--card); border: 1px solid var(--line-strong); border-radius: 10px; padding: 10px 14px; }
  .libs li.hit { border-color: var(--green); }
  .libs .t { font-weight: 600; }
  .libs .path { flex: 1 1 100%; overflow-wrap: anywhere; }
  .trash { display: contents; }
  .trash :global(.btn) { padding-inline: 10px; color: var(--muted); }
  .trash :global(.btn:hover:not(:disabled)) { color: var(--orange-text); border-color: var(--orange); }
</style>
