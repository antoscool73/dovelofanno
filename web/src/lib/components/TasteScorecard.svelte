<script lang="ts">
  // Scorecard di «Scelti per te» (08/12/2026, Antonio: «una backdoor per vedere la scorecard»): ogni candidato con il
  // punteggio scomposto e dove è finito. Si apre da Preferenze › I tuoi gusti con cinque clic sul titolo o con
  // /preferenze#scorecard. Non è nel contratto v1: è solo per capire i conti.
  import { api, ApiError, type Scorecard, type ScoreRow } from '../api/client';
  import { navigate } from '../router.svelte';

  let { profileId }: { profileId: number } = $props();

  let card = $state<Scorecard | null>(null);
  let error = $state('');
  let filter = $state<ScoreRow['status'] | 'all'>('all');
  let open = $state<number | null>(null);
  let showProfile = $state(false);

  async function load(id: number) {
    card = null;
    error = '';
    try { card = await api.scorecard(id); } catch (e) { error = e instanceof ApiError ? e.message : 'Scorecard non letta'; }
  }
  $effect(() => { load(profileId); });

  const statusLabel: Record<ScoreRow['status'], string> = {
    picked: 'Scelto', explore: 'Fuori dal solito', beyond: 'Oltre i primi 36', below: 'Sotto soglia', negative: 'Gusti negativi', muted: 'Escluso',
  };
  const order: ScoreRow['status'][] = ['picked', 'explore', 'beyond', 'below', 'negative', 'muted'];
  const counts = $derived(Object.fromEntries(order.map((s) => [s, card?.counts[s] ?? 0])) as Record<ScoreRow['status'], number>);
  const shown = $derived(Object.fromEntries(order.map((s) => [s, card?.rows.filter((r) => r.status === s).length ?? 0])) as Record<ScoreRow['status'], number>);
  const rows = $derived((card?.rows ?? []).filter((r) => filter === 'all' || r.status === filter));
  const n = (v: number, d = 2) => v.toLocaleString('it-IT', { minimumFractionDigits: d, maximumFractionDigits: d });
  const pct = (v: number) => `${Math.round(v * 100)}%`;
</script>

<section class="sc" aria-label="Scorecard di Scelti per te">
  <header>
    <h3>Scorecard</h3>
    <button type="button" class="link" onclick={() => load(profileId)}>Ricalcola</button>
  </header>
  <p class="f-muted small">Punteggio = 60% gusti (rispetto al candidato più vicino) + 25% voto ((voto − 5) / 3,5; senza voto 0,4) + 15% se TMDB lo consiglia accanto a un titolo amato. Gusti = somma di peso nel profilo × rarità × peso del tipo (genere 1, regia 1,6, attore 0,9, paese e decennio 0,4, tipo 0,1), divisa per √caratteristiche. Scelto se almeno il 15% del più vicino; 1 su 5 «fuori dal solito» con voto ≥ 7,3; massimo 3 per genere in testa.</p>
  {#if error}<p class="f-error" role="alert">{error}</p>{/if}
  {#if !card && !error}<p class="f-muted">Calcolo…</p>{/if}
  {#if card}
    <p class="small">
      {card.liked} titoli piaciuti (servono 5{card.coldStart ? ': profilo ancora vuoto, «Scelti per te» non mostra nulla' : ''}), {card.loved} amati (≥ +2, per i consigliati TMDB).
      Opere lette: {card.pool}; candidati (film, serie, documentari non noti, in TV entro 7 giorni o nei tuoi abbonamenti): {card.candidates}.
    </p>
    <div class="filters" role="group" aria-label="Filtra per esito">
      <button type="button" class:on={filter === 'all'} onclick={() => (filter = 'all')}>Tutti {card.candidates}</button>
      {#each order as s (s)}
        {#if counts[s] > 0}<button type="button" class:on={filter === s} onclick={() => (filter = s)}>{statusLabel[s]} {counts[s]}</button>{/if}
      {/each}
    </div>
    {#if filter !== 'all' && shown[filter] < counts[filter]}<p class="f-muted small">Qui i primi {shown[filter]} su {counts[filter]}, i più vicini ai tuoi gusti.</p>{/if}
    {#if filter === 'all' && card.rows.length < card.candidates}<p class="f-muted small">Qui {card.rows.length} candidati su {card.candidates}: tutti quelli scelti e i primi 150 di ogni altro esito.</p>{/if}

    <div class="table" role="table" aria-label="Candidati">
      <div class="row head" role="row">
        <span role="columnheader">#</span><span role="columnheader">Titolo</span><span role="columnheader">Punti</span>
        <span role="columnheader">Gusti</span><span role="columnheader">Voto</span><span role="columnheader">Esito e perché</span>
      </div>
      {#each rows as r (r.workId)}
        <button type="button" class="row" role="row" aria-expanded={open === r.workId} onclick={() => (open = open === r.workId ? null : r.workId)}>
          <span role="cell" class="num">{r.position || '–'}</span>
          <span role="cell" class="title"><strong>{r.title}</strong><span class="f-muted">{r.year || ''} · {r.when}</span></span>
          <span role="cell" class="num big">{r.match}</span>
          <span role="cell" class="num" title="grezzo {n(r.raw, 3)}">{pct(r.taste)}</span>
          <span role="cell" class="num" title="qualità {n(r.quality)}">{r.rating != null ? '★ ' + n(r.rating, 1) : '–'}</span>
          <span role="cell" class="why">
            <span class="st st-{r.status}">{statusLabel[r.status]}{r.mutedBy ? `: ${r.mutedBy}` : ''}</span>
            {#if r.recommendedBy}<span class="f-muted">TMDB, accanto a «{r.recommendedBy}» +15</span>{/if}
            {#if r.status === 'picked' || r.status === 'explore' || r.status === 'beyond'}<span class="f-muted">{r.reason}</span>{/if}
          </span>
        </button>
        {#if open === r.workId}
          <div class="parts">
            <a href="/opera/{r.workId}" onclick={navigate}>Apri la scheda</a>
            <div class="ptable" role="table" aria-label="Contributi di {r.title}">
              <div class="prow head" role="row"><span>Caratteristica</span><span>Profilo</span><span>Rarità</span><span>Tipo</span><span>Contributo</span></div>
              {#each r.contributions as c (c.feature)}
                <div class="prow" role="row" class:neg={c.value < 0} class:zero={c.value === 0}>
                  <span>{c.label} <span class="f-muted">{c.feature.slice(0, 1)}</span></span>
                  <span class="num">{n(c.profileWeight)}</span><span class="num">{n(c.idf)}</span><span class="num">{n(c.typeWeight, 1)}</span><span class="num">{n(c.value)}</span>
                </div>
              {/each}
            </div>
          </div>
        {/if}
      {/each}
    </div>

    <button type="button" class="link" onclick={() => (showProfile = !showProfile)}>{showProfile ? 'Nascondi' : 'Mostra'} i pesi grezzi del profilo ({card.profile.length})</button>
    {#if showProfile}
      <div class="ptable" role="table" aria-label="Pesi del profilo">
        {#each card.profile as c (c.feature)}
          <div class="prow two" role="row" class:neg={c.profileWeight < 0}><span>{c.label} <span class="f-muted">{c.feature}</span></span><span class="num">{n(c.profileWeight)}</span></div>
        {/each}
      </div>
    {/if}
  {/if}
</section>

<style>
  .sc { display: flex; flex-direction: column; gap: 10px; border: 1px dashed var(--line-btn); border-radius: var(--radius-l); padding: 16px 18px; }
  header { display: flex; align-items: baseline; gap: 14px; }
  h3 { margin: 0; font-size: 17px; }
  .small { font-size: 13px; margin: 0; }
  .link { background: none; border: 0; padding: 0; color: var(--blue); cursor: pointer; font-size: 13px; text-align: left; }
  .filters { display: flex; flex-wrap: wrap; gap: 6px; }
  .filters button { min-height: 30px; padding: 0 10px; border-radius: 15px; border: 1px solid var(--line-btn); background: none; color: var(--text-2); font-size: 13px; cursor: pointer; }
  .filters button.on { background: var(--raised); color: var(--text); border-color: var(--text-2); }
  .table { display: flex; flex-direction: column; border: 1px solid var(--line); border-radius: var(--radius-s); overflow: hidden; }
  .row { display: grid; grid-template-columns: 34px minmax(0, 2fr) 48px 52px 60px minmax(0, 2fr); gap: 10px; align-items: center; padding: 8px 10px;
    border: 0; border-bottom: 1px solid var(--line); background: none; color: var(--text); text-align: left; font: inherit; font-size: 13px; cursor: pointer; }
  .row:hover { background: var(--raised); }
  .row.head { font-weight: 600; color: var(--muted); cursor: default; }
  .row.head:hover { background: none; }
  .title, .why { display: flex; flex-direction: column; gap: 2px; min-width: 0; }
  .title strong, .title span, .why span { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
  .num { text-align: right; font-variant-numeric: tabular-nums; }
  .big { font-weight: 700; }
  .st { font-weight: 600; }
  .st-picked { color: var(--green-text); }
  .st-explore { color: var(--blue); }
  .st-muted, .st-negative { color: var(--orange-text); }
  .st-below, .st-beyond { color: var(--muted); }
  .parts { display: flex; flex-direction: column; gap: 8px; padding: 10px 14px 14px 54px; background: var(--surface); border-bottom: 1px solid var(--line); font-size: 13px; }
  .parts a { color: var(--blue); }
  .ptable { display: flex; flex-direction: column; font-size: 13px; max-width: 640px; }
  .prow { display: grid; grid-template-columns: minmax(0, 1fr) 70px 60px 50px 80px; gap: 10px; padding: 3px 0; border-bottom: 1px solid var(--line); }
  .prow.two { grid-template-columns: minmax(0, 1fr) 80px; }
  .prow.head { font-weight: 600; color: var(--muted); }
  .prow.neg { color: var(--orange-text); }
  .prow.zero { color: var(--muted); }
  @media (max-width: 720px) {
    .row { grid-template-columns: 28px minmax(0, 1fr) 40px; }
    .row > span:nth-child(4), .row > span:nth-child(5) { display: none; }
    .row .why { grid-column: 2 / -1; }
    .parts { padding-left: 14px; }
  }
</style>
