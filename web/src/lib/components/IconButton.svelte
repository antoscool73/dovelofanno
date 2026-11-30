<script lang="ts">
  // Pulsante tondo con un'icona (30/11/2026, Antonio: «icone al posto delle scritte, stile Prime o Netflix, size uguali»).
  // Tutti uguali: tondo scuro velato con il bordo chiaro; acceso = pieno chiaro con l'icona scura (come gli altri pulsanti a
  // stato). La scritta compare in un fumetto al passaggio del mouse o con il tasto Tab; sui telefoni, dove il mouse non c'è,
  // una parola corta (caption) sta sotto il tondo. Grandezze: l = 48 px (Scheda, alto come Registra e Guarda), m = 34 px (righe, come l'occhio del «Visto»).
  import type { Snippet } from 'svelte';

  let {
    label,
    caption = undefined,
    on = false,
    tone = 'light',
    disabled = false,
    busy = false,
    href = undefined,
    external = false,
    size = 'l',
    tipAlign = 'center',
    onclick = undefined,
    children,
  }: {
    /** fumetto e nome per i lettori di schermo */
    label: string;
    /** parola sotto il tondo sui telefoni (solo grandezza l) */
    caption?: string;
    on?: boolean;
    /** colore da acceso: chiaro (predefinito) o verde (il «Visto», come l'occhio nelle righe) */
    tone?: 'light' | 'green';
    disabled?: boolean;
    busy?: boolean;
    href?: string;
    external?: boolean;
    size?: 'm' | 'l';
    /** fumetto centrato o allineato a destra (pulsante sul bordo destro: il fumetto non esce dallo schermo) */
    tipAlign?: 'center' | 'end';
    onclick?: (e: MouseEvent) => void;
    children: Snippet;
  } = $props();
</script>

<span class="ib {size}" class:end={tipAlign === 'end'}>
  {#if href}
    <a class="round" class:on class:green={tone === 'green'} {href} aria-label={label} {onclick} target={external ? '_blank' : undefined} rel={external ? 'noopener noreferrer' : undefined}>{@render children()}</a>
  {:else}
    <button type="button" class="round" class:on class:green={tone === 'green'} disabled={disabled || busy} class:busy aria-pressed={on} aria-label={label} {onclick}>{@render children()}</button>
  {/if}
  <span class="tip" aria-hidden="true">{label}</span>
  {#if caption && size === 'l'}<span class="cap" aria-hidden="true">{caption}</span>{/if}
</span>

<style>
  .ib { position: relative; display: inline-flex; flex-direction: column; align-items: center; gap: 6px; flex: 0 0 auto; }
  .round {
    display: inline-flex; align-items: center; justify-content: center; padding: 0; border-radius: 50%;
    border: 2px solid rgba(242, 244, 247, 0.55); background: rgba(13, 16, 21, 0.55); color: var(--text);
    cursor: pointer; text-decoration: none; transition: border-color 0.12s, background-color 0.12s, transform 0.12s;
  }
  .l .round { width: 48px; height: 48px; }
  .m .round { width: 34px; height: 34px; border-width: 1.5px; }
  .m .round :global(svg) { width: 18px; height: 18px; }
  .round:hover { border-color: var(--text); background: rgba(242, 244, 247, 0.16); color: var(--text); }
  .round:active { transform: scale(0.94); }
  .round.on { background: var(--text); border-color: var(--text); color: var(--bg); }
  .round.on:hover { background: #fff; }
  .round.on.green { background: var(--green); border-color: var(--green); color: var(--bg); }
  .round.on.green:hover { background: #4fd98f; }
  .round:disabled { cursor: default; }
  .round:disabled:not(.on) { opacity: 0.45; }
  .round.busy { cursor: progress; opacity: 0.7; }

  /* fumetto sopra il tondo: compare con il mouse o con Tab, mai sui telefoni */
  .tip {
    position: absolute; bottom: calc(100% + 8px); left: 50%; transform: translate(-50%, 4px);
    padding: 6px 10px; border-radius: 8px; background: var(--text); color: var(--bg);
    font-size: 13px; font-weight: 600; line-height: 1.3; width: max-content; max-width: 260px; white-space: pre-line; text-align: center;
    opacity: 0; visibility: hidden; pointer-events: none; z-index: 30;
    transition: opacity 0.12s, transform 0.12s, visibility 0.12s;
    box-shadow: 0 6px 20px rgba(0, 0, 0, 0.45);
  }
  .tip::after { content: ''; position: absolute; top: 100%; left: 50%; margin-left: -5px; border: 5px solid transparent; border-top-color: var(--text); }
  .end .tip { left: auto; right: 0; transform: translate(0, 4px); }
  .end .tip::after { left: auto; right: 12px; }
  @media (hover: hover) {
    .ib:hover .tip { opacity: 1; visibility: visible; transform: translate(-50%, 0); transition-delay: 0.25s; }
    .ib.end:hover .tip { transform: none; }
  }
  .ib:has(.round:focus-visible) .tip { opacity: 1; visibility: visible; transform: translate(-50%, 0); }
  .ib.end:has(.round:focus-visible) .tip { transform: none; }

  /* parola sotto il tondo: solo dove non c'è il mouse */
  .cap { display: none; max-width: 72px; font-size: 12px; line-height: 1.2; color: var(--text-2); text-align: center; }
  @media (hover: none) {
    .cap { display: block; }
    .tip { display: none; }
  }
</style>
