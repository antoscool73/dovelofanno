<script lang="ts">
  // Player della libreria: video nel browser con ripresa dal punto, salti, sottotitoli e "Segna come visto".
  // La posizione si salva ogni 10 secondi, in pausa e all'uscita; oltre il 90% il titolo diventa visto.
  import EyeIcon from '../lib/components/EyeIcon.svelte';
  import Avatar from '../lib/components/Avatar.svelte';
  import CutPanel from '../lib/components/CutPanel.svelte';
  import { canCut } from '../lib/convert.svelte';
  import Button from '../lib/components/Button.svelte';
  import { api, ApiError, type ConversionRow, type CopyPlan, type LibraryItem } from '../lib/api/client';
  import { clock } from '../lib/format';
  import { router, navigate } from '../lib/router.svelte';
  import { session } from '../lib/session.svelte';

  let { id }: { id: number } = $props();

  let item = $state<LibraryItem | null>(null);
  let error = $state('');
  let video = $state<HTMLVideoElement | null>(null);
  let stage = $state<HTMLDivElement | null>(null);
  let playing = $state(false);
  let current = $state(0);
  let duration = $state(0);
  let muted = $state(false);
  let resumedFrom = $state(0);
  let subtitle = $state('');
  let seen = $state(false);
  let preparing = $state(false);
  let controls = $state(true);
  let notice = $state('');
  let cutting = $state(false);      // taglio (23/12/2026): i comandi li ha CutPanel
  let beforeCut = 0;
  // taglio che sostituisce l'originale (27/12/2026): finché non è finito il video non si apre, perché il file cambia sotto
  // il lettore e il browser non riesce più a leggerlo; a taglio fatto si carica quello nuovo, in pausa
  let cutJob = $state<ConversionRow | null>(null);
  let version = $state(0);
  let stayPaused = false;
  let lastSaved = 0;
  let hideTimer: ReturnType<typeof setTimeout> | undefined;

  async function load() {
    try {
      item = await api.libraryItem(id, session.profile?.id);
      seen = item.watched;
      duration = item.durationS;
      error = '';
      preparing = item.copyState === 'queued' || item.copyState === 'working';
    } catch (e) {
      error = e instanceof ApiError ? (e.status === 404 ? 'File non trovato: forse è stato spostato o cancellato.' : e.message) : 'File non letto';
    }
  }
  $effect(() => { void id; void session.profile?.id; item = null; cutting = false; cutJob = null; stayPaused = false; notice = ''; resumedFrom = 0; subtitle = ''; open(id); });

  // un taglio può essere già in corso, chiesto prima o da un altro dispositivo: si guarda prima di aprire il video
  async function open(which: number) {
    const job = await pendingCut(which);
    if (which !== id) return;
    cutJob = job;
    await load();
  }
  async function pendingCut(which: number): Promise<ConversionRow | null> {
    try { return (await api.conversions()).find((c) => c.itemId === which && c.replace && (c.state === 'queued' || c.state === 'running')) ?? null; }
    catch { return null; }
  }

  $effect(() => {
    const job = cutJob?.id;
    if (job === undefined) return;
    let busy = false;
    const t = setInterval(async () => {
      if (busy) return;
      busy = true;
      try {
        const row = (await api.conversions()).find((c) => c.id === job);
        if (cutJob?.id !== job) return;
        if (row?.state === 'queued' || row?.state === 'running') { cutJob = row; return; }
        await load();
        // il file nuovo va riletto dal server: durata 0 finché non lo ha fatto
        if (cutJob?.id !== job || (row?.state === 'done' && item && item.durationS <= 0 && item.copyState !== 'failed')) return;
        reopen();
        if (row?.state === 'done') notice = 'Taglio fatto: questo è il file nuovo.';
        else if (row?.state === 'failed') error = `Taglio non riuscito, il file è rimasto com'era: ${row.error}`;
      } catch { /* server occupato o non raggiungibile: si riprova */ }
      finally { busy = false; }
    }, 2000);
    return () => clearInterval(t);
  });
  function reopen() {
    current = 0;
    resumedFrom = 0;
    stayPaused = true;
    version = Date.now();
    notice = '';
    cutJob = null;
    controls = true;
  }
  async function cancelCut() {
    if (!cutJob) return;
    try { await api.cancelConversion(cutJob.id); reopen(); notice = 'Taglio annullato.'; }
    catch { /* è appena partito: lo stato si aggiorna da solo */ }
  }

  // il file può essere stato sostituito da un taglio chiesto altrove: si aspetta o si ricarica, prima di dare errore
  async function onVideoError() {
    const which = id, size = item?.sizeBytes;
    const job = await pendingCut(which);
    if (which !== id || cutJob) return;
    if (job) { cutting = false; cutJob = job; return; }
    await load();
    if (which !== id) return;
    if (item && item.sizeBytes !== size) { cutting = false; reopen(); notice = 'Il file è cambiato: ora è quello nuovo.'; }
    else error = 'Il browser non riesce a leggere questo video.';
  }

  // copia per il browser in preparazione: si ricontrolla ogni 5 secondi
  $effect(() => {
    if (!preparing) return;
    const t = setInterval(async () => {
      await load();
      if (item?.playable) preparing = false;
    }, 5000);
    return () => clearInterval(t);
  });

  // quanto pesa la copia e quanto spazio resta (23/12/2026, Antonio): si dice prima di farla
  let plan = $state<CopyPlan | null>(null);
  const gb = (x: number) => `${x.toLocaleString('it-IT', { maximumFractionDigits: x < 10 ? 1 : 0 })} GB`;
  $effect(() => {
    const it = item;
    if (!it || it.playable || preparing) { plan = null; return; }
    api.copyPlan(it.id).then((p) => { if (item?.id === it.id) plan = p; }).catch(() => { /* senza stima si prepara lo stesso */ });
  });

  async function prepare() {
    if (!item) return;
    try { await api.prepareItem(item.id, session.profile?.id); preparing = true; notice = ''; }
    catch (e) { error = e instanceof ApiError ? e.message : 'Copia non avviata'; }
  }

  function onLoaded() {
    if (!video || !item) return;
    duration = video.duration || item.durationS;
    // si riprende dal punto, ma non negli ultimi 30 secondi
    if (item.positionS > 10 && item.positionS < duration - 30) {
      video.currentTime = item.positionS;
      resumedFrom = item.positionS;
    }
    if (stayPaused) { stayPaused = false; return; }
    video.play().catch(() => { /* il browser chiede un clic per partire: resta in pausa */ });
  }

  async function save(force = false, keepalive = false) {
    const prof = session.profile;
    // mentre si cercano i punti di taglio la posizione non è quella di chi guarda
    if (!prof || !item || !video || cutting) return;
    const now = Date.now();
    if (!force && now - lastSaved < 10_000) return;
    lastSaved = now;
    const r = await api.saveProgress(prof.id, item.id, video.currentTime, duration, keepalive);
    if (r.watched && !seen) { seen = true; notice = 'Segnato come visto.'; }
  }

  function onTime() {
    if (!video) return;
    current = video.currentTime;
    save();
  }

  function toggle() {
    if (!video) return;
    if (video.paused) video.play().catch(() => {});
    else video.pause();
  }

  function skip(s: number) {
    if (!video) return;
    video.currentTime = Math.min(Math.max(0, video.currentTime + s), duration || video.duration);
    poke();
  }

  function seek(e: Event) {
    if (!video) return;
    video.currentTime = Number((e.currentTarget as HTMLInputElement).value);
  }

  function restart() {
    if (!video) return;
    video.currentTime = 0;
    resumedFrom = 0;
    video.play().catch(() => {});
  }

  function toggleMute() {
    if (!video) return;
    video.muted = !video.muted;
    muted = video.muted;
  }

  async function fullscreen() {
    if (!stage) return;
    if (document.fullscreenElement) await document.exitFullscreen().catch(() => {});
    else await stage.requestFullscreen().catch(() => {});
  }

  function startCut() {
    if (!video) return;
    video.pause();
    save(true);
    beforeCut = video.currentTime;
    resumedFrom = 0;
    cutting = true;
  }
  function endCut(job: ConversionRow | null = null) {
    if (video) { video.pause(); video.currentTime = beforeCut; }
    cutting = false;
    controls = true;
    cutJob = job;
  }

  async function markSeen() {
    const prof = session.profile;
    if (!prof || !item) return;
    try { await api.itemWatched(prof.id, item.id); seen = true; notice = 'Segnato come visto.'; }
    catch (e) { error = e instanceof ApiError ? e.message : 'Non segnato'; }
  }

  // sottotitoli: una sola traccia attiva per volta
  $effect(() => {
    if (!video) return;
    const tracks = video.textTracks;
    for (let i = 0; i < tracks.length; i++) {
      const t = tracks[i]!;
      t.mode = t.id === subtitle ? 'showing' : 'disabled';
    }
  });

  function poke() {
    controls = true;
    clearTimeout(hideTimer);
    hideTimer = setTimeout(() => { if (playing && !cutting) controls = false; }, 3000);
  }

  function onKey(e: KeyboardEvent) {
    const t = e.target as HTMLElement;
    if (t.tagName === 'INPUT' || t.tagName === 'SELECT' || t.tagName === 'BUTTON') return;
    if (e.key === ' ' || e.key === 'k') { e.preventDefault(); toggle(); }
    else if (e.key === 'ArrowLeft') { e.preventDefault(); skip(-10); }
    else if (e.key === 'ArrowRight') { e.preventDefault(); skip(30); }
    else if (e.key === 'f') fullscreen();
    else if (e.key === 'm') toggleMute();
  }

  function leave() {
    save(true, true);
    if (router.depth > 0) history.back();
    else router.go('/libreria');
  }

  $effect(() => {
    const before = () => { save(true, true); };
    window.addEventListener('pagehide', before);
    return () => { window.removeEventListener('pagehide', before); before(); };
  });

  const ended = $derived(duration > 0 && current >= duration - 1 && !playing);
</script>

<svelte:window onkeydown={onKey} />

<div class="stage" bind:this={stage} onmousemove={poke} role="presentation" class:cutting class:hide={!controls && playing}>
  {#if error && !item}
    <div class="center"><p class="error" role="alert">{error}</p><Button onclick={leave}>Indietro</Button></div>
  {:else if !item}
    <p class="center muted" role="status">Un momento…</p>
  {:else}
    {#if cutJob}
      <div class="center prep">
        <h2>{cutJob.state === 'queued' ? 'Taglio in coda' : 'Taglio in corso'}</h2>
        <p role="status">Il file tagliato prenderà il posto di questo: appena è pronto si apre qui. Puoi uscire, il server va avanti e alla fine arriva una notifica.</p>
        <Button onclick={cancelCut} disabled={cutJob.state !== 'queued'}>Annulla il taglio</Button>
      </div>
    {:else if item.playable}
      <!-- svelte-ignore a11y_media_has_caption -->
      <video
        bind:this={video}
        src={api.streamUrl(item.id, version)}
        preload="metadata"
        playsinline
        onloadedmetadata={onLoaded}
        ontimeupdate={onTime}
        onplay={() => { playing = true; poke(); }}
        onpause={() => { playing = false; controls = true; save(true); }}
        onended={() => { playing = false; controls = true; save(true); }}
        onclick={toggle}
        onerror={onVideoError}
      >
        {#each item.subtitles as s (s.id)}
          <track id={s.id} kind="subtitles" label={s.label} srclang={s.language || undefined} src={api.subtitleUrl(item.id, s.id)} />
        {/each}
      </video>
    {:else}
      <div class="center prep">
        <h2>{item.title}</h2>
        {#if preparing}
          <p role="status">Preparo il file per il browser… Con video e audio già adatti bastano pochi minuti; con una ricodifica completa può volerci quanto la durata del film. Puoi chiudere: la copia va avanti sul server e quando è pronta arriva una notifica.</p>
        {:else if item.copyState === 'failed'}
          <p class="error">Il file non si legge o la copia non è riuscita. Prova ad aprirlo con un altro programma.</p>
          {@render space()}
          <Button variant="primary" onclick={prepare} disabled={plan?.fits === false}>Riprova</Button>
        {:else}
          <p>Questo file ({item.videoCodec.toUpperCase() || 'video'}{item.audioCodec ? ' + ' + item.audioCodec.toUpperCase() : ''}) va preparato per il browser: il server ne fa una copia che si guarda ovunque, senza toccare l'originale.</p>
          {@render space()}
          <Button variant="primary" size="l" onclick={prepare} disabled={plan?.fits === false}>Prepara per il browser</Button>
        {/if}
      </div>
    {/if}

    <div class="top">
      <button type="button" class="round" aria-label="Indietro" onclick={leave}>
        <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M15 18l-6-6 6-6" /></svg>
      </button>
      <div class="ttl">
        <h1>{item.title}</h1>
        {#if item.subtitle}<div class="sub">{item.subtitle}</div>{/if}
      </div>
      <div class="spacer"></div>
      {#if session.profile}
        <a href="/profili" onclick={navigate} class="prof" aria-label="Profilo attivo: {session.profile.name}. Cambia profilo">
          <Avatar name={session.profile.name} color={session.profile.avatar} icon={session.profile.icon} /><span>{session.profile.name}</span>
        </a>
      {/if}
    </div>

    {#if resumedFrom > 0 && current < resumedFrom + 20}
      <div class="resume" role="status">
        <span>Ripreso da {clock(resumedFrom)}</span>
        <button type="button" class="ghost" onclick={restart}>Ricomincia dall'inizio</button>
      </div>
    {/if}
    {#if ended && item.nextItemId && !cutting}
      <div class="resume">
        <span>Episodio finito.</span>
        <a class="ghost" href="/guarda/{item.nextItemId}" onclick={navigate}>Episodio successivo ›</a>
      </div>
    {/if}

    {#if cutJob}<!-- niente comandi: non c'è un video da guidare -->
    {:else if item.playable && cutting && video}
      <CutPanel {item} {video} {current} {duration} {playing} onclose={endCut} />
    {:else if item.playable}
      <div class="bar">
        <div class="seek">
          <span>{clock(current)}</span>
          <input type="range" min="0" max={Math.max(1, Math.floor(duration))} step="1" value={Math.floor(current)} oninput={seek} aria-label="Posizione nel video" />
          <span>{clock(duration)}</span>
        </div>
        <div class="btns">
          <button type="button" class="play" aria-label={playing ? 'Pausa' : 'Riproduci'} onclick={toggle}>
            {#if playing}
              <svg width="20" height="20" viewBox="0 0 24 24" fill="currentColor" aria-hidden="true"><rect x="6" y="5" width="4" height="14" rx="1" /><rect x="14" y="5" width="4" height="14" rx="1" /></svg>
            {:else}
              <svg width="20" height="20" viewBox="0 0 24 24" fill="currentColor" aria-hidden="true"><path d="M8 5v14l11-7z" /></svg>
            {/if}
          </button>
          <button type="button" class="txt" aria-label="Indietro di 10 secondi" onclick={() => skip(-10)}>−10 s</button>
          <button type="button" class="txt" aria-label="Avanti di 30 secondi" onclick={() => skip(30)}>+30 s</button>
          <button type="button" class="icon" aria-label={muted ? 'Riattiva l\'audio' : 'Togli l\'audio'} aria-pressed={muted} onclick={toggleMute}>
            <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M4 9v6h4l5 4V5L8 9z" />{#if muted}<path d="M17 9l5 5M22 9l-5 5" />{:else}<path d="M16.5 8.5a5 5 0 010 7" />{/if}</svg>
          </button>
          <div class="spacer"></div>
          {#if item.audioTracks.length > 1}
            <span class="info" title="Nel browser si sente la prima traccia; la copia per il browser mette l'italiano per prima">Audio: {item.audioTracks[0]?.title}</span>
          {/if}
          {#if item.subtitles.length > 0}
            <label class="sel">
              <span class="sr-only">Sottotitoli</span>
              <select bind:value={subtitle}>
                <option value="">Sottotitoli: no</option>
                {#each item.subtitles as s (s.id)}<option value={s.id}>{s.label}</option>{/each}
              </select>
            </label>
          {/if}
          <button type="button" class="out" aria-pressed={seen} onclick={markSeen} disabled={seen}>
            <EyeIcon filled={seen} />{seen ? 'Visto' : 'Segna come visto'}
          </button>
          {#if item.nextItemId}<a class="out" href="/guarda/{item.nextItemId}" onclick={navigate}>Episodio successivo</a>{/if}
          {#if session.profile && !session.profile.isChild && canCut(item.fileName)}
            <button type="button" class="icon" aria-label="Taglia: togli le parti che non servono" title="Taglia: togli le parti che non servono" onclick={startCut}>
              <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><circle cx="6" cy="6" r="3" /><circle cx="6" cy="18" r="3" /><path d="M20 4 8.1 15.9M14.5 14.5 20 20M8.1 8.1 12 12" /></svg>
            </button>
          {/if}
          <button type="button" class="icon" aria-label="Schermo intero" onclick={fullscreen}>
            <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M4 9V4h5M20 9V4h-5M4 15v5h5M20 15v5h-5" /></svg>
          </button>
        </div>
        {#if notice}<p class="ok" role="status">{notice}</p>{/if}
        {#if error}<p class="error" role="alert">{error}</p>{/if}
      </div>
    {/if}
  {/if}
</div>

<!-- lo spazio prima di preparare: altezza riservata, così il pulsante non si sposta quando arriva la stima -->
{#snippet space()}
  <p class="space" class:warn={plan?.low} role="status">
    {#if plan}
      {#if !plan.fits && plan.freeGb != null}Non c'è posto: la copia può pesare {gb(plan.copyGb)} e sul disco del server ci sono {gb(plan.freeGb)} liberi, di cui {gb(plan.minFreeGb ?? 1)} da lasciare.{#if !session.profile?.isChild} <a href="/spazio#copie" onclick={navigate}>Libera spazio</a>{/if}
      {:else}La copia occuperà circa {gb(plan.copyGb)} sul disco del server{plan.afterGb != null ? `: ne resteranno liberi ${gb(plan.afterGb)}` : ''}.{plan.low ? ' Lo spazio sta finendo.' : ''}{/if}
      {plan.how === 'full' ? 'Video ricodificato, con una piccola perdita di qualità.' : 'Il video resta identico.'}
    {/if}
  </p>
{/snippet}

<style>
  .stage { position: fixed; inset: 0; background: #000; color: var(--text); display: flex; flex-direction: column; z-index: 10; }
  .stage.hide { cursor: none; }
  .stage.hide .top, .stage.hide .bar { opacity: 0; pointer-events: none; }
  video { position: absolute; inset: 0; width: 100%; height: 100%; object-fit: contain; background: #000; }
  /* nel taglio il video sta tutto sopra il pannello */
  .stage.cutting video { height: calc(100% - 270px); }
  .center { position: absolute; inset: 0; display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 16px; padding: 24px; text-align: center; }
  .prep { max-width: 640px; margin: 0 auto; }
  .prep h2 { font-size: 26px; }
  .prep p { color: var(--text-2); line-height: 1.6; margin: 0; }
  .prep .space { min-height: 3.2em; font-size: 14px; }
  .prep .space.warn { color: var(--orange-text); }
  .muted { color: var(--muted); }
  .error { color: var(--rec-text); margin: 0; }
  .ok { color: var(--green-text); margin: 0; font-size: 14px; }
  .top { position: relative; display: flex; align-items: center; gap: 16px; padding: 20px 32px; background: linear-gradient(rgba(0, 0, 0, 0.7), rgba(0, 0, 0, 0)); transition: opacity 0.3s; }
  .round { width: 44px; height: 44px; border-radius: 50%; border: 0; display: flex; align-items: center; justify-content: center; background: rgba(255, 255, 255, 0.12); color: var(--text); cursor: pointer; flex: 0 0 auto; }
  .ttl { min-width: 0; display: flex; flex-direction: column; gap: 2px; }
  h1 { font-size: 20px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
  .sub { font-size: 13px; color: var(--text-2); }
  .spacer { flex: 1 1 0; }
  .prof { display: flex; align-items: center; gap: 10px; min-height: 44px; padding: 4px 12px 4px 4px; border-radius: 12px; background: rgba(255, 255, 255, 0.12); color: var(--text); text-decoration: none; font-size: 14px; font-weight: 600; }
  .resume { position: absolute; left: 50%; bottom: 150px; transform: translateX(-50%); display: flex; flex-wrap: wrap; align-items: center; gap: 14px; background: rgba(13, 16, 21, 0.88); border: 1px solid var(--line-strong); border-radius: 12px; padding: 10px 12px 10px 18px; font-size: 14px; }
  .ghost { min-height: 36px; padding: 0 14px; border-radius: 8px; border: 1px solid var(--line-btn); background: none; color: var(--text); font-size: 14px; cursor: pointer; display: inline-flex; align-items: center; text-decoration: none; }
  .bar { position: absolute; left: 0; right: 0; bottom: 0; padding: 18px 32px 26px; background: linear-gradient(rgba(0, 0, 0, 0), rgba(0, 0, 0, 0.8)); display: flex; flex-direction: column; gap: 12px; transition: opacity 0.3s; }
  .seek { display: flex; align-items: center; gap: 14px; font-size: 13px; color: var(--text-2); font-variant-numeric: tabular-nums; }
  .seek input { flex: 1 1 0; accent-color: var(--blue); height: 24px; margin: 0; cursor: pointer; }
  .btns { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; }
  .play { width: 48px; height: 48px; border-radius: 50%; border: 0; background: var(--text); color: var(--bg); display: flex; align-items: center; justify-content: center; cursor: pointer; }
  .txt { min-width: 48px; height: 48px; padding: 0 10px; border-radius: 10px; border: 0; background: none; color: var(--text); font-size: 14px; font-weight: 600; cursor: pointer; }
  .icon { width: 48px; height: 48px; border-radius: 10px; border: 0; background: none; color: var(--text); display: flex; align-items: center; justify-content: center; cursor: pointer; }
  .out { display: inline-flex; align-items: center; gap: 8px; min-height: 44px; padding: 0 14px; border-radius: 10px; border: 1px solid var(--line-btn); background: none; color: var(--text); font-size: 14px; cursor: pointer; text-decoration: none; }
  .out:disabled { color: var(--green-text); border-color: transparent; cursor: default; }
  .info { font-size: 13px; color: var(--text-2); padding: 0 6px; }
  .sel select { min-height: 44px; padding: 0 12px; border-radius: 10px; border: 1px solid var(--line-btn); background: rgba(13, 16, 21, 0.8); color: var(--text); font-size: 14px; }
  @media (max-width: 720px) {
    .stage.cutting video { height: calc(100% - 395px); }
    .top { padding: 12px 16px; }
    .prof span { display: none; }
    .bar { padding: 12px 16px 18px; }
    .resume { bottom: 170px; width: calc(100% - 32px); }
  }
</style>
