<script lang="ts">
  // «Aggiungi a una lista» con il «più» (30/11/2026, Antonio): un solo pulsante apre questo popup e si sceglie La mia lista,
  // la lista di famiglia (vale per tutti i profili) o una o più delle altre, con una spunta ciascuna. Sostituisce i due
  // pulsanti «Aggiungi alla mia lista» e «Aggiungi a una lista». Le liste dinamiche (fatte da una ricerca) non compaiono: i
  // titoli li trova la ricerca. Se la famiglia non ha ancora una lista a mano, «Lista di famiglia» c'è lo stesso e si crea alla
  // prima spunta (solo un adulto). Togliere chiede conferma, come altrove.
  import Button from './Button.svelte';
  import { api, ApiError, type ListSummary } from '../api/client';
  import { ask } from '../confirm.svelte';
  import { session } from '../session.svelte';

  let { workId, title, onchange, onclose }: {
    workId: number;
    title: string;
    /** dopo ogni cambio: in quante liste è il titolo e se è in La mia lista */
    onchange?: (s: { inTonight: boolean; count: number }) => void;
    onclose: () => void;
  } = $props();

  const FAMILY_NAME = 'Lista di famiglia';
  const child = $derived(!!session.profile?.isChild);
  let lists = $state<ListSummary[]>([]);
  let inside = $state<Set<number>>(new Set());
  let loaded = $state(false);
  let busy = $state<number | string | null>(null);
  let error = $state('');
  let newName = $state('');

  // a mano e modificabili: prima La mia lista, poi quelle di famiglia, poi le mie
  const manual = $derived(lists.filter((l) => !l.query && l.canEdit));
  const tonight = $derived(manual.find((l) => l.isTonight) ?? null);
  const family = $derived(manual.filter((l) => !l.isTonight && l.family));
  const mine = $derived(manual.filter((l) => !l.isTonight && !l.family));

  async function load() {
    const p = session.profile;
    if (!p) return;
    try {
      const [l, w] = await Promise.all([api.lists(p.id), api.work(workId, p.id)]);
      lists = l;
      inside = new Set(w.lists.map((x) => x.id));
      loaded = true;
    } catch (e) {
      error = e instanceof ApiError ? e.message : 'Liste non lette';
    }
  }
  $effect(() => { void workId; void session.profile; load(); });

  function report() {
    onchange?.({ inTonight: !!tonight && inside.has(tonight.id), count: inside.size });
  }

  async function toggle(l: ListSummary) {
    const p = session.profile;
    if (!p || busy != null) return;
    const has = inside.has(l.id);
    if (has && !(await ask({ title: `Togliere «${title}» da ${l.isTonight ? 'La mia lista' : `«${l.name}»`}?`, text: 'Lo rimetti quando vuoi con il più.', ok: 'Togli dalla lista' }))) return;
    busy = l.id;
    error = '';
    try {
      if (l.isTonight) { if (has) await api.removeTonight(p.id, workId); else await api.addTonight(p.id, workId); }
      else if (has) await api.removeFromList(p.id, l.id, workId);
      else await api.addToList(p.id, l.id, workId);
      const next = new Set(inside);
      if (has) next.delete(l.id); else next.add(l.id);
      inside = next;
      report();
    } catch (e) {
      error = e instanceof ApiError ? e.message : 'Lista non aggiornata';
    } finally {
      busy = null;
    }
  }

  // crea una lista (di famiglia o mia) e ci mette subito il titolo
  async function create(name: string, fam: boolean) {
    const p = session.profile;
    if (!p || busy != null || !name.trim()) return;
    busy = fam ? 'family' : 'new';
    error = '';
    try {
      const l = await api.createList(p.id, name.trim(), fam && !child);
      await api.addToList(p.id, l.id, workId);
      lists = [...lists, l];
      inside = new Set([...inside, l.id]);
      if (!fam) newName = '';
      report();
    } catch (e) {
      error = e instanceof ApiError ? e.message : 'Lista non creata';
    } finally {
      busy = null;
    }
  }

  function dialog(node: HTMLDialogElement) {
    node.showModal();
    node.addEventListener('cancel', (e) => { e.preventDefault(); onclose(); });
    node.addEventListener('click', (e) => { if (e.target === node) onclose(); });
  }
</script>

{#snippet row(l: ListSummary, name: string, hint: string)}
  <label class="row" class:busy={busy === l.id}>
    <input type="checkbox" checked={inside.has(l.id)} disabled={busy != null} onchange={(e) => { e.currentTarget.checked = inside.has(l.id); toggle(l); }} />
    <span class="txt"><span class="name">{name}</span>{#if hint}<span class="hint">{hint}</span>{/if}</span>
  </label>
{/snippet}

<dialog use:dialog aria-labelledby="lp-title">
  <div class="panel">
    <div class="head">
      <div><div class="over">Aggiungi a una lista</div><h2 id="lp-title">{title}</h2></div>
      <button type="button" class="x" aria-label="Chiudi" onclick={onclose}>✕</button>
    </div>

    {#if !loaded && !error}
      <p class="hint" role="status">Un momento…</p>
    {:else if loaded}
      <div class="rows" role="group" aria-label="Liste">
        {#if tonight}{@render row(tonight, 'La mia lista', 'Solo tua: i titoli che vuoi vedere')}{/if}
        {#each family as l (l.id)}{@render row(l, l.name, 'Di famiglia: la vedono tutti i profili')}{/each}
        {#if family.length === 0 && !child}
          <label class="row" class:busy={busy === 'family'}>
            <input type="checkbox" checked={false} disabled={busy != null} onchange={(e) => { e.currentTarget.checked = false; create(FAMILY_NAME, true); }} />
            <span class="txt"><span class="name">{FAMILY_NAME}</span><span class="hint">Di famiglia: la vedono tutti i profili</span></span>
          </label>
        {/if}
        {#each mine as l (l.id)}{@render row(l, l.name, '')}{/each}
      </div>

      <form class="new" onsubmit={(e) => { e.preventDefault(); create(newName, false); }}>
        <input bind:value={newName} maxlength="28" placeholder="Nuova lista, per esempio Da rivedere" aria-label="Nome della nuova lista" />
        <Button type="submit" variant="secondary" disabled={busy != null || !newName.trim()}>Crea</Button>
      </form>
    {/if}

    {#if error}<p class="error" role="alert">{error}</p>{/if}
    <div class="actions"><Button variant="primary" onclick={onclose}>Fatto</Button></div>
  </div>
</dialog>

<style>
  dialog {
    width: min(480px, calc(100vw - 32px)); max-height: calc(100dvh - 48px); padding: 0; border: 1px solid var(--line-strong);
    border-radius: var(--radius-l); background: var(--surface); color: var(--text); overflow: auto;
  }
  dialog::backdrop { background: rgba(5, 7, 10, 0.7); }
  .panel { display: flex; flex-direction: column; gap: 16px; padding: 24px; }
  .head { display: flex; justify-content: space-between; align-items: flex-start; gap: 12px; }
  .over { font-size: 13px; color: var(--muted); }
  h2 { font-size: 22px; line-height: 1.2; overflow-wrap: anywhere; }
  .x { flex: 0 0 auto; width: 36px; height: 36px; border: 0; border-radius: 50%; background: none; color: var(--muted); font-size: 16px; cursor: pointer; }
  .x:hover { background: var(--raised); color: var(--text); }
  .rows { display: flex; flex-direction: column; border: 1px solid var(--line-strong); border-radius: 12px; overflow: hidden; }
  .row { display: flex; align-items: center; gap: 14px; min-height: 56px; padding: 8px 16px; border-bottom: 1px solid var(--line); cursor: pointer; }
  .row:last-child { border-bottom: 0; }
  .row:hover { background: var(--raised); }
  .row.busy { opacity: 0.6; cursor: progress; }
  .row input { flex: 0 0 auto; width: 20px; height: 20px; accent-color: var(--blue); }
  .txt { display: flex; flex-direction: column; min-width: 0; }
  .name { font-size: 16px; font-weight: 600; overflow-wrap: anywhere; }
  .hint { margin: 0; font-size: 13px; color: var(--muted); }
  .new { display: flex; gap: 10px; }
  .new input {
    flex: 1 1 auto; min-width: 0; min-height: 44px; padding: 0 12px; border-radius: var(--radius-s);
    border: 1px solid var(--line-strong); background: var(--card); color: var(--text); font-size: 15px;
  }
  .error { margin: 0; font-size: 14px; color: var(--rec-text); }
  .actions { display: flex; justify-content: flex-end; }
</style>
