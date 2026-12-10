<script lang="ts">
  // Triangolo giallo con il punto esclamativo (10/12/2026, Antonio): avviso di spazio su disco.
  let { size = 20 }: { size?: number } = $props();
</script>

<svg width={size} height={size} viewBox="0 0 24 24" aria-hidden="true">
  <path d="M12 2.6L1.6 20.6a1 1 0 0 0 .87 1.5h19.06a1 1 0 0 0 .87-1.5L12 2.6z" fill="#f5c542" stroke="#c99a12" stroke-width="1" stroke-linejoin="round" />
  <rect x="11" y="8.6" width="2" height="7" rx="1" fill="#1b1f27" />
  <circle cx="12" cy="18.4" r="1.2" fill="#1b1f27" />
</svg>
