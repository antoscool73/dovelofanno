<script lang="ts">
  // «Scegli i film che ti piacciono» (08/12/2026, profilo dei gusti): i film più votati tra quelli noti, a locandine; un
  // tocco li sceglie. Con almeno 5 titoli che piacciono «Scelti per te» comincia a proporre. Si apre dalla riga Scelti
  // per te (profilo ancora vuoto) e da Preferenze › I tuoi gusti.
  import { untrack } from 'svelte';
  import Button from './Button.svelte';
  import PosterImg from './PosterImg.svelte';
  import { api, ApiError, type StarterFilm } from '../api/client';
  import { vote } from '../format';

  let { profileId, need = 5, onclose }: { profileId: number; need?: number; onclose: (saved: boolean) => void } = $props();

  let films = $state<StarterFilm[]>([]);
  let chosen = $state<Set<number>>(new Set());
  let loading = $state(true);
  let busy = $state(false);
  let error = $state('');

  // I film si leggono una volta, all'apertura della finestra (come prima: untrack dice solo a Svelte che è voluto).
  api.tasteStarter(untrack(() => profileId))
    .then((f) => { films = f; chosen = new Set(f.filter((x) => x.liked).map((x) => x.workId)); })
    .catch((e) => { error = e instanceof ApiError ? e.message : 'Film non letti'; })
    .finally(() => { loading = false; });

  function toggle(id: number) {
    const s = new Set(chosen);
    if (s.has(id)) s.delete(id); else s.add(id);
    chosen = s;
  }

  async function save() {
    busy = true;
    try { await api.setTasteLikes(profileId, [...chosen]); onclose(true); }
    catch (e) { error = e instanceof ApiError ? e.message : 'Non salvato'; busy = false; }
  }

  function dialog(node: HTMLDialogElement) {
    node.showModal();
    node.addEventListener('cancel', (e) => { e.preventDefault(); onclose(false); });
    node.addEventListener('click', (e) => { if (e.target === node) onclose(false); });
  }
</script>

<dialog use:dialog aria-labelledby="st-title">
  <div class="box">
    <h2 id="st-title">Scegli i film che ti piacciono</h2>
    <p class="muted">Tocca le locandine dei film che ti sono piaciuti: da lì DoveLoFanno capisce generi, registi e attori che fanno per te.
      {#if chosen.size < need}Ne servono almeno {need}.{/if}</p>
    {#if loading}<p class="muted" role="status">Un momento…</p>
    {:else if films.length === 0}<p class="muted">Per ora non conosco abbastanza film: torna quando la guida e i voti sono pronti.</p>
    {:else}
      <ul class="grid">
        {#each films as f (f.workId)}
          {@const on = chosen.has(f.workId)}
          <li>
            <button type="button" class="film" class:on aria-pressed={on} onclick={() => toggle(f.workId)} title={f.title}>
              <span class="poster"><PosterImg src={f.poster} title={f.title} />{#if on}<span class="tick" aria-hidden="true">✓</span>{/if}</span>
              <span class="t">{f.title}</span>
              <span class="m muted small">{[f.year || '', f.rating != null ? `★ ${vote(f.rating)}` : ''].filter(Boolean).join(' · ')}</span>
            </button>
          </li>
        {/each}
      </ul>
    {/if}
    {#if error}<p class="error small" role="alert">{error}</p>{/if}
    <div class="actions">
      <span class="count muted small">{chosen.size} {chosen.size === 1 ? 'scelto' : 'scelti'}</span>
      <button type="button" class="cancel" onclick={() => onclose(false)}>Annulla</button>
      <Button variant="primary" disabled={busy || loading} onclick={save}>Salva</Button>
    </div>
  </div>
</dialog>

<style>
  dialog {
    width: min(920px, calc(100vw - 32px)); max-height: calc(100vh - 48px); padding: 0; border: 1px solid var(--line-strong);
    border-radius: var(--radius-l); background: var(--surface); color: var(--text);
  }
  dialog::backdrop { background: rgba(5, 7, 10, 0.7); }
  .box { display: flex; flex-direction: column; gap: 12px; padding: 22px 24px; max-height: calc(100vh - 50px); }
  h2 { font-size: 20px; margin: 0; }
  p { margin: 0; font-size: 15px; line-height: 1.5; }
  .grid {
    list-style: none; margin: 0; padding: 2px; display: grid; gap: 14px; overflow-y: auto; min-height: 0;
    grid-template-columns: repeat(auto-fill, minmax(118px, 1fr));
  }
  .film { display: flex; flex-direction: column; gap: 4px; width: 100%; padding: 0; border: 0; background: none; color: inherit; text-align: left; cursor: pointer; font: inherit; }
  .poster { position: relative; display: block; aspect-ratio: 2 / 3; border-radius: var(--radius); overflow: hidden; outline: 3px solid transparent; outline-offset: -3px; }
  .film.on .poster { outline-color: var(--blue); }
  .film:not(.on) .poster :global(img) { filter: saturate(0.85); }
  .tick {
    position: absolute; top: 6px; right: 6px; width: 28px; height: 28px; border-radius: 50%; display: grid; place-items: center;
    background: var(--blue); color: #fff; font-weight: 700;
  }
  .t { font-size: 14px; font-weight: 600; line-height: 1.25; overflow: hidden; display: -webkit-box; -webkit-line-clamp: 2; line-clamp: 2; -webkit-box-orient: vertical; }
  .actions { display: flex; justify-content: flex-end; align-items: center; flex-wrap: wrap; gap: 10px; margin-top: 4px; }
  .count { margin-right: auto; }
  .cancel { min-height: 44px; padding: 0 18px; border-radius: var(--radius); font: inherit; font-size: 15px; font-weight: 600; cursor: pointer; border: 1px solid var(--line-btn); background: none; color: var(--text); }
  .cancel:hover { background: var(--raised); }
</style>
