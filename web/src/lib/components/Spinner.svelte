<script lang="ts">
  // Cerchio che gira mentre si aspetta. È solo un segno: il testo accanto («Cerco…») dice cosa succede.
  let { size = 20 }: { size?: number } = $props();
</script>

<span class="spinner" style:width="{size}px" style:height="{size}px" style:border-width="{size > 24 ? 4 : 3}px" aria-hidden="true"></span>

<style>
  .spinner { flex: none; display: inline-block; box-sizing: border-box; border-radius: 50%; border: 3px solid var(--line-btn); border-top-color: var(--green); animation: spin 0.9s linear infinite; }
  @keyframes spin { to { transform: rotate(360deg); } }
  /* chi ha chiesto meno movimento: respira invece di girare */
  @media (prefers-reduced-motion: reduce) { .spinner { animation: breathe 2s ease-in-out infinite; } }
  @keyframes breathe { 50% { opacity: 0.4; } }
</style>
