<script lang="ts">
  // Icona di un tipo di notifica in Preferenze › Notifiche (10/12/2026, Antonio: «più intuitive»): un disco colorato con
  // il simbolo del tipo. Rosso = registrazione (come il pallino di Registra), arancione = problema, giallo = spazio su disco.
  let { kind, size = 34 }: { kind: string; size?: number } = $props();

  const tone: Record<string, string> = {
    recording: 'rec', recording_problem: 'orange', series: 'blue', alert: 'blue', proposals: 'green', library: 'green', disk: 'yellow', system: 'grey',
  };
</script>

<span class="ic {tone[kind] ?? 'grey'}" style:width="{size}px" style:height="{size}px" aria-hidden="true">
  <svg width={size * 0.56} height={size * 0.56} viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
    {#if kind === 'recording'}
      <!-- registrazione finita: il pallino di Registra con la spunta -->
      <circle cx="12" cy="12" r="9" /><path d="M8 12.5l2.7 2.7L16.5 9.5" />
    {:else if kind === 'recording_problem'}
      <!-- incompleta o non riuscita: cerchio con il punto esclamativo -->
      <circle cx="12" cy="12" r="9" /><path d="M12 7v6" /><circle cx="12" cy="16.6" r="0.6" fill="currentColor" />
    {:else if kind === 'series'}
      <!-- serie: schermi uno dietro l'altro -->
      <rect x="3" y="8" width="14" height="11" rx="2" /><path d="M7 5h12a2 2 0 0 1 2 2v9" />
    {:else if kind === 'alert'}
      <!-- i tuoi avvisi: la campanella -->
      <path d="M18 16V11a6 6 0 1 0-12 0v5l-2 2h16l-2-2z" /><path d="M10 20a2 2 0 0 0 4 0" />
    {:else if kind === 'proposals'}
      <!-- proposte: la stella del voto -->
      <path d="M12 3.5l2.6 5.3 5.8.8-4.2 4.1 1 5.8L12 16.8l-5.2 2.7 1-5.8-4.2-4.1 5.8-.8z" />
    {:else if kind === 'library'}
      <!-- pronti da guardare: il triangolo Play -->
      <circle cx="12" cy="12" r="9" /><path d="M10 8.5l5.5 3.5-5.5 3.5z" fill="currentColor" />
    {:else if kind === 'disk'}
      <!-- spazio su disco: il disco con la spia -->
      <rect x="3" y="5" width="18" height="14" rx="2" /><path d="M3 13h18" /><circle cx="17" cy="16" r="0.9" fill="currentColor" />
    {:else}
      <!-- aggiornamenti: freccia che scarica -->
      <path d="M12 4v11" /><path d="M7.5 10.5L12 15l4.5-4.5" /><path d="M5 20h14" />
    {/if}
  </svg>
</span>

<style>
  .ic { display: inline-flex; flex: 0 0 auto; align-items: center; justify-content: center; border-radius: 50%; }
  .rec { background: var(--rec-soft); color: var(--rec); }
  .orange { background: var(--orange-soft); color: var(--orange-text); }
  .blue { background: var(--blue-soft); color: var(--blue); }
  .green { background: var(--green-soft); color: var(--green-text); }
  .yellow { background: rgba(245, 197, 66, 0.18); color: #e8b525; }
  .grey { background: var(--raised); color: var(--text-2); }
</style>
