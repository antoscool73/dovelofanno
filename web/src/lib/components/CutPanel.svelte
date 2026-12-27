<script lang="ts">
  // Taglio nel player (23/12/2026): si segnano i pezzi da togliere (quanti se ne vogliono) guardando il video, si
  // provano i punti e il taglio va in coda sul server. Prende il posto della barra dei comandi, con la stessa altezza
  // qualunque cosa si faccia: i pezzi stanno in una riga che scorre di lato. I pezzi tolti sono arancioni (il rosso è
  // solo della registrazione).
  import Button from './Button.svelte';
  import NoticeDialog from './NoticeDialog.svelte';
  import { ask } from '../confirm.svelte';
  import { api, ApiError, type ConversionRow, type LibraryItem } from '../api/client';
  import { clock } from '../format';
  import { session } from '../session.svelte';

  type Piece = { from: number; to: number };
  let { item, video, current, duration, playing, onclose }: {
    item: LibraryItem; video: HTMLVideoElement; current: number; duration: number; playing: boolean; onclose: (job?: ConversionRow | null) => void;
  } = $props();

  let cuts = $state<Piece[]>([]);
  let open = $state<number | null>(null);                                  // inizio del pezzo che si sta segnando
  let sel = $state<{ i: number; side: 'from' | 'to' } | null>(null);        // estremo scelto, da spostare
  let trying = $state<number | null>(null);                                 // pezzo di cui si prova il salto
  let sending = $state(false);
  let busy = $state(false);
  let replace = $state(false);
  let error = $state('');
  let done = $state('');
  let job: ConversionRow | null = null;                                    // taglio che sostituisce: il player aspetta il file nuovo

  const removed = $derived(cuts.reduce((s, c) => s + c.to - c.from, 0));
  const left = $derived(Math.max(0, duration - removed));
  const pct = (s: number) => `${duration > 0 ? (100 * s) / duration : 0}%`;
  const now = () => video.currentTime;
  const hint = $derived(
    open !== null ? `Pezzo da togliere da ${clock(open)}: vai dove finisce e premi «Togli fin qui».`
    : cuts.length === 0 ? 'Puoi togliere più pezzi in una volta sola. Vai dove comincia il primo e premi «Togli da qui».'
    : `${cuts.length === 1 ? '1 pezzo segnato' : `${cuts.length} pezzi segnati`}. Puoi segnarne altri allo stesso modo: alla fine «Taglia» li toglie tutti insieme.`);
  const seek = (s: number) => { trying = null; video.currentTime = Math.min(Math.max(0, s), duration); };

  /** In ordine e uniti se si toccano, come farà il server; i pezzetti sotto il mezzo secondo si ignorano. */
  function put(list: Piece[]) {
    const out: Piece[] = [];
    for (const c of list.filter((c) => c.to - c.from >= 0.5).sort((a, b) => a.from - b.from)) {
      const last = out[out.length - 1];
      if (last && c.from - last.to < 0.5) last.to = Math.max(last.to, c.to);
      else out.push({ ...c });
    }
    cuts = out;
    sel = null;
    trying = null;
  }
  const add = (a: number, b: number) => put([...cuts, { from: Math.min(a, b), to: Math.max(a, b) }]);

  function mark() {
    if (open === null) { open = now(); return; }
    add(open, now());
    open = null;
  }

  function pick(i: number, side: 'from' | 'to') {
    const c = cuts[i];
    if (!c) return;
    video.pause();
    seek(c[side]);
    sel = { i, side };
  }

  function move() {
    if (!sel) return;
    const { i, side } = sel;
    const t = now();
    put(cuts.map((c, k) => (k !== i ? c : side === 'from' ? { from: Math.min(t, c.to), to: c.to } : { from: c.from, to: Math.max(t, c.from) })));
  }

  // prova: parte 4 secondi prima del pezzo, lo salta e si ferma 5 secondi dopo
  function tryCut(i: number) {
    const c = cuts[i];
    if (!c) return;
    seek(c.from > 0.5 ? c.from - 4 : c.to);
    trying = i;
    video.play().catch(() => {});
  }
  $effect(() => {
    const c = trying === null ? undefined : cuts[trying];
    if (!c || !playing) return;
    if (current >= c.from && current < c.to - 0.05) video.currentTime = c.to;
    else if (current > c.to + 5) { trying = null; video.pause(); }
  });

  async function close() {
    if (cuts.length > 0 && !(await ask({ title: 'Uscire dal taglio?', text: 'I pezzi segnati si perdono; il file resta com\'è.', ok: 'Esci' }))) return;
    onclose();
  }

  async function send() {
    busy = true;
    error = '';
    try {
      const row = await api.cutItem(item.id, { cuts: cuts.map((c) => ({ fromS: c.from, toS: c.to })), replace, profileId: session.profile?.id ?? null });
      job = replace ? row : null;
      sending = false;
      done = `Il taglio di «${item.title}» è in coda sul server: alla fine arriva una notifica. ` +
        (replace ? 'Il file tagliato prenderà il posto dell\'originale.' : 'Il file tagliato andrà accanto all\'originale, con «(tagliato)» nel nome.');
    } catch (e) { error = e instanceof ApiError ? e.message : 'Taglio non avviato'; }
    finally { busy = false; }
  }

  function dialog(node: HTMLDialogElement) {
    node.showModal();
    node.addEventListener('cancel', (e) => { e.preventDefault(); sending = false; });
    node.addEventListener('click', (e) => { if (e.target === node) sending = false; });
  }
</script>

{#if done}<NoticeDialog title="Taglio in coda" text={done} onclose={() => onclose(job)} />{/if}
{#if sending}
  <dialog use:dialog aria-labelledby="ct-title">
    <div class="box">
      <h2 id="ct-title">Tagliare «{item.title}»?</h2>
      <p>{cuts.length === 1 ? 'Un pezzo tolto' : `${cuts.length} pezzi tolti`}, {clock(removed)} in tutto. Restano {clock(left)}.</p>
      <fieldset>
        <legend class="sr-only">Che fare dell'originale</legend>
        <label class="opt"><input type="radio" name="ct-replace" value={false} bind:group={replace} />
          <span><strong>Tieni anche l'originale</strong><br /><span class="muted">Il file tagliato va accanto, con «(tagliato)» nel nome.</span></span></label>
        <label class="opt" class:off={item.subtitles.length > 0}><input type="radio" name="ct-replace" value={true} bind:group={replace} disabled={item.subtitles.length > 0} />
          <span><strong>Sostituisci l'originale</strong><br /><span class="muted">{item.subtitles.length > 0 ? 'Non si può: il taglio non porta con sé i sottotitoli di questo file.' : 'Il server controlla prima il file nuovo; poi l\'originale sparisce e non si può tornare indietro.'}</span></span></label>
      </fieldset>
      <p class="muted small">Non si ricodifica, quindi la qualità resta la stessa. Dopo ogni pezzo tolto può restare qualche secondo di quello che c'era prima: mai un pezzo di film in meno.</p>
      <p class="err" role="alert">{error}</p>
      <div class="actions">
        <button type="button" class="ghost" onclick={() => (sending = false)}>Annulla</button>
        <Button variant="primary" disabled={busy} onclick={send}>{busy ? 'Un momento…' : 'Taglia'}</Button>
      </div>
    </div>
  </dialog>
{/if}

<div class="panel" role="group" aria-label="Taglio">
  <div class="row head">
    <strong>Taglio</strong>
    <span class="muted hint">{hint}</span>
    <span class="sum">Resta {clock(left)} di {clock(duration)}</span>
  </div>

  <div class="seek">
    <span>{clock(current)}</span>
    <div class="track">
      <div class="marks" aria-hidden="true">
        {#each cuts as c, i (i)}<span class="cut" style:left={pct(c.from)} style:width={pct(c.to - c.from)}></span>{/each}
        {#if open !== null}<span class="cut opening" style:left={pct(Math.min(open, current))} style:width={pct(Math.max(Math.abs(current - open), duration / 400))}></span>{/if}
      </div>
      <input type="range" min="0" max={Math.max(1, duration)} step="0.1" value={current} oninput={(e) => seek(Number(e.currentTarget.value))} aria-label="Posizione nel video" aria-valuetext={clock(current)} />
    </div>
    <span>{clock(duration)}</span>
  </div>

  <div class="row">
    <button type="button" class="txt" onclick={() => seek(now() - 10)} aria-label="Indietro di 10 secondi">−10 s</button>
    <button type="button" class="txt" onclick={() => seek(now() - 1)} aria-label="Indietro di un secondo">−1 s</button>
    <button type="button" class="play" aria-label={playing ? 'Pausa' : 'Riproduci'} onclick={() => (video.paused ? video.play().catch(() => {}) : video.pause())}>
      <svg width="18" height="18" viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">{#if playing}<rect x="6" y="5" width="4" height="14" rx="1" /><rect x="14" y="5" width="4" height="14" rx="1" />{:else}<path d="M8 5v14l11-7z" />{/if}</svg>
    </button>
    <button type="button" class="txt" onclick={() => seek(now() + 1)} aria-label="Avanti di un secondo">+1 s</button>
    <button type="button" class="txt" onclick={() => seek(now() + 10)} aria-label="Avanti di 10 secondi">+10 s</button>
    <button type="button" class="txt" onclick={() => seek(now() + 60)} aria-label="Avanti di un minuto">+1 min</button>
    <button type="button" class="out mark" class:on={open !== null} onclick={mark}>{open !== null ? 'Togli fin qui' : cuts.length > 0 ? 'Togli anche da qui' : 'Togli da qui'}</button>
    <button type="button" class="out" disabled={open !== null || current < 0.5} onclick={() => add(0, now())}>Togli tutto prima</button>
    <button type="button" class="out" disabled={open !== null || duration - current < 0.5} onclick={() => add(now(), duration)}>Togli tutto dopo</button>
    <button type="button" class="out" disabled={!sel} onclick={move}>{sel?.side === 'to' ? 'Sposta qui la fine' : 'Sposta qui l\'inizio'}</button>
  </div>

  <ul class="pieces" aria-label="Pezzi da togliere">
    {#each cuts as c, i (i)}
      <li>
        <button type="button" class="t" class:on={sel?.i === i && sel.side === 'from'} onclick={() => pick(i, 'from')} aria-label="Vai all'inizio del pezzo {i + 1}, {clock(c.from)}">{clock(c.from)}</button>
        <span aria-hidden="true">–</span>
        <button type="button" class="t" class:on={sel?.i === i && sel.side === 'to'} onclick={() => pick(i, 'to')} aria-label="Vai alla fine del pezzo {i + 1}, {clock(c.to)}">{clock(c.to)}</button>
        <button type="button" class="t try" onclick={() => tryCut(i)} title="Guarda come viene il salto">Prova</button>
        <button type="button" class="trash" aria-label="Rimetti il pezzo {i + 1}" title="Rimetti questo pezzo" onclick={() => put(cuts.filter((_, k) => k !== i))}>
          <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M3 6h18M8 6V4a1 1 0 0 1 1-1h6a1 1 0 0 1 1 1v2M19 6l-1 14a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2L5 6M10 11v6M14 11v6" /></svg>
        </button>
      </li>
    {:else}
      <li class="none muted">Nessun pezzo segnato: li trovi qui man mano che li segni</li>
    {/each}
  </ul>

  <div class="row end">
    <button type="button" class="out" onclick={() => (open !== null ? (open = null) : close())}>{open !== null ? 'Lascia stare questo pezzo' : 'Esci dal taglio'}</button>
    <Button variant="primary" disabled={cuts.length === 0 || open !== null || left < 1} onclick={() => { video.pause(); error = ''; sending = true; }}>{cuts.length > 1 ? `Taglia ${cuts.length} pezzi…` : 'Taglia…'}</Button>
  </div>
</div>

<style>
  .panel { position: absolute; left: 0; right: 0; bottom: 0; padding: 14px 32px 20px; background: rgba(13, 16, 21, 0.9); border-top: 1px solid var(--line-strong); display: flex; flex-direction: column; gap: 10px; }
  .row { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; }
  .head { font-size: 14px; min-height: 22px; }
  .hint { flex: 1 1 0; min-width: 0; }
  .sum { font-variant-numeric: tabular-nums; }
  .end { justify-content: flex-end; }
  .muted { color: var(--muted); }
  .seek { display: flex; align-items: center; gap: 14px; font-size: 13px; color: var(--text-2); font-variant-numeric: tabular-nums; }
  .track { position: relative; flex: 1 1 0; height: 30px; }
  .track input { position: absolute; inset: 0; width: 100%; margin: 0; background: none; accent-color: var(--blue); cursor: pointer; }
  .marks { position: absolute; left: 8px; right: 8px; top: 0; height: 100%; }
  .cut { position: absolute; top: 1px; bottom: 1px; min-width: 2px; border-radius: 3px; background: var(--orange); opacity: 0.55; }
  .cut.opening { opacity: 0.3; }
  .play { width: 44px; height: 44px; border-radius: 50%; border: 0; background: var(--text); color: var(--bg); display: flex; align-items: center; justify-content: center; cursor: pointer; }
  .txt { min-width: 44px; height: 44px; padding: 0 8px; border-radius: 10px; border: 0; background: none; color: var(--text); font-size: 14px; font-weight: 600; cursor: pointer; }
  .out { min-height: 44px; padding: 0 14px; border-radius: 10px; border: 1px solid var(--line-btn); background: none; color: var(--text); font-size: 14px; cursor: pointer; }
  .out:disabled { opacity: 0.4; cursor: default; }
  .mark { min-width: 156px; border-color: var(--orange); font-weight: 600; }
  .mark.on { background: var(--orange); color: var(--bg); }
  .pieces { list-style: none; margin: 0; padding: 0; display: flex; gap: 8px; overflow-x: auto; min-height: 52px; align-items: center; }
  .pieces li { display: flex; align-items: center; gap: 4px; flex: 0 0 auto; padding: 3px 6px; border-radius: 10px; background: var(--raised); font-size: 14px; font-variant-numeric: tabular-nums; }
  .pieces li.none { background: none; padding-left: 0; }
  .t { min-height: 36px; padding: 0 8px; border: 1px solid transparent; border-radius: 8px; background: none; color: var(--text); font-size: 14px; cursor: pointer; }
  .t.on { border-color: var(--orange); color: var(--orange-text); }
  .try { color: var(--link); }
  .trash { width: 36px; height: 36px; display: inline-flex; align-items: center; justify-content: center; border: 0; background: none; color: var(--muted); cursor: pointer; }
  .trash:hover { color: var(--orange-text); }
  dialog { width: min(520px, calc(100vw - 32px)); padding: 0; border: 1px solid var(--line-strong); border-radius: var(--radius-l); background: var(--surface); color: var(--text); }
  dialog::backdrop { background: rgba(5, 7, 10, 0.7); }
  .box { display: flex; flex-direction: column; gap: 12px; padding: 22px 24px; }
  h2 { font-size: 20px; margin: 0; overflow-wrap: anywhere; }
  p { margin: 0; font-size: 15px; line-height: 1.5; }
  .small { font-size: 13px; }
  .err { color: var(--rec-text); min-height: 1.5em; }
  fieldset { border: 0; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 8px; }
  .opt { display: flex; gap: 12px; align-items: flex-start; padding: 12px 14px; border: 1px solid var(--line); border-radius: var(--radius); background: var(--card); cursor: pointer; font-size: 15px; }
  .opt.off { cursor: default; opacity: 0.7; }
  .opt input { margin-top: 4px; width: 18px; height: 18px; flex: 0 0 auto; }
  .actions { display: flex; justify-content: flex-end; gap: 10px; }
  .ghost { min-height: 44px; padding: 0 18px; border-radius: var(--radius); border: 1px solid var(--line-btn); background: none; color: var(--text); font-size: 15px; font-weight: 600; cursor: pointer; }
  @media (max-width: 720px) {
    .panel { padding: 10px 14px 14px; gap: 6px; }
    .hint { flex-basis: 100%; order: 3; min-height: 40px; }
    .head strong { flex: 1; }
    .out { padding: 0 10px; font-size: 13px; }
  }
</style>
