<script lang="ts">
  // Scheda dell'opera: risponde in quest'ordine a "è in casa?", "passa in TV?", "dov'è in streaming?".
  import { canConvert, openConvert } from '../lib/convert.svelte';
  import SeenButton from '../lib/components/SeenButton.svelte';
  import { providerUrl } from '../lib/providerLinks';
  import SeenMark from '../lib/components/SeenMark.svelte';
  import { recordChoice } from '../lib/series.svelte';
  import Badge from '../lib/components/Badge.svelte';
  import PosterImg from '../lib/components/PosterImg.svelte';
  import Button from '../lib/components/Button.svelte';
  import RecordButton from '../lib/components/RecordButton.svelte';
  import AlertDialog from '../lib/components/AlertDialog.svelte';
  import ServiceIcon from '../lib/components/ServiceIcon.svelte';
  import IconButton from '../lib/components/IconButton.svelte';
  import ActionIcon from '../lib/components/ActionIcon.svelte';
  import ShareDialog from '../lib/components/ShareDialog.svelte';
  import { shareText, tmdbUrl } from '../lib/share';
  import ListPickerDialog from '../lib/components/ListPickerDialog.svelte';
  import AbbinaDialog from './AbbinaDialog.svelte';
  import { inMySubscriptions, payPlatform, streamingFor } from '../lib/pay';
  import { platforms } from '../lib/platforms.svelte';
  import { api, ApiError, type GuideProgramme, type WorkDetail } from '../lib/api/client';
  import { between, clock, day, episodeOf, fileName, minutes, range, recordingTitle, time, vote } from '../lib/format';
  import { router, navigate } from '../lib/router.svelte';
  import { ask } from '../lib/confirm.svelte';
  import { seenState } from '../lib/seen.svelte';
  import { session } from '../lib/session.svelte';
  import { scheduleWarn } from '../lib/space.svelte';

  let { id }: { id: number } = $props();

  let w = $state<WorkDetail | null>(null);
  let hasTmdbKey = $state(true);
  let error = $state('');
  let busy = $state<number | null>(null);
  // messaggi in un riquadro fisso in basso che sparisce da solo: niente righe che spostano la pagina (30/11/2026)
  let notice = $state('');
  $effect(() => {
    if (!notice) return;
    const t = setTimeout(() => (notice = ''), 6000);
    return () => clearTimeout(t);
  });
  // "Abbina di nuovo…" su un file in casa abbinato al titolo sbagliato: dopo, si va alla scheda giusta
  let rematch = $state<number | null>(null);
  function rematched(it: { workId?: number | null }) {
    rematch = null;
    if (it.workId != null && it.workId !== w?.id) router.go(`/opera/${it.workId}`);
    else { notice = 'Abbinamento salvato.'; load(); }
  }
  const kindOf = (k: string | undefined) => (k === 'film' || k === 'series' || k === 'documentary' || k === 'programme' ? k : null);

  let mySubs = $state<string[]>([]);
  let ignored = $state(false);
  let ignoredKey = $state('');

  // "Avvisami" si apre nel popup comune (25/11/2026, Antonio: come in Cerca e in I miei avvisi, sganciato dalla pagina)
  let alertsOpen = $state(false);
  let activeAlerts = $state(0);
  function openAlerts() {
    alertsOpen = true;
    listsOpen = false;
  }

  async function load() {
    try {
      w = await api.work(id, session.profile?.id);
      error = '';
      // la chiave TMDB serve solo a dire perché mancano le piattaforme (20/11/2026: il messaggio usciva anche con la chiave)
      if (!w.tmdbId) api.ratingSettings().then((r) => (hasTmdbKey = r.hasTmdbKey)).catch(() => {});
      const prof = session.profile;
      if (prof) {
        api.profileSubscriptions(prof.id).then((s) => (mySubs = s.services)).catch(() => {});
        api.ignored(prof.id).then((l) => { const i = w ? l.find((x) => x.title === w!.title) : undefined; ignored = !!i; ignoredKey = i?.workKey ?? ''; }).catch(() => {});
        api.alerts(prof.id, id).then((l) => (activeAlerts = l.filter((a) => a.active).length)).catch(() => {});
      }
      if (location.hash === '#avvisami' && prof) openAlerts();
    } catch (e) {
      error = e instanceof ApiError ? (e.status === 404 ? 'Opera non trovata.' : e.message) : 'Scheda non letta';
    }
  }
  $effect(() => { void id; w = null; load(); });

  // trama, regia, attori, paese: dalla guida se TMDB non li ha (regia e attori da TMDB dal 24/11/2026)
  const first = $derived(w?.airings[0] ?? null);
  const plot = $derived(w?.overview || first?.description || '');
  // telefono (04/12/2026): trama tagliata a quattro righe con «Altro», come Netflix e JustWatch, così «Guarda» resta in vista
  let plotOpen = $state(false);
  const runtime = $derived(w?.runtimeMin ?? (first ? Math.round(between(first.start, first.stop)) : null));
  // genere e anno da TMDB, poi dalla guida (24/11/2026: Rai Movie dava «Per qualche dollaro in più» come Film del 2019, non Western del 1966)
  const genre = $derived(w?.genres?.length ? w.genres.slice(0, 3).join(', ') : first ? first.sub || first.group : '');
  const year = $derived(w?.tmdbYear || w?.year || 0);
  const directors = $derived(w?.directors || first?.directors || '');
  const actors = $derived(w?.actors || first?.actors || '');
  const nextRecordable = $derived(w?.airings.find((a) => a.channelId != null) ?? null);

  const stars = [1, 2, 3, 4, 5];
  const words = ['Non votato', 'Brutto', 'Così così', 'Buono', 'Molto bello', 'Bellissimo'];

  async function setStars(n: number) {
    const prof = session.profile;
    if (!prof || !w) return;
    const value = w.stars === n ? null : n;
    try { await api.setStars(prof.id, w.id, value); w.stars = value; }
    catch (e) { error = e instanceof ApiError ? e.message : 'Voto non salvato'; }
  }

  // il voto messo per sbaglio si cancella con il bidone accanto al giudizio (30/11/2026, Antonio), con conferma
  async function clearStars() {
    const prof = session.profile;
    if (!prof || !w || w.stars == null) return;
    if (!(await ask({ title: `Cancellare il tuo voto a «${w.title}»?`, text: 'Lo rimetti quando vuoi toccando le stelle.', ok: 'Cancella il voto' }))) return;
    try { await api.setStars(prof.id, w.id, null); w.stars = null; }
    catch (e) { error = e instanceof ApiError ? e.message : 'Voto non cancellato'; }
  }

  async function record(a: GuideProgramme) {
    if (a.channelId == null) return;
    if (a.scheduled) { router.go('/registrazioni'); return; }
    const how = await recordChoice(a);
    if (how === null) return;
    if (how === 'series') { await load(); return; }
    busy = a.id;
    notice = '';
    try {
      const r = await api.scheduleRecording({ channelId: a.channelId, title: recordingTitle({ ...a, title: w?.title ?? a.title }), start: a.start, stop: a.stop, ...how, programmeId: a.id, profileId: session.profile?.id ?? null });
      // il pulsante diventa «Programmato»: le avvertenze (limite, spazio su disco) in un popup con «Libera spazio»
      scheduleWarn.show(r);
      await load();
    } catch (e) {
      error = e instanceof ApiError ? e.message : 'Registrazione non programmata';
    } finally {
      busy = null;
    }
  }

  // «Non proporre più» acceso e spento con lo stesso pulsante (30/11/2026, Antonio)
  async function noMore() {
    const prof = session.profile;
    if (!prof || !w) return;
    try {
      if (ignored) {
        const key = ignoredKey || (await api.ignored(prof.id)).find((x) => x.title === w!.title)?.workKey || '';
        if (key) await api.unignore(prof.id, key);
        ignored = false;
        ignoredKey = '';
      } else {
        await api.ignore(prof.id, w.id);
        ignored = true;
        ignoredKey = (await api.ignored(prof.id)).find((x) => x.title === w!.title)?.workKey ?? '';
      }
    } catch (e) { error = e instanceof ApiError ? e.message : 'Non salvato'; }
  }

  // "Visto" (26/11/2026): l'occhio comune (SeenButton) segna o toglie il visto, anche dei file in casa e degli episodi;
  // poi si rilegge la scheda. Nessuna scritta sotto i pulsanti (30/11/2026, Antonio: non deve far ballare la pagina):
  // Titolo visto e senza voto: «Il tuo voto» in verde e le stelle con il bordo bianco (anche dopo aver cancellato il voto). Togliere
  // il visto non tocca il voto.
  const rateHint = $derived(!!w && w.stars == null && seenState.has(w.id));
  async function seenChanged() {
    const prof = session.profile;
    if (!prof || !w) return;
    try {
      w = await api.work(w.id, prof.id);
    } catch (e) {
      error = e instanceof ApiError ? e.message : 'Scheda non riletta';
    }
  }

  // file in casa: si riprende quello iniziato, altrimenti il primo non visto (per le serie, in ordine di episodio)
  const playFile = $derived.by(() => {
    const f = w?.files ?? [];
    return f.find((x) => x.positionS > 0 && !x.watched) ?? f.find((x) => !x.watched) ?? f[0] ?? null;
  });
  const episodes = $derived((w?.files ?? []).some((f) => f.episode != null));

  // «Condividi» (29/12/2026, Antonio): un messaggio con il link a TMDB, che si apre anche fuori casa
  let shareOpen = $state(false);

  // liste (30/11/2026, Antonio): un solo «più» apre il popup con La mia lista, la lista di famiglia e le altre; acceso (spunta)
  // quando il titolo è in almeno una lista. Chiuso il popup si rilegge la scheda per il pulsante (spunta e fumetto con i nomi).
  let listsOpen = $state(false);
  function openLists() {
    listsOpen = true;
    alertsOpen = false;
  }
  async function listsClosed() {
    listsOpen = false;
    const prof = session.profile;
    if (!prof || !w) return;
    try { w = await api.work(w.id, prof.id); } catch { /* resta la scheda di prima */ }
  }
  const listNames = $derived((w?.lists ?? []).map((l) => (l.isTonight ? 'La mia lista' : l.name)));

  // l'abbonamento si divide in due: le piattaforme che ho (si vede subito) e quelle che non ho
  const kinds: Record<string, string> = { mine: 'Nei tuoi abbonamenti', subscription: 'Non nei tuoi abbonamenti', free: 'Gratis', rent: 'A noleggio', buy: 'In vendita' };
  const byKind = $derived.by(() => {
    const m = new Map<string, string[]>();
    for (const a of w?.availability ?? []) {
      const k = a.kind === 'subscription' && streamingFor({ streaming: [a.platform] }, mySubs).length > 0 ? 'mine' : a.kind;
      m.set(k, [...(m.get(k) ?? []), a.platform]);
    }
    // "Amazon Prime Video with Ads" non si ripete se c'è già "Amazon Prime Video"
    const tidy = (l: string[]) => l.filter((n) => {
      const base = n.replace(/ (basic |standard )?with ads$/i, '');
      return base === n || !l.some((x) => x.toLowerCase() === base.toLowerCase());
    });
    return ['mine', 'free', 'subscription', 'rent', 'buy'].filter((k) => m.has(k)).map((k) => ({ kind: k, label: kinds[k] ?? k, names: tidy(m.get(k)!) }));
  });
  // prima dove non pago, poi a pagamento (Antonio, 24/11/2026): il passaggio in TV si divide nel primo che vedo (in chiaro
  // o in un mio abbonamento) e nel primo su un canale a pagamento che non ho
  const freeAiring = $derived(w?.airings.find((a) => !payPlatform(a) || inMySubscriptions(a, mySubs)) ?? null);
  const paidAiring = $derived(w?.airings.find((a) => !!payPlatform(a) && !inMySubscriptions(a, mySubs)) ?? null);
  // «In TV» elenca solo i passaggi che il profilo vede (02/12/2026): quelli sui canali a pagamento che non ha sono
  // riassunti in una riga, e il primo resta in Dove Lo Fanno con «A pagamento»
  const seenAirings = $derived(w?.airings.filter((a) => inMySubscriptions(a, mySubs)) ?? []);
  const paidAirings = $derived(w?.airings.filter((a) => !inMySubscriptions(a, mySubs)) ?? []);
  const paidPlatforms = $derived([...new Set(paidAirings.map((a) => payPlatform(a)).filter((x): x is string => !!x))]);
  const freeKinds = $derived(byKind.filter((k) => k.kind === 'mine' || k.kind === 'free'));
  const paidKinds = $derived(byKind.filter((k) => k.kind !== 'mine' && k.kind !== 'free'));
  const watchLink = $derived(w?.availability.find((a) => a.link)?.link ?? '');
  // originale della piattaforma appena uscito: dedotto dall'uscita, JustWatch non lo ha ancora in catalogo
  const fromRelease = $derived((w?.availability ?? []).filter((a) => a.source === 'release').map((a) => a.platform));

  // banner (25/11/2026, Antonio: «sempre uno zoom della locandina»): l'immagine di scena TMDB, poi quella della guida,
  // poi la locandina ingrandita e tagliata (più grande per non sgranare, sfocata: heroZoom)
  const heroZoom = $derived(!w?.backdrop && !first?.icon && !!w?.poster);
  const heroImage = $derived(w?.backdrop || first?.icon || (w?.poster ?? '').replace('/t/p/w500/', '/t/p/w780/'));

  const recordLabel = (a: GuideProgramme) => {
    if (new Date(a.start).getTime() < Date.now()) return 'Registra da adesso';
    const d = day(a.start);
    return d === 'Stasera' || d === 'Oggi' ? `Registra ${d.toLowerCase()}` : `Registra ${d.toLowerCase()} ${time(a.start)}`;
  };
</script>

{#if error && !w}
  <section class="pad"><p class="error" role="alert">{error}</p><Button onclick={() => router.back()}>Indietro</Button></section>
{:else if !w}
  <p class="pad muted" role="status">Un momento…</p>
{:else}
  <!-- «Dove Lo Fanno» è il cuore della scheda (06/12/2026, Antonio): sullo schermo largo sta a destra della trama, sopra il
       banner e semitrasparente, e scorre per conto suo; sul telefono viene subito dopo il banner -->
  <div class="layout">
  <section class="hero">
    {#if heroImage}<img class="backdrop" class:zoom={heroZoom} src={heroImage} alt="" referrerpolicy="no-referrer" />{:else}<div class="hero-word" aria-hidden="true">{w.title}</div>{/if}
    <div class="hero-in">
      <div class="poster">
        <PosterImg src={w.poster || first?.icon || ''} title={w.title} />
      </div>
      <div class="info">
        {#if w.parentId}<a class="parent" href="/opera/{w.parentId}" onclick={navigate}>{w.parentTitle}</a>{/if}
        <h1>{w.title}</h1>
        {#if w.originalTitle && w.originalTitle !== w.title}<div class="orig">{w.originalTitle}</div>{/if}
        <div class="facts">
          {#if year}<span>{year}</span>{/if}
          {#if genre}<span>{genre}</span>{/if}
          {#if runtime}<span>{minutes(runtime)}</span>{/if}
          {#if first?.country}<span>{first.country}</span>{/if}
          {#if w.rating != null}<Badge tone="blue">★ {vote(w.rating)} {w.ratingSource}</Badge>{:else if w.kind !== 'programme' && w.kind !== 'episode'}<span title="Voto non ancora disponibile: IMDb non ha ancora il titolo e su TMDB ha meno di 20 voti">★ N/A</span>{/if}
        </div>
        {#if plot}
          <div class="plotbox">
            <p class="plot" class:clamp={!plotOpen}>{plot}</p>
            {#if plot.length > 180}<button type="button" class="moreplot" aria-expanded={plotOpen} onclick={() => (plotOpen = !plotOpen)}>{plotOpen ? 'Meno' : 'Altro'}</button>{/if}
          </div>
        {/if}
        {#if directors || actors}
          <p class="credits">{directors ? `${w.kind === 'series' ? 'Ideata da' : 'Regia di'} ${directors}` : ''}{directors && actors ? ' · ' : ''}{actors ? `Con ${actors}` : ''}</p>
        {/if}
        {#if session.profile}
          <div class="stars" class:hint={rateHint} role="group" aria-label="Il tuo voto">
            <span class="muted rate-label">Il tuo voto</span>
            {#each stars as n (n)}
              <button type="button" class="star" class:on={(w.stars ?? 0) >= n} aria-label="{n} {n === 1 ? 'stella' : 'stelle'}" aria-pressed={w.stars === n} onclick={() => setStars(n)}>★</button>
            {/each}
            <span class="muted small">{words[w.stars ?? 0]}</span>
            {#if w.stars != null}
              <button type="button" class="trash" aria-label="Cancella il tuo voto" title="Cancella il voto" onclick={clearStars}>
                <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M3 6h18M8 6V4a1 1 0 0 1 1-1h6a1 1 0 0 1 1 1v2M19 6l-1 14a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2L5 6M10 11v6M14 11v6" /></svg>
              </button>
            {/if}
          </div>
        {/if}
        <!-- pulsanti (30/11/2026, Antonio): Guarda e Registra con la scritta, il resto a icone tonde tutte uguali con il fumetto
             al passaggio del mouse (sui telefoni una parola sotto): trailer = ciak, liste = più, visto = occhio, avvisi =
             campanella, non proporre più = divieto, condividi = tre punti collegati. Acceso = pieno chiaro (il visto verde). -->
        <div class="actions">
          {#if playFile || nextRecordable}
            <div class="main-acts">
              {#if playFile}
                <Button variant="primary" size="l" href="/guarda/{playFile.itemId}" onclick={navigate}>▶ {playFile.positionS > 0 && !playFile.watched ? `Riprendi da ${clock(playFile.positionS)}` : episodes && playFile.episode != null ? `Guarda S${playFile.season}E${String(playFile.episode).padStart(2, '0')}` : 'Guarda'}</Button>
              {/if}
              {#if nextRecordable}<RecordButton scheduled={nextRecordable.scheduled} busy={busy === nextRecordable.id} label={recordLabel(nextRecordable)} onclick={() => record(nextRecordable)} />{/if}
            </div>
          {/if}
          {#if w.trailer || session.profile}
            <div class="icon-acts">
              {#if w.trailer}<IconButton label="Guarda il trailer" caption="Trailer" href={w.trailer} external><ActionIcon name="trailer" size={24} /></IconButton>{/if}
              {#if session.profile}
                <IconButton label={listNames.length > 0 ? `In ${listNames.join(', ')}: cambia` : 'Aggiungi a una lista'} caption="Liste" on={listNames.length > 0} onclick={openLists}>
                  <ActionIcon name={listNames.length > 0 ? 'check' : 'plus'} size={24} />
                </IconButton>
                <SeenButton workId={w.id} title={w.title} size="l" onchange={seenChanged} />
                <IconButton label={activeAlerts > 0 ? `Avvisi attivi (${activeAlerts}): cambia` : 'Avvisami'} caption="Avvisami" on={activeAlerts > 0} onclick={() => (alertsOpen ? (alertsOpen = false) : openAlerts())}>
                  <ActionIcon name={activeAlerts > 0 ? 'bell-on' : 'bell'} size={24} />
                </IconButton>
                <IconButton label={ignored ? 'Non lo propongo più\n(tocca per annullare)' : 'Non proporre più'} caption="Non proporre" on={ignored} onclick={noMore}>
                  <ActionIcon name="ban" size={24} />
                </IconButton>
                <IconButton label="Condividi" caption="Condividi" onclick={() => (shareOpen = true)}>
                  <ActionIcon name="share" size={24} />
                </IconButton>
              {/if}
            </div>
          {/if}
        </div>
        {#if notice}<p class="toast" role="status">{notice}</p>{/if}
        {#if error}<p class="error" role="alert">{error}</p>{/if}
        {#if nextRecordable}<p class="muted small">Con le tue impostazioni: margini prima e dopo, formato e cartella predefiniti.</p>{/if}
      </div>
    </div>
    {#if shareOpen}
      <ShareDialog title={w.title} text={shareText(w, { year, genre, runtime })} link={tmdbUrl(w)} onclose={() => (shareOpen = false)} />
    {/if}
    {#if listsOpen && session.profile}
      <ListPickerDialog workId={w.id} title={w.title} onclose={listsClosed} />
    {/if}
    {#if alertsOpen && session.profile}
      <AlertDialog workId={w.id} title={w.title} onchange={(n) => (activeAlerts = n)} onclose={() => (alertsOpen = false)} />
    {/if}
  </section>

  <div class="pad cols">
    <div class="main">
      <section>
        <h2>In casa</h2>
        {#if w.files.length > 0}
          <ul class="rows">
            {#each w.files as f (f.itemId)}
              <li>
                <span class="r-main">
                  <strong>{f.episode != null ? `S${f.season}E${String(f.episode).padStart(2, '0')}${f.episodeTitle ? ' · ' + f.episodeTitle : ''}` : f.name}</strong>
                  <span class="muted small">{[f.durationS ? clock(f.durationS) : '', f.width && f.height ? `${f.width}×${f.height}` : '', f.origin === 'recorded' ? 'registrazione' : 'dal NAS', f.positionS > 0 && !f.watched ? `fermo a ${clock(f.positionS)}` : ''].filter(Boolean).join(' · ')}</span>
                </span>
                {#if f.watched}<SeenMark />{/if}
                <Button size="s" variant={f.playable ? 'primary' : 'secondary'} href="/guarda/{f.itemId}" onclick={navigate}>{f.playable ? (f.positionS > 0 && !f.watched ? '▶ Riprendi' : '▶ Guarda') : 'Prepara e guarda'}</Button>
                {#if session.profile && !session.profile.isChild}
                  <Button size="s" variant="ghost" onclick={() => (rematch = f.itemId)}>Abbina di nuovo…</Button>
                  {#if canConvert(f.name)}<Button size="s" variant="ghost" onclick={() => openConvert({ libraryItemId: f.itemId, name: f.name })}>Converti...</Button>{/if}
                {/if}
              </li>
            {/each}
          </ul>
        {:else if w.inHouse.length === 0}
          <p class="box muted">Non c'è ancora nelle tue registrazioni.{nextRecordable ? ' Dopo la registrazione lo trovi qui.' : ''}</p>
        {:else}
          <ul class="rows">
            {#each w.inHouse as f (f.recordingId)}
              <li><span class="r-main"><strong>{fileName(f.file)}</strong><span class="muted small">Registrato {day(f.start).toLowerCase()} da {f.channelName}{f.lostMinutes ? ` · mancano ${minutes(f.lostMinutes)}` : ''}</span></span>
                {#if f.state === 'incomplete'}<Badge tone="orange">Incompleta</Badge>{:else if f.state === 'stopped'}<Badge tone="neutral">Fermata</Badge>{:else}<Badge tone="green">In casa</Badge>{/if}
                {#if canConvert(f.file)}<Button size="s" variant="ghost" onclick={() => openConvert({ recordingId: f.recordingId, name: fileName(f.file) })}>Converti...</Button>{/if}</li>
            {/each}
          </ul>
          <p class="muted small">La registrazione entra nella libreria tra poco: poi la guardi da qui.</p>
        {/if}
      </section>

      <section>
        <h2>In TV</h2>
        {#if w.airings.length === 0}
          <p class="box muted">Nessun passaggio nei giorni della guida.</p>
        {:else}
          {#if seenAirings.length === 0}<p class="box muted">Nessun passaggio sui canali che vedi nei giorni della guida.</p>{:else}
          <ul class="rows">
            {#each seenAirings as a (a.id)}
              <li class:hl={a.id === nextRecordable?.id}>
                <span class="r-main"><strong>{day(a.start)} · {range(a.start, a.stop)}</strong>{#if episodeOf(a)}<span class="ep">{episodeOf(a)}</span>{/if}<span class="muted small">{a.channelName || a.guideChannelName}{a.channelId == null ? ' · non è nelle tue playlist' : ''}</span></span>
                {#if a.channelId != null}<RecordButton size="m" scheduled={a.scheduled} busy={busy === a.id} onclick={() => record(a)} />{/if}
              </li>
            {/each}
          </ul>
          {/if}
          {#if paidAirings.length > 0}<p class="muted small paidline">{paidAirings.length === 1 ? 'Passa anche una volta' : `Passa anche ${paidAirings.length} volte`} su canali a pagamento che non hai ({paidPlatforms.join(', ')}).</p>{/if}
        {/if}
      </section>
    </div>
  </div>

    <aside class="wherepanel" aria-label="Dove Lo Fanno">
      <h2>Dove Lo Fanno</h2>
      <div class="where">
        {#snippet airingRow(a: GuideProgramme)}
          <div class="wrow"><span><span class="muted small">In onda</span><br /><strong>{a.channelName || a.guideChannelName}, {day(a.start).toLowerCase()} {time(a.start)}</strong></span>{#if !payPlatform(a)}<Badge tone="blue">Gratis</Badge>{:else if inMySubscriptions(a, mySubs)}<Badge tone="green">Nel tuo abbonamento</Badge>{:else}<Badge tone="orange">A pagamento · {payPlatform(a)}</Badge>{/if}</div>
        {/snippet}
        {#snippet kindRow(k: { kind: string; label: string; names: string[] })}
          <div class="wrow"><span><span class="muted small">{k.label}</span><span class="plats">{#each platforms.sort(k.names) as n (n)}{@const pu = providerUrl(platforms.of(n).group, w?.title ?? '')}{#if pu}<a class="plat" class:mine={k.kind === 'mine'} href={pu.url} target="_blank" rel="noopener noreferrer" title={pu.search ? `Cerca «${w?.title ?? ''}» su ${platforms.of(n).short}` : `Apri ${platforms.of(n).short}`}><ServiceIcon name={n} size={26} label={false} /><strong>{platforms.of(n).short}</strong> <span aria-hidden="true">↗</span></a>{:else}<span class="plat" class:mine={k.kind === 'mine'}><ServiceIcon name={n} size={26} label={false} /><strong>{platforms.of(n).short}</strong></span>{/if}{/each}</span>{#if (k.kind === 'subscription' || k.kind === 'mine') && k.names.some((n) => fromRelease.includes(n))}<span class="muted small origin">Originale {fromRelease.map((n) => platforms.of(n).short).join(', ')}: lo dice la data di uscita. JustWatch non l'ha ancora in catalogo e lo aggiunge di solito in pochi giorni.</span>{/if}</span>{#if watchLink && k.names.some((n) => !providerUrl(platforms.of(n).group, w?.title ?? ''))}<a href={watchLink} target="_blank" rel="noopener noreferrer" title="Pagina del titolo su TMDB, con i link di JustWatch">Altri ↗</a>{/if}</div>
        {/snippet}
        <!-- prima dove non pago (TV in chiaro o nei miei abbonamenti, streaming nei miei abbonamenti, gratis), poi a pagamento -->
        {#if freeAiring}{@render airingRow(freeAiring)}{/if}
        {#each freeKinds as k (k.kind)}{@render kindRow(k)}{/each}
        {#if paidAiring}{@render airingRow(paidAiring)}{/if}
        {#each paidKinds as k (k.kind)}{@render kindRow(k)}{/each}
        {#if !w.airings[0] && byKind.length === 0}<div class="wrow muted">{#if w.tmdbId}<span>Nessuna piattaforma nota in Italia, per ora. Per i titoli appena usciti JustWatch la aggiunge spesso dopo qualche giorno: con <a href="#avvisami" onclick={(e) => { e.preventDefault(); openAlerts(); }}>Avvisami</a> «nei miei abbonamenti» ti avviso quando arriva.</span>{:else if !hasTmdbKey}Per «Dove Lo Fanno» serve la chiave TMDB (Impostazioni › Voti dei film).{:else if w.kind === 'programme' || w.kind === 'episode'}Si vede quando passa in TV: per ora la guida non ha passaggi in arrivo. Con <a href="#avvisami" onclick={(e) => { e.preventDefault(); openAlerts(); }}>Avvisami</a> ti avviso quando torna.{:else}Titolo non trovato su TMDB: le piattaforme dove si vede non si conoscono.{/if}</div>{/if}
      </div>
      {#if byKind.length > 0}<p class="muted small">Disponibilità: JustWatch tramite TMDB{w.detailsAt ? `, verificata ${day(w.detailsAt).toLowerCase()}` : ''}.</p>{/if}
    </aside>
  </div>
  {#if rematch !== null}
    <AbbinaDialog itemId={rematch} hasTmdb={true} title={w.title} startYear={w.year}
      startKind={kindOf(w.kind)} onclose={() => (rematch = null)} ondone={rematched} />
  {/if}
{/if}

<style>
  .ep { font-size: 14px; color: var(--text); }
  .pad { padding: 0 var(--gutter); }
  .muted { color: var(--muted); margin: 0; }
  .small { font-size: 13px; }
  .error { color: var(--rec-text); margin: 0; }
  .toast {
    position: fixed; left: 50%; bottom: calc(24px + var(--tabbar-h, 0px)); transform: translateX(-50%); z-index: 40; margin: 0;
    width: max-content; max-width: calc(100vw - 32px); padding: 12px 18px; border-radius: 12px;
    background: var(--raised); border: 1px solid var(--line-btn); color: var(--text); font-size: 15px;
    box-shadow: 0 10px 30px rgba(0, 0, 0, 0.5);
  }
  .hero { position: relative; overflow: hidden; background: #172033; }
  .backdrop { position: absolute; inset: 0; width: 100%; height: 100%; object-fit: cover; object-position: center 22%; opacity: 0.5; }
  .backdrop.zoom { filter: blur(2px) saturate(1.1); transform: scale(1.04); }
  /* il testo resta leggibile: scuro a sinistra e in basso, la locandina si vede a destra */
  .hero::after { content: ''; position: absolute; inset: 0; pointer-events: none;
    background: linear-gradient(90deg, rgba(13, 16, 21, 0.92) 0%, rgba(13, 16, 21, 0.7) 45%, rgba(13, 16, 21, 0.25) 100%), linear-gradient(0deg, var(--bg) 0%, rgba(13, 16, 21, 0) 35%); }
  .hero > :not(.backdrop):not(.hero-word) { z-index: 1; }
  .hero-word { position: absolute; top: 20px; right: var(--gutter); max-width: 70%; text-align: right; font-family: var(--font-display); font-weight: 700; font-size: clamp(60px, 10vw, 150px); line-height: 0.95; color: #1f2b44; text-transform: uppercase; overflow: hidden; display: -webkit-box; -webkit-line-clamp: 2; line-clamp: 2; -webkit-box-orient: vertical; }
  .hero-in { position: relative; display: flex; flex-wrap: wrap; gap: 40px; align-items: flex-end; padding: 56px var(--gutter) 36px; max-width: 1240px; }
  .poster { flex: 0 0 220px; aspect-ratio: 2 / 3; border-radius: 14px; background: #2b3d63; overflow: hidden; display: flex; align-items: flex-end; padding: 16px; box-shadow: 0 12px 32px rgba(0, 0, 0, 0.35); position: relative; }
  .info { flex: 1 1 420px; min-width: 0; display: flex; flex-direction: column; gap: 12px; }
  .parent { align-self: flex-start; font-size: 15px; font-weight: 600; text-decoration: none; }
  h1 { font-size: clamp(36px, 5vw, 56px); line-height: 1; letter-spacing: -0.02em; }
  .orig { color: var(--muted); font-size: 16px; }
  .facts { display: flex; flex-wrap: wrap; align-items: center; gap: 8px 14px; font-size: 15px; color: var(--text-2); }
  .plot { margin: 0; font-size: 17px; line-height: 1.55; color: var(--text-2); max-width: 680px; }
  .credits { margin: 0; font-size: 14px; color: var(--muted); line-height: 1.6; }
  .stars { display: flex; flex-wrap: wrap; align-items: center; gap: 2px; }
  .stars .muted:first-child { margin-right: 8px; font-size: 14px; }
  .star { width: 40px; height: 40px; border: 0; background: none; padding: 0; font-size: 28px; line-height: 1; color: #4a5262; cursor: pointer; }
  .star.on { color: var(--star); }
  /* invito a votare dopo «Visto»: etichetta verde in grassetto, stelle con il bordo bianco sottile */
  .stars.hint .rate-label { color: var(--green); font-weight: 700; }
  .stars.hint .star { -webkit-text-stroke: 1px rgba(242, 244, 247, 0.9); }
  /* bidone del voto: grigio, arancio al passaggio (mai rosso, è della registrazione) */
  .stars .trash {
    display: inline-flex; align-items: center; justify-content: center; width: 32px; height: 32px; margin-left: 4px;
    border: 0; border-radius: 8px; background: none; color: var(--muted); cursor: pointer;
  }
  .stars .trash:hover { color: var(--orange-text); background: var(--raised); }
  .stars .small { margin-left: 6px; }
  /* una riga: prima i pulsanti con la scritta, poi i tondi; tutto alto 48 px e allineato in alto (sui telefoni sotto i tondi c'è
     la parola) */
  .actions { display: flex; flex-wrap: wrap; align-items: flex-start; gap: 16px 24px; margin-top: 8px; }
  .main-acts { display: flex; flex-wrap: wrap; gap: 12px; }
  .icon-acts { display: flex; align-items: flex-start; gap: 14px; }
  @media (max-width: 720px) {
    .actions { flex-direction: column; align-items: stretch; }
    .main-acts { flex-direction: column; }
    .main-acts > :global(*) { width: 100%; justify-content: center; }
    .icon-acts { justify-content: space-between; gap: 4px; }
    .icon-acts > :global(*) { flex: 1 1 0; }
  }
  .cols { padding-top: 32px; padding-bottom: 56px; max-width: 1240px; }
  .main { min-width: 0; display: flex; flex-direction: column; gap: 28px; }
  h2 { font-size: 22px; margin-bottom: 12px; }
  /* telefono e finestre strette: banner, Dove Lo Fanno, In casa, In TV */
  .layout { display: flex; flex-direction: column; }
  .wherepanel { order: 1; min-width: 0; display: flex; flex-direction: column; gap: 12px; padding: 24px var(--gutter) 0; }
  .cols { order: 2; }
  .wherepanel h2 { margin-bottom: 0; }
  /* schermo largo: il banner occupa tutta la larghezza, il pannello gli sta sopra a destra (vetro scuro: il banner si
     intravede) e resta fermo sotto l'intestazione mentre la scheda scorre; se è più lungo dello schermo scorre da solo */
  @media (min-width: 1100px) {
    .layout { --panel-w: clamp(360px, 28vw, 440px); display: grid; grid-template-columns: minmax(0, 1fr) var(--panel-w); grid-template-rows: auto 1fr; }
    .hero { grid-column: 1 / -1; grid-row: 1; }
    .hero-in { max-width: min(1240px, calc(100% - var(--panel-w) - var(--gutter))); }
    .cols { grid-column: 1; grid-row: 2; }
    .wherepanel {
      grid-column: 2; grid-row: 1 / span 2; align-self: start; position: sticky; top: calc(var(--header-h, 53px) + 16px); z-index: 2;
      margin: 40px var(--gutter) 24px 0; padding: 20px;
      max-height: calc(100dvh - var(--header-h, 53px) - 32px); overflow-y: auto; overscroll-behavior: contain;
      background: rgba(13, 16, 21, 0.55); backdrop-filter: blur(12px) saturate(1.15); -webkit-backdrop-filter: blur(12px) saturate(1.15);
      border: 1px solid rgba(255, 255, 255, 0.12); border-radius: 16px; box-shadow: 0 16px 40px rgba(0, 0, 0, 0.35);
      scrollbar-width: thin; scrollbar-color: rgba(255, 255, 255, 0.25) transparent;
    }
    .wherepanel > * { flex-shrink: 0; }
    .wherepanel .wrow { flex-wrap: wrap; }
    .wherepanel .wrow > span:first-child { flex: 1 1 220px; min-width: 0; }
    .wherepanel .where { background: rgba(255, 255, 255, 0.04); border-color: rgba(255, 255, 255, 0.1); }
    .wherepanel .wrow { border-bottom-color: rgba(255, 255, 255, 0.08); }
    .wherepanel a.plat:hover { background: rgba(255, 255, 255, 0.1); }
  }
  .box { background: var(--card); border: 1px dashed var(--line-btn); border-radius: 12px; padding: 16px; }
  .rows { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 10px; }
  .rows li { display: flex; flex-wrap: wrap; align-items: center; gap: 12px 16px; background: var(--card); border: 1px solid var(--line-strong); border-radius: 12px; padding: 14px 16px; }
  .rows li.hl { border: 2px solid var(--blue); }
  .r-main { flex: 1 1 260px; display: flex; flex-direction: column; gap: 2px; min-width: 0; overflow-wrap: anywhere; }
  .paidline { margin-top: 10px; }
  .where { background: var(--card); border: 1px solid var(--line-strong); border-radius: 12px; overflow: hidden; }
  .wrow { display: flex; justify-content: space-between; align-items: center; gap: 12px; padding: 14px 16px; border-bottom: 1px solid var(--line); }
  .wrow:last-child { border-bottom: 0; }
  .origin { display: block; margin-top: 6px; line-height: 1.4; }
  .plats { display: flex; flex-wrap: wrap; gap: 6px 14px; margin-top: 6px; }
  .plat { display: inline-flex; align-items: center; gap: 8px; font-size: 15px; }
  .plat.mine :global(.ic) { box-shadow: 0 0 0 2px var(--green); }
  /* i servizi si aprono in una nuova scheda, cercando il titolo (26/11/2026) */
  a.plat { color: var(--text); text-decoration: none; border-radius: 8px; padding: 2px 6px 2px 2px; margin-left: -2px; }
  a.plat:hover { background: var(--raised); }
  a.plat span[aria-hidden] { color: var(--muted); font-size: 12px; }
  .wrow a { font-size: 14px; font-weight: 600; text-decoration: none; white-space: nowrap; }
  @media (max-width: 720px) { .poster { flex-basis: 140px; padding: 12px; } .hero-in { gap: 20px; padding-top: 24px; } }
  .plotbox { display: flex; flex-direction: column; align-items: flex-start; gap: 2px; }
  .moreplot { display: none; }
  /* telefono: prima titolo, dati e pulsanti, poi trama (quattro righe, «Altro» per il resto), persone e il tuo voto */
  @media (max-width: 720px) {
    h1 { font-size: 30px; }
    .plotbox { order: 2; }
    .credits { order: 3; }
    .stars { order: 4; }
    .plot { font-size: 15px; }
    .plot.clamp { display: -webkit-box; -webkit-line-clamp: 4; line-clamp: 4; -webkit-box-orient: vertical; overflow: hidden; }
    .moreplot { display: inline-flex; min-height: 36px; align-items: center; padding: 0; border: 0; background: none; color: var(--text); font: inherit; font-size: 14px; font-weight: 700; cursor: pointer; }
    .actions { order: 1; }
  }
</style>
