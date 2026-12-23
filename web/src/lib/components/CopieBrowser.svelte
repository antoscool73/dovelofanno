<script lang="ts">
  // Copie per il browser (23/12/2026, Antonio: «liberare spazio delle copie convertite, scegliendo i film che non servono»):
  // elenco dalle più grandi con chi le ha viste, scelta multipla e bidone con conferma. Sta in Spazio su disco (/spazio#copie).
  import { api, ApiError, type BrowserCopy, type CopiesDetail } from '../api/client';
  import { ask } from '../confirm.svelte';
  import { navigate } from '../router.svelte';
  import NoticeDialog from './NoticeDialog.svelte';

  let { onfreed }: { onfreed?: () => void } = $props();

  let data = $state<CopiesDetail | null>(null);
  let error = $state('');
  let busy = $state(false);
  let picked = $state<Set<number>>(new Set());
  let done = $state('');

  async function load() {
    try { data = await api.copies(); error = ''; }
    catch (e) { error = e instanceof ApiError ? e.message : 'Copie per il browser non lette'; }
  }
  load();

  const gb = (x: number) => `${x.toLocaleString('it-IT', { maximumFractionDigits: x < 10 ? 1 : 0 })} GB`;
  const sum = (l: BrowserCopy[]) => l.reduce((a, c) => a + (c.sizeGb ?? 0), 0);
  const chosen = $derived((data?.copies ?? []).filter((c) => picked.has(c.itemId)));
  const allPicked = $derived(!!data && data.copies.length > 0 && chosen.length === data.copies.length);
  // visti, non a metà per qualcun altro, e con l'originale ancora al suo posto
  const watched = $derived((data?.copies ?? []).filter((c) => c.watchedBy.length > 0 && c.watchingBy.length === 0 && !c.originalMissing));

  function toggle(id: number, on: boolean) {
    const n = new Set(picked);
    if (on) n.add(id); else n.delete(id);
    picked = n;
  }

  async function remove(list: BrowserCopy[]) {
    if (list.length === 0) return;
    const orphans = list.filter((c) => c.originalMissing).length;
    const ok = await ask({
      title: list.length === 1 ? `Cancellare la copia di «${list[0]!.title}»?` : `Cancellare ${list.length} copie?`,
      text: `Si liberano circa ${gb(sum(list))}. ${list.length === 1 ? 'Il film originale, i voti e il punto di visione restano; per rivederlo' : 'I film originali, i voti e i punti di visione restano; per rivederli'} nel browser si prepara di nuovo la copia.`
        + (orphans > 0 ? ` Attenzione: ${orphans === 1 ? 'di un titolo' : `di ${orphans} titoli`} l'originale non si trova più, e questa copia è l'unica rimasta.` : ''),
      ok: list.length === 1 ? 'Cancella la copia' : `Cancella ${list.length} copie`,
      cancel: list.length === 1 ? 'Tienila' : 'Tienile',
    });
    if (!ok) return;
    busy = true;
    let freed = 0, n = 0, why = '';
    for (const c of list) {
      try { await api.deleteCopy(c.itemId); freed += c.sizeGb ?? 0; n++; }
      catch (e) { why = e instanceof ApiError ? e.message : 'errore'; }
    }
    busy = false;
    picked = new Set();
    await load();
    onfreed?.();
    done = n === list.length ? `${n === 1 ? 'Cancellata 1 copia' : `Cancellate ${n} copie`}: liberati circa ${gb(freed)}.`
      : `Cancellate ${n} copie su ${list.length}. Motivo dell'ultima non cancellata: ${why}.`;
  }
</script>

<h2 id="copie">Copie per il browser</h2>
<p class="muted small">
  I film che il browser non legge così come sono hanno una seconda copia, fatta con «Prepara per il browser». Cancellarla non tocca l'originale.
  {#if data}Le copie nuove vanno in <span class="path">{data.folder}</span>{data.freeGb != null ? `, con ${gb(data.freeGb)} liberi` : ''}: si cambia in <a href="/impostazioni#cartelle" onclick={navigate}>Impostazioni › Cartelle</a>.{/if}
</p>
{#if error}<p class="error" role="alert">{error}</p>{/if}
{#if data && !data.reachable}<p class="bad">La cartella delle copie non si raggiunge: il disco è collegato e il NAS è acceso?</p>{/if}
{#if data && data.copies.length === 0}
  <p class="muted">Nessuna copia: qui non c'è spazio da liberare.</p>
{:else if data}
  <div class="tools">
    <label class="chk"><input type="checkbox" checked={allPicked} onchange={(e) => (picked = e.currentTarget.checked ? new Set(data!.copies.map((c) => c.itemId)) : new Set())} /> Tutte</label>
    <button type="button" class="link" disabled={watched.length === 0} onclick={() => (picked = new Set(watched.map((c) => c.itemId)))}>Scegli i film già visti</button>
    <span class="sel" aria-live="polite">{chosen.length > 0 ? `${chosen.length === 1 ? '1 scelta' : `${chosen.length} scelte`}, circa ${gb(sum(chosen))}` : `${data.copies.length} in tutto, ${gb(data.copiesGb)}`}</span>
    <button type="button" class="ico" disabled={busy || chosen.length === 0} onclick={() => remove(chosen)} aria-label="Cancella le copie scelte" title="Cancella le copie scelte">{@render bin()}</button>
  </div>
  <ul class="list">
    {#each data.copies as c (c.itemId)}
      <li class:on={picked.has(c.itemId)}>
        <input type="checkbox" checked={picked.has(c.itemId)} onchange={(e) => toggle(c.itemId, e.currentTarget.checked)} aria-label="Scegli la copia di «{c.title}»" />
        <span class="poster">{#if c.poster}<img src={c.poster} alt="" loading="lazy" referrerpolicy="no-referrer" />{:else}<span class="ph" aria-hidden="true">{c.title.charAt(0)}</span>{/if}</span>
        <div class="info">
          {#if c.workId != null}<a class="t" href="/opera/{c.workId}" onclick={navigate}>{c.title}</a>{:else}<strong class="t">{c.title}</strong>{/if}
          <span class="muted small">{c.subtitle || ' '}</span>
          <span class="tags">
            {#if c.originalMissing}<span class="tag warn">Originale non trovato</span>{/if}
            {#if c.watchingBy.length > 0}<span class="tag">A metà: {c.watchingBy.join(', ')}</span>{/if}
            {#if c.watchedBy.length > 0}<span class="tag seen">Visto da {c.watchedBy.join(', ')}</span>{:else if c.watchingBy.length === 0}<span class="tag">Non visto</span>{/if}
          </span>
        </div>
        <span class="size">{c.sizeGb != null ? gb(c.sizeGb) : 'non leggibile'}</span>
        <button type="button" class="ico" disabled={busy} onclick={() => remove([c])} aria-label="Cancella la copia di «{c.title}»" title="Cancella la copia">{@render bin()}</button>
      </li>
    {/each}
  </ul>
{/if}

{#if done}<NoticeDialog title="Copie per il browser" text={done} onclose={() => (done = '')} />{/if}

{#snippet bin()}<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M3 6h18" /><path d="M8 6V4h8v2" /><path d="M19 6l-1 14H6L5 6" /><path d="M10 11v6M14 11v6" /></svg>{/snippet}

<style>
  h2 { margin: 10px 0 0; font-size: 18px; scroll-margin-top: 90px; }
  p { margin: 0; line-height: 1.5; }
  .path { overflow-wrap: anywhere; color: var(--text-2); }
  .small { font-size: 13px; }
  .muted { color: var(--muted); }
  .error { color: var(--rec-text); }
  .bad { color: var(--orange-text); }
  .tools { display: flex; flex-wrap: wrap; align-items: center; gap: 8px 18px; }
  .chk { display: inline-flex; align-items: center; gap: 6px; cursor: pointer; }
  .link { border: 0; background: none; color: var(--blue); font: inherit; font-weight: 600; cursor: pointer; padding: 0; }
  .link:hover:not(:disabled) { text-decoration: underline; }
  .link:disabled { color: var(--muted); cursor: default; }
  .sel { flex: 1 1 auto; min-height: 20px; color: var(--text-2); font-size: 14px; }
  .list { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 8px; }
  li {
    display: grid; grid-template-columns: auto 46px 1fr auto auto; align-items: center; gap: 12px; padding: 8px 12px;
    border: 1px solid var(--line); border-radius: var(--radius-m, 10px); background: var(--card);
  }
  li.on { border-color: var(--orange); }
  .poster { display: block; width: 46px; height: 69px; border-radius: 6px; overflow: hidden; background: var(--raised); }
  .poster img { width: 100%; height: 100%; object-fit: cover; display: block; }
  .ph { display: flex; width: 100%; height: 100%; align-items: center; justify-content: center; color: var(--muted); font-weight: 700; }
  .info { display: flex; flex-direction: column; gap: 3px; min-width: 0; }
  .t { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; color: var(--text); font-weight: 700; text-decoration: none; }
  a.t:hover { text-decoration: underline; }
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
    li { grid-template-columns: auto 40px 1fr auto; }
    li .size { grid-column: 3; justify-self: start; font-size: 13px; }
    li .ico { grid-row: 1 / span 2; grid-column: 4; }
    .poster { width: 40px; height: 60px; }
  }
</style>
