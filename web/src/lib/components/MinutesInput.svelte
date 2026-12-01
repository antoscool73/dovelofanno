<script lang="ts">
  // Campo dei minuti con le freccine su e giù accanto, per fare tutto col mouse (Antonio, 01/12/2026).
  // Un clic = 1 minuto; tenendo premuto la freccia i minuti scorrono da soli, sempre più veloci. Anche le frecce
  // della tastiera cambiano il valore. Il valore resta una stringa, come nei campi di prima (le pagine lo controllano).
  let { value = $bindable(''), min = 0, max = 120, required = false, label = 'Minuti' }:
    { value?: string; min?: number; max?: number; required?: boolean; label?: string } = $props();

  function step(d: number) {
    const n = Number(value.trim());
    const cur = Number.isFinite(n) && value.trim() !== '' ? Math.round(n) : min;
    value = String(Math.min(max, Math.max(min, cur + d)));
  }

  let timer: ReturnType<typeof setTimeout> | null = null;
  function stop() { if (timer) { clearTimeout(timer); timer = null; } }
  function press(e: PointerEvent, d: number) {
    if (e.button !== 0) return;
    e.preventDefault();
    stop();
    step(d);
    let delay = 380;
    const again = () => { step(d); delay = Math.max(40, delay * 0.8); timer = setTimeout(again, delay); };
    timer = setTimeout(again, delay);
  }
  function keys(e: KeyboardEvent) {
    if (e.key === 'ArrowUp') { e.preventDefault(); step(1); }
    else if (e.key === 'ArrowDown') { e.preventDefault(); step(-1); }
  }
  $effect(() => stop);
</script>

<span class="box">
  <input inputmode="numeric" maxlength="3" bind:value {required} onkeydown={keys} />
  <span class="arrows">
    <!-- tabindex -1: con la tastiera bastano le frecce dentro il campo -->
    <button type="button" tabindex="-1" aria-label="{label}: uno in più" title="+1"
      onpointerdown={(e) => press(e, 1)} onpointerup={stop} onpointerleave={stop} onpointercancel={stop}>
      <svg width="12" height="12" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="3" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M6 15l6-6 6 6" /></svg>
    </button>
    <button type="button" tabindex="-1" aria-label="{label}: uno in meno" title="−1"
      onpointerdown={(e) => press(e, -1)} onpointerup={stop} onpointerleave={stop} onpointercancel={stop}>
      <svg width="12" height="12" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="3" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M6 9l6 6 6-6" /></svg>
    </button>
  </span>
</span>

<style>
  .box {
    display: inline-flex; align-items: stretch; width: 110px; min-height: 44px; box-sizing: border-box;
    border: 1px solid var(--line-strong); border-radius: var(--radius-s); background: var(--bg); overflow: hidden;
  }
  .box:focus-within { box-shadow: var(--focus); }
  input {
    flex: 1 1 0; min-width: 0; padding: 0 0 0 12px; border: 0; background: none; color: var(--text); font: inherit; outline: none;
  }
  .arrows { display: flex; flex-direction: column; border-left: 1px solid var(--line); }
  .arrows button {
    flex: 1 1 0; width: 30px; display: flex; align-items: center; justify-content: center; padding: 0; border: 0;
    background: none; color: var(--text-2); cursor: pointer; touch-action: manipulation; user-select: none;
  }
  .arrows button + button { border-top: 1px solid var(--line); }
  .arrows button:hover { color: var(--text); background: var(--card); }
  .arrows button:active { background: var(--raised); }
</style>
