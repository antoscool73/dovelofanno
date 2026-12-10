<script lang="ts">
  // Servizi collegati a un profilo (10/12/2026): per ora il bot Telegram. Un aeroplanino di carta con «Telegram» (il nome
  // del bot è nel fumetto); verde se va, arancione se il collegamento è da finire o c'è un problema (il fumetto dice quale).
  import type { ProfileService } from '../api/client';

  let { items, compact = false }: { items: ProfileService[]; compact?: boolean } = $props();

  const stateLabel: Record<string, string> = { ok: 'collegato', pending: 'collegamento da finire', problem: 'da controllare' };
  const names: Record<string, string> = { telegram: 'Telegram' };
</script>

{#if items.length > 0}
  <span class="badges">
    {#each items as s (s.kind)}
      <span class="badge {s.state}" class:compact title="{names[s.kind] ?? s.kind} {s.label}: {stateLabel[s.state] ?? s.state}. {s.detail}"
        role="img" aria-label="{names[s.kind] ?? s.kind} {s.label}, {stateLabel[s.state] ?? s.state}">
        <svg width={compact ? 18 : 14} height={compact ? 18 : 14} viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round" stroke-linecap="round" aria-hidden="true"><path d="M21.5 3.5L2.5 11l7 2.5L19 6l-7.5 8.5v6l3.5-4.5 4 3z" /></svg>
        {#if !compact}<span class="label">{names[s.kind] ?? s.kind}</span>{/if}
        <span class="dot" aria-hidden="true"></span>
      </span>
    {/each}
  </span>
{/if}

<style>
  .badges { display: inline-flex; gap: 6px; flex-wrap: wrap; justify-content: center; }
  .badge {
    position: relative; display: inline-flex; align-items: center; gap: 5px; max-width: 170px; padding: 3px 9px 3px 7px;
    border-radius: 999px; border: 1px solid var(--line-btn); background: var(--card); color: var(--text-2); font-size: 12px; font-weight: 600;
  }
  .badge.compact { padding: 0; border: 0; background: none; width: 40px; height: 40px; justify-content: center; }
  .label { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
  .dot { width: 7px; height: 7px; border-radius: 50%; background: var(--green, #34c77b); flex: 0 0 auto; }
  .compact .dot { position: absolute; top: 8px; right: 7px; box-shadow: 0 0 0 2px var(--bg); }
  .pending .dot, .problem .dot { background: var(--orange, #f5a25d); }
</style>
