<script lang="ts" module>
  export type ActionIconName = 'trailer' | 'plus' | 'check' | 'bell' | 'bell-on' | 'ban' | 'share';
</script>

<script lang="ts">
  // Icone dei pulsanti d'azione (30/11/2026, Antonio: icone al posto delle scritte, stile Prime Video / Netflix).
  // Tratto 2 px arrotondato; il «più» e la spunta in grassetto. Disegnate qui, nessuna libreria esterna.
  let { name, size = 22 }: { name: ActionIconName; size?: number } = $props();
</script>

<svg width={size} height={size} viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
  {#if name === 'trailer'}
    <!-- ciak: tavoletta con la stecca aperta -->
    <path d="M3.5 10.5h17v8a2 2 0 0 1-2 2h-13a2 2 0 0 1-2-2z" />
    <path d="M3.5 10.5 2.9 8a1.5 1.5 0 0 1 1.1-1.8l13.2-3.1a1.5 1.5 0 0 1 1.8 1.1l.5 2.2z" />
    <path d="m7.6 5.3 2.6 3.4M12.6 4.1l2.6 3.4" />
  {:else if name === 'plus'}
    <path d="M12 4.5v15M4.5 12h15" stroke-width="3" />
  {:else if name === 'check'}
    <path d="m4.5 12.5 5 5 10-10.5" stroke-width="3" />
  {:else if name === 'bell'}
    <path d="M6 16.5V11a6 6 0 0 1 12 0v5.5l1.5 1.5h-15z" />
    <path d="M10 21h4" />
  {:else if name === 'bell-on'}
    <path d="M6 16.5V11a6 6 0 0 1 12 0v5.5l1.5 1.5h-15z" fill="currentColor" />
    <path d="M10 21h4" />
  {:else if name === 'ban'}
    <circle cx="12" cy="12" r="8.5" />
    <path d="m6 6 12 12" />
  {:else if name === 'share'}
    <!-- tre punti collegati -->
    <circle cx="18" cy="5.5" r="2.7" /><circle cx="6" cy="12" r="2.7" /><circle cx="18" cy="18.5" r="2.7" />
    <path d="m8.4 10.7 7.2-3.9M8.4 13.3l7.2 3.9" />
  {/if}
</svg>
