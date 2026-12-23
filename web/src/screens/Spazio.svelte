<script lang="ts">
  // Spazio su disco (10/12/2026, richiesta di Antonio): quanto spazio resta, quanto serve alle registrazioni in programma
  // e l'elenco delle registrazioni finite, le più grandi prima, da cancellare (una o più insieme, con conferma). Si arriva
  // dal triangolo giallo nella barra in alto, dal popup «Libera spazio» e da Registrazioni. Solo profili adulti.
  import { api, ApiError, type SpaceDetail, type SpaceRecording } from '../lib/api/client';
  import { ask } from '../lib/confirm.svelte';
  import { navigate } from '../lib/router.svelte';
  import { session } from '../lib/session.svelte';
  import { space } from '../lib/space.svelte';
  import { day, time } from '../lib/format';
  import WarnTriangle from '../lib/components/WarnTriangle.svelte';
  import CopieBrowser from '../lib/components/CopieBrowser.svelte';
  import NoticeDialog from '../lib/components/NoticeDialog.svelte';

  let data = $state<SpaceDetail | null>(null);
  let error = $state('');
  let busy = $state(false);
  let picked = $state<Set<number>>(new Set());
  let done = $state('');

  async function load() {
    try { data = await api.spaceRecordings(); error = ''; }
    catch (e) { error = e instanceof ApiError ? e.message : 'Spazio su disco non letto'; }
  }
  load();

  const gb = (x: number) => `${x.toLocaleString('it-IT', { maximumFractionDigits: x < 10 ? 1 : 0 })} GB`;
  const s = $derived(data?.status);
  const total = $derived(s?.totalGb ?? 0);
  const free = $derived(s?.freeGb ?? 0);
  const rec = $derived(Math.min(data?.recordingsGb ?? 0, Math.max(0, total - free)));
  const other = $derived(Math.max(0, total - free - rec));
  const pct = (x: number) => (total > 0 ? `${(x / total) * 100}%` : '0%');
  const pickedGb = $derived((data?.recordings ?? []).filter((r) => picked.has(r.id)).reduce((a, r) => a + r.sizeGb, 0));
  const allPicked = $derived(!!data && data.recordings.length > 0 && data.recordings.every((r) => picked.has(r.id)));

  function toggle(id: number, on: boolean) {
    const n = new Set(picked);
    if (on) n.add(id); else n.delete(id);
    picked = n;
  }
  function toggleAll(on: boolean) { picked = on ? new Set((data?.recordings ?? []).map((r) => r.id)) : new Set(); }
  // le già viste da qualcuno: il primo candidato a far posto
  function pickWatched() { picked = new Set((data?.recordings ?? []).filter((r) => r.watchedBy.length > 0).map((r) => r.id)); }

  function when(r: SpaceRecording) { return `${day(r.start)} ${time(r.start)}`; }
  function runsOut(t: string) {
    return new Date(t).toLocaleString('it-IT', { weekday: 'long', day: 'numeric', hour: '2-digit', minute: '2-digit' });
  }

  async function remove(ids: number[]) {
    const list = (data?.recordings ?? []).filter((r) => ids.includes(r.id));
    if (list.length === 0) return;
    const size = gb(list.reduce((a, r) => a + r.sizeGb, 0));
    const ok = await ask({
      title: list.length === 1 ? `Cancellare «${list[0]!.title}»?` : `Cancellare ${list.length} registrazioni?`,
      text: `Si liberano circa ${size}. I file vengono cancellati dal disco, anche dalla Libreria. Non si torna indietro.`,
      ok: list.length === 1 ? 'Cancella il file' : `Cancella ${list.length} file`,
      cancel: 'Tienile',
    });
    if (!ok) return;
    busy = true;
    let failed = 0;
    for (const r of list) {
      try { await api.deleteRecordingFile(r.id); } catch { failed++; }
    }
    busy = false;
    picked = new Set();
    await load();
    space.refresh();
    const n = list.length - failed;
    done = failed === 0 ? `${n === 1 ? 'Cancellata 1 registrazione' : `Cancellate ${n} registrazioni`}: liberati circa ${size}.`
      : `Cancellate ${n} registrazioni su ${list.length}: ${failed} non si sono potute cancellare (in uso o già sparite).`;
  }
</script>

<section class="page">
  <h1>Spazio su disco</h1>

  {#if session.profile?.isChild}
    <p class="muted">Lo spazio su disco lo gestiscono i profili adulti.</p>
  {:else}
    {#if error}<p class="error" role="alert">{error}</p>{/if}
    {#if !data && !error}<p class="muted" role="status">Un momento…</p>{/if}
    {#if s}
      <div class="card status">
        {#if s.freeGb == null}
          <p>Lo spazio libero del disco delle registrazioni non si legge.</p>
        {:else}
          <div class="bar" role="img" aria-label="Disco: {gb(rec)} di registrazioni, {gb(other)} di altri file, {gb(free)} liberi su {gb(total)}">
            <span class="seg rec" style:width={pct(rec)}></span>
            <span class="seg other" style:width={pct(other)}></span>
          </div>
          <div class="legend">
            <span><i class="dot rec"></i>Registrazioni {gb(rec)}</span>
            <span><i class="dot other"></i>Altri file {gb(other)}</span>
            <span><i class="dot free"></i>Libero {gb(free)} su {gb(total)}</span>
          </div>
          <p class="big">
            {#if s.alert}<WarnTriangle size={22} />{/if}
            <span>Liberi <strong>{gb(free)}</strong>, circa {s.hoursLeft.toLocaleString('it-IT', { maximumFractionDigits: 1 })} ore di registrazione.</span>
          </p>
          {#if s.pending > 0}
            <p>
              {s.pending === 1 ? 'La registrazione in programma occupa' : `Le ${s.pending} registrazioni in programma o in corso occupano`}
              ancora circa {gb(s.committedGb)}{#if s.minFreeAheadGb != null}: al momento più stretto resteranno circa {gb(Math.max(0, s.minFreeAheadGb))} liberi{/if}.
            </p>
          {/if}
          {#if s.runsOutAt}
            <p class="bad"><WarnTriangle size={18} /><span>Lo spazio finisce {runsOut(s.runsOutAt)}{#if s.runsOutTitle} durante «{s.runsOutTitle}»{/if}: da lì la registrazione si interrompe. Cancella qualche registrazione qui sotto.</span></p>
          {:else if s.level === 'low'}
            <p class="bad"><WarnTriangle size={18} /><span>Meno di {s.lowGb} GB liberi: se lo spazio finisce durante una registrazione, la registrazione si interrompe.</span></p>
          {:else if s.level === 'tight'}
            <p class="warn">Durante le registrazioni in programma lo spazio scende sotto i {s.minFreeGb} GB da lasciare liberi.</p>
          {/if}
          <p class="muted small">
            Triangolo giallo sotto i {s.lowGb} GB, avvisi quando si programma sotto i {s.minFreeGb} GB:
            si cambiano in <a href="/impostazioni#registrazioni" onclick={navigate}>Impostazioni › Registrazioni</a>.
          </p>
        {/if}
      </div>

      <h2>Registrazioni finite, le più grandi prima</h2>
      {#if data && data.recordings.length === 0}
        <p class="muted">Nessuna registrazione finita sul disco.</p>
      {:else if data}
        <div class="tools">
          <label class="chk"><input type="checkbox" checked={allPicked} onchange={(e) => toggleAll(e.currentTarget.checked)} /> Tutte</label>
          <button type="button" class="link" onclick={pickWatched}>Scegli le già viste</button>
          <span class="sel" aria-live="polite">{picked.size > 0 ? `${picked.size} scelte, circa ${gb(pickedGb)}` : ''}</span>
          <!-- bidone con conferma, come nel resto dell'app -->
          <button type="button" class="ico del" disabled={busy || picked.size === 0} onclick={() => remove([...picked])}
            aria-label="Cancella le registrazioni scelte" title="Cancella le registrazioni scelte">
            <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M3 6h18" /><path d="M8 6V4h8v2" /><path d="M19 6l-1 14H6L5 6" /><path d="M10 11v6M14 11v6" /></svg>
          </button>
        </div>
        <ul class="list">
          {#each data.recordings as r (r.id)}
            <li class:on={picked.has(r.id)}>
              <input type="checkbox" checked={picked.has(r.id)} onchange={(e) => toggle(r.id, e.currentTarget.checked)} aria-label="Scegli «{r.title}»" />
              {#if r.workId != null}
                <a class="poster" href="/opera/{r.workId}" onclick={navigate} aria-label="Apri la scheda di {r.title}">
                  {#if r.poster}<img src={r.poster} alt="" loading="lazy" referrerpolicy="no-referrer" />{:else}<span class="ph" aria-hidden="true">{r.title.charAt(0)}</span>{/if}
                </a>
              {:else}<span class="poster"><span class="ph" aria-hidden="true">{r.title.charAt(0)}</span></span>{/if}
              <div class="info">
                <strong>{r.title}</strong>
                <span class="muted">{r.channelName} · {when(r)}{r.format === 'mp3' ? ' · solo audio' : ''}</span>
                <span class="tags">
                  {#if r.partsOnly}<span class="tag warn">Solo spezzoni .ts</span>{/if}
                  {#if r.watchedBy.length > 0}<span class="tag seen">Vista da {r.watchedBy.join(', ')}</span>{:else}<span class="tag">Non vista</span>{/if}
                </span>
              </div>
              <span class="size">{gb(r.sizeGb)}</span>
              <button type="button" class="ico del" disabled={busy} onclick={() => remove([r.id])} aria-label="Cancella «{r.title}»" title="Cancella il file">
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M3 6h18" /><path d="M8 6V4h8v2" /><path d="M19 6l-1 14H6L5 6" /><path d="M10 11v6M14 11v6" /></svg>
              </button>
            </li>
          {/each}
        </ul>
      {/if}

      <CopieBrowser onfreed={() => { load(); space.refresh(); }} />
    {/if}
  {/if}
</section>

{#if done}<NoticeDialog title="Spazio liberato" text={done} onclose={() => (done = '')} />{/if}

<style>
  .page { padding: 28px var(--gutter) 64px; max-width: 1000px; display: flex; flex-direction: column; gap: 16px; }
  h1 { margin: 0; }
  h2 { margin: 10px 0 0; font-size: 18px; }
  .card { border: 1px solid var(--line); border-radius: var(--radius-l); background: var(--card); padding: 18px 20px; display: flex; flex-direction: column; gap: 10px; }
  .card p { margin: 0; line-height: 1.5; }
  .bar { display: flex; height: 16px; border-radius: 8px; overflow: hidden; background: var(--green-soft); border: 1px solid var(--line); }
  .seg.rec { background: var(--rec); }
  .seg.other { background: var(--text-2); opacity: 0.5; }
  .legend { display: flex; flex-wrap: wrap; gap: 4px 18px; font-size: 13px; color: var(--text-2); }
  .dot { display: inline-block; width: 10px; height: 10px; border-radius: 50%; margin-right: 6px; vertical-align: -1px; }
  .dot.rec { background: var(--rec); }
  .dot.other { background: var(--text-2); opacity: 0.5; }
  .dot.free { background: var(--green); }
  .big { display: flex; align-items: center; gap: 8px; font-size: 17px; }
  .bad, .warn { display: flex; align-items: flex-start; gap: 8px; }
  .bad { color: var(--orange-text); }
  .warn { color: var(--text-2); }
  .small { font-size: 13px; }
  .muted { color: var(--muted); }
  .error { color: var(--rec-text); }
  .tools { display: flex; flex-wrap: wrap; align-items: center; gap: 8px 18px; }
  .chk { display: inline-flex; align-items: center; gap: 6px; cursor: pointer; }
  .link { border: 0; background: none; color: var(--blue); font: inherit; font-weight: 600; cursor: pointer; padding: 0; }
  .link:hover { text-decoration: underline; }
  .sel { flex: 1 1 auto; min-height: 20px; color: var(--text-2); font-size: 14px; }
  .list { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 8px; }
  .list li {
    display: grid; grid-template-columns: auto 46px 1fr auto auto; align-items: center; gap: 12px; padding: 8px 12px;
    border: 1px solid var(--line); border-radius: var(--radius-m, 10px); background: var(--card);
  }
  .list li.on { border-color: var(--orange); }
  .poster { display: block; width: 46px; height: 69px; border-radius: 6px; overflow: hidden; background: var(--raised); }
  .poster img { width: 100%; height: 100%; object-fit: cover; display: block; }
  .ph { display: flex; width: 100%; height: 100%; align-items: center; justify-content: center; color: var(--muted); font-weight: 700; }
  .info { display: flex; flex-direction: column; gap: 3px; min-width: 0; }
  .info strong { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
  .info .muted { font-size: 13px; }
  .tags { display: flex; flex-wrap: wrap; gap: 6px; }
  .tag { font-size: 12px; padding: 1px 8px; border-radius: 999px; border: 1px solid var(--line-btn); color: var(--text-2); }
  .tag.seen { border-color: var(--green); color: var(--green-text); }
  .tag.warn { border-color: var(--orange); color: var(--orange-text); }
  .size { font-variant-numeric: tabular-nums; font-weight: 700; white-space: nowrap; }
  .ico {
    display: inline-flex; align-items: center; justify-content: center; width: 40px; height: 40px; border-radius: var(--radius-s);
    border: 1px solid var(--line-btn); background: none; color: var(--text-2); cursor: pointer;
  }
  .ico:hover:not(:disabled) { color: var(--orange-text); border-color: var(--orange); }
  .ico:disabled { opacity: 0.45; cursor: default; }
  input[type='checkbox'] { width: 18px; height: 18px; accent-color: var(--orange); }
  @media (max-width: 720px) {
    .list li { grid-template-columns: auto 40px 1fr auto; }
    .list li .size { grid-column: 3; justify-self: start; font-size: 13px; }
    .list li .ico { grid-row: 1 / span 2; grid-column: 4; }
    .poster { width: 40px; height: 60px; }
  }
</style>
