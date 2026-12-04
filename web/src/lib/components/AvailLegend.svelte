<script lang="ts">
  // Legenda delle icone sulle locandine (AvailBadges), una riga piccola.
  import AvailBadges from './AvailBadges.svelte';
  const one = (k: 'tv' | 'home' | 'mine' | 'pay') => ({ tv: k === 'tv' ? 'x' : '', home: k === 'home', mine: k === 'mine' ? ['x'] : [], pay: k === 'pay' ? ['x'] : [] });
  // scritte corte, per stare nella riga di «Indietro» (Antonio, 01/12/2026); la spiegazione lunga nel fumetto
  const items = [
    { k: 'tv', label: 'In TV gratis', short: 'TV gratis', tip: 'Passa su un canale che vedi senza pagare' },
    { k: 'home', label: 'Nella mia Libreria', short: 'In casa', tip: 'Ce l’hai in casa: nella libreria o registrato' },
    { k: 'mine', label: 'Nei miei abbonamenti', short: 'Abbonamenti', tip: 'In streaming in uno dei miei abbonamenti' },
    { k: 'pay', label: 'A pagamento', short: 'A pagamento', tip: 'Su un canale a pagamento che non hai, a noleggio o da comprare' },
  ] as const;
</script>

<p class="legend" aria-label="Legenda delle icone sulle locandine">
  {#each items as it (it.k)}
    <span class="it" title={it.tip}><span class="ic" aria-hidden="true"><AvailBadges a={one(it.k)} size={18} /></span><span class="full">{it.label}</span><span class="short">{it.short}</span></span>
  {/each}
</p>

<style>
  .legend { margin: 0; display: flex; flex-wrap: wrap; gap: 6px 16px; font-size: 13px; color: var(--muted); }
  .it { display: inline-flex; align-items: center; gap: 6px; white-space: nowrap; cursor: default; }
  /* l'icona della legenda non sta su una locandina: la si rimette nel flusso del testo */
  .ic { position: relative; display: inline-block; width: 18px; height: 18px; }
  .ic :global(.badges) { right: 0; bottom: 0; }
  .short { display: none; }
  /* telefono: una riga sola con le scritte corte (la riga scorre di lato se non ci sta) */
  @media (max-width: 720px) {
    .legend { flex-wrap: nowrap; gap: 12px; }
    .full { display: none; }
    .short { display: inline; }
  }
</style>
