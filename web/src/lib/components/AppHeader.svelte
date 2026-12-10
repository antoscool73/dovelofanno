<script lang="ts">
  import Logo from './Logo.svelte';
  import ProfileMenu from './ProfileMenu.svelte';
  import NotificationBell from './NotificationBell.svelte';
  import { router, navigate, type Route } from '../router.svelte';
  import { session } from '../session.svelte';
  import AboutDialog from './AboutDialog.svelte';
  import { headerExtra } from '../headerExtra.svelte';
  import { recActive } from '../recActive.svelte';
  import ServiceBadges from './ServiceBadges.svelte';
  import { services } from '../services.svelte';
  import { space, spaceTitle } from '../space.svelte';
  import WarnTriangle from './WarnTriangle.svelte';

  // pallino rosso accanto a «Registrazioni» quando una registrazione è in corso (01/12/2026)
  $effect(() => (session.profile ? recActive.watch() : undefined));
  // triangolo giallo dello spazio su disco (10/12/2026): solo per gli adulti, che possono cancellare le registrazioni
  const adult = $derived(!!session.profile && !session.profile.isChild);
  $effect(() => (adult ? space.watch() : undefined));

  let about = $state(false);

  // badge dei servizi del profilo (10/12/2026): si rilegge quando cambia il profilo
  $effect(() => { if (session.profile?.id != null) services.load(); });
  const mine = $derived(services.of(session.profile?.id));

  const items: { route: Route; path: string; label: string }[] = [
    { route: 'stasera', path: '/', label: 'La mia lista' },
    { route: 'guida', path: '/guida', label: 'Guida tv' },
    { route: 'libreria', path: '/libreria', label: 'Libreria' },
    { route: 'registrazioni', path: '/registrazioni', label: 'Registrazioni' },
    // I miei avvisi: pagina propria dopo Registrazioni (24/11/2026, Antonio; prima in Preferenze)
    { route: 'avvisi', path: '/avvisi', label: 'I miei avvisi' },
    { route: 'preferenze', path: '/preferenze', label: 'Preferenze' },
  ];

  // barra in basso sul telefono: cinque voci, con la lente al centro (Cerca non è nella barra in alto del telefono)
  const tabs: { route: Route; path: string; label: string }[] = [
    { route: 'stasera', path: '/', label: 'La mia lista' },
    { route: 'guida', path: '/guida', label: 'Guida tv' },
    { route: 'cerca', path: '/cerca', label: 'Cerca' },
    { route: 'registrazioni', path: '/registrazioni', label: 'Registrazioni' },
    { route: 'libreria', path: '/libreria', label: 'Libreria' },
  ];

  // l'altezza dell'intestazione cambia con la larghezza (le voci vanno a capo): la si pubblica in --header-h, così
  // le barre fisse delle pagine (Cerca) si fermano esattamente sotto
  function measure(node: HTMLElement) {
    // altezza vera arrotondata per eccesso: offsetHeight arrotonda e con lo zoom di Windows (125%) lasciava una fessura
    // di un pixel tra l'intestazione e le barre fisse, da cui si vedevano le locandine (24/11/2026)
    const set = () => document.documentElement.style.setProperty('--header-h', Math.ceil(node.getBoundingClientRect().height) + 'px');
    set();
    const ro = new ResizeObserver(set);
    ro.observe(node);
    window.addEventListener('resize', set);
    return { destroy: () => { ro.disconnect(); window.removeEventListener('resize', set); } };
  }
</script>

<header use:measure>
  <div class="bar">
    <!-- il profilo tutto a sinistra, a larghezza fissa, e il logo tutto a destra (Antonio, 26/11/2026) -->
    {#if session.profile}<ProfileMenu />{/if}
    <nav aria-label="Principale">
      {#each items as it (it.route)}
        {#if it.route === 'stasera'}
          <a href={it.path} onclick={navigate} class="house" aria-label={it.label} title={it.label} aria-current={router.route === it.route ? 'page' : undefined}>
            <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M3 10.5L12 3l9 7.5" /><path d="M5 9v11h5v-6h4v6h5V9" /></svg>
          </a>
        {:else}
          <a href={it.path} onclick={navigate} aria-current={router.route === it.route ? 'page' : undefined}>{it.label}{#if it.route === 'registrazioni' && recActive.on}<span class="recdot" role="img" aria-label="(registrazione in corso)" title="Registrazione in corso"></span>{/if}</a>
        {/if}
      {/each}
    </nav>
    <!-- la lente dopo «Preferenze», senza riquadro (Antonio, 23/11/2026): cerca qualunque film o serie -->
    <a href="/cerca" onclick={navigate} class="icon search" aria-label="Cerca un film o una serie" title="Cerca" aria-current={router.route === 'cerca' ? 'page' : undefined}>
      <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" aria-hidden="true"><circle cx="11" cy="11" r="7" /><path d="M20 20l-4-4" /></svg>
    </a>
    <div class="spacer"></div>
    <!-- Impostazioni: un piccolo ingranaggio al posto della scritta (Antonio, 20/11/2026) -->
    <a href="/impostazioni" onclick={navigate} class="icon settings" aria-label="Impostazioni" title="Impostazioni" aria-current={router.route === 'impostazioni' ? 'page' : undefined}>
      <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><circle cx="12" cy="12" r="3" /><path d="M19.4 15a1.65 1.65 0 0 0 .33 1.82l.06.06a2 2 0 1 1-2.83 2.83l-.06-.06a1.65 1.65 0 0 0-1.82-.33 1.65 1.65 0 0 0-1 1.51V21a2 2 0 0 1-4 0v-.09A1.65 1.65 0 0 0 9 19.4a1.65 1.65 0 0 0-1.82.33l-.06.06a2 2 0 1 1-2.83-2.83l.06-.06a1.65 1.65 0 0 0 .33-1.82 1.65 1.65 0 0 0-1.51-1H3a2 2 0 0 1 0-4h.09A1.65 1.65 0 0 0 4.6 9a1.65 1.65 0 0 0-.33-1.82l-.06-.06a2 2 0 1 1 2.83-2.83l.06.06a1.65 1.65 0 0 0 1.82.33H9a1.65 1.65 0 0 0 1-1.51V3a2 2 0 0 1 4 0v.09a1.65 1.65 0 0 0 1 1.51 1.65 1.65 0 0 0 1.82-.33l.06-.06a2 2 0 1 1 2.83 2.83l-.06.06a1.65 1.65 0 0 0-.33 1.82V9a1.65 1.65 0 0 0 1.51 1H21a2 2 0 0 1 0 4h-.09a1.65 1.65 0 0 0-1.51 1z" /></svg>
    </a>
    <!-- Telegram del profilo: un aeroplanino con il pallino verde (o arancione se c'è da fare), apre Preferenze › Notifiche -->
    {#if session.profile && mine.length > 0}<a href="/impostazioni#notifiche" onclick={navigate} class="icon svc"><ServiceBadges items={mine} compact /></a>{/if}
    {#if adult && space.status?.alert}
      <a href="/spazio" onclick={navigate} class="icon warn" aria-label={spaceTitle(space.status)} title={spaceTitle(space.status)} aria-current={router.route === 'spazio' ? 'page' : undefined}><WarnTriangle size={22} /></a>
    {/if}
    {#if session.profile}<NotificationBell />{/if}
    <!-- il logo apre «Informazioni su DoveLoFanno»; a La mia lista si va con la casa (Antonio, 24/11/2026) -->
    <button type="button" class="home" onclick={() => (about = true)} aria-label="Informazioni su DoveLoFanno" title="Informazioni"><Logo size={26} /></button>
  </div>
  <!-- «Indietro» sempre fisso sotto la barra, in tutte le pagine (Antonio, 26/11/2026): fa parte dell'intestazione, così
       le barre fisse delle pagine (Cerca, Libreria, La mia lista) si fermano sotto da sole con --header-h. Compare solo
       se c'è una pagina dell'app a cui tornare -->
  {#if router.depth > 0 || headerExtra.snippet}
    <!-- nella stessa riga, a destra di «Indietro», i comandi della pagina (legenda, Nascondi visti…: 01/12/2026) -->
    <div class="backrow">
      {#if router.depth > 0}
        <button type="button" class="back" onclick={() => router.back()}>
          <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M15 18l-6-6 6-6" /></svg>
          Indietro
        </button>
      {/if}
      {#if headerExtra.snippet}<div class="extra">{@render headerExtra.snippet()}</div>{/if}
    </div>
  {/if}
</header>
<!-- telefono (04/12/2026): le pagine principali in una barra fissa in basso, come JustWatch, Netflix e Prime Video; in alto
     restano profilo, campanella, ingranaggio e logo. I miei avvisi e Preferenze sono nel menu del profilo -->
<nav class="tabs" aria-label="Principale">
  {#each tabs as t (t.route)}
    <a href={t.path} onclick={navigate} aria-current={router.route === t.route ? 'page' : undefined}>
      <span class="tic">
        {#if t.route === 'stasera'}<svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M3 10.5L12 3l9 7.5" /><path d="M5 9v11h5v-6h4v6h5V9" /></svg>
        {:else if t.route === 'guida'}<svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><rect x="3" y="6" width="18" height="13" rx="2" /><path d="M8 2l4 4 4-4" /></svg>
        {:else if t.route === 'cerca'}<svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" aria-hidden="true"><circle cx="11" cy="11" r="7" /><path d="M20 20l-4-4" /></svg>
        {:else if t.route === 'registrazioni'}<svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true"><circle cx="12" cy="12" r="9" /><circle cx="12" cy="12" r="4" fill="currentColor" /></svg>
        {:else}<svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><rect x="3" y="4" width="18" height="16" rx="2" /><path d="M7 4v16M17 4v16M3 9h4M3 15h4M17 9h4M17 15h4" /></svg>{/if}
        {#if t.route === 'registrazioni' && recActive.on}<span class="recdot" role="img" aria-label="(registrazione in corso)"></span>{/if}
      </span>
      <span class="tlabel">{t.label}</span>
    </a>
  {/each}
</nav>
{#if about}<AboutDialog onclose={() => (about = false)} />{/if}

<style>
  /* barra fissa in alto e sottile (feedback di Antonio, 18/11): resta visibile scorrendo */
  header { position: sticky; top: 0; z-index: 40; border-bottom: 1px solid var(--line); background: var(--bg); }
  .bar { display: flex; flex-wrap: wrap; align-items: center; gap: 6px 16px; padding: 6px var(--gutter); }
  .backrow { display: flex; flex-wrap: wrap; align-items: center; gap: 6px 20px; min-height: 36px; padding: 0 var(--gutter) 8px; }
  .extra { flex: 1 1 auto; min-width: 0; }
  .back {
    display: inline-flex; align-items: center; gap: 6px; min-height: 34px; padding: 0 14px 0 8px; border-radius: 18px;
    border: 1px solid var(--line-btn); background: none; color: var(--text); font: inherit; font-size: 14px; font-weight: 600; cursor: pointer;
  }
  .back:hover { background: var(--card); border-color: var(--text-2); }
  .back:focus-visible { box-shadow: var(--focus); outline: none; }
  .home { display: flex; padding: 4px 0 4px 6px; border: 0; border-radius: var(--radius-s); background: none; color: inherit; cursor: pointer; }
  .home:focus-visible { box-shadow: var(--focus); outline: none; }
  .bar > nav a.house { display: flex; align-items: center; padding: 7px 10px; }
  .bar > nav { display: flex; flex-wrap: nowrap; gap: 2px; }
  .bar > nav a {
    padding: 7px 12px; border-radius: var(--radius-s); color: var(--muted);
    text-decoration: none; font-weight: 500; font-size: 14px; white-space: nowrap;
  }
  .bar > nav a:hover { color: var(--text); background: var(--card); }
  .bar > nav a[aria-current='page'] { background: var(--raised); color: var(--text); font-weight: 600; }
  /* pallino rosso di registrazione in corso: in alto a destra della scritta, non sposta le altre voci */
  .bar > nav a { position: relative; }
  .recdot { position: absolute; top: 5px; right: 2px; width: 8px; height: 8px; border-radius: 50%; background: var(--rec, #ff5a5f);
    box-shadow: 0 0 0 2px var(--bg); animation: recpulse 1.6s ease-in-out infinite; }
  @keyframes recpulse { 50% { opacity: 0.45; } }
  @media (prefers-reduced-motion: reduce) { .recdot { animation: none; } }
  .spacer { flex: 1 1 0; }
  /* lente e ingranaggio: solo l'icona, senza riquadro; lo sfondo compare al passaggio e sulla pagina aperta */
  .icon {
    display: flex; align-items: center; justify-content: center; width: 40px; height: 40px; border-radius: var(--radius-s);
    color: var(--text-2);
  }
  .icon:hover { color: var(--text); background: var(--card); }
  .icon[aria-current='page'] { color: var(--text); background: var(--raised); }
  /* la lente a colori invertiti, come i pulsanti accesi (23/11/2026, Antonio: «più visibile») */
  .icon.search { color: var(--bg); background: var(--text); border-radius: 999px; }
  .icon.search:hover { color: var(--bg); background: var(--text-2); }
  .icon.search[aria-current='page'] { color: var(--bg); background: var(--text); box-shadow: 0 0 0 2px var(--bg), 0 0 0 4px var(--blue); }
  .icon.svc :global(.badge) { color: inherit; }
  .tabs { display: none; }
  /* telefono stretto con il triangolo dello spazio: il logo resta senza scritta, altrimenti la barra esce dallo schermo */
  @media (max-width: 440px) { .bar:has(.icon.warn) .home :global(.word) { display: none; } }
  @media (max-width: 720px) {
    /* telefono: una sola riga in alto (profilo … campanella, ingranaggio, logo), le pagine nella barra in basso */
    .bar { flex-wrap: nowrap; gap: 4px; padding: 4px 12px 4px 8px; min-height: 52px; }
    .bar > nav, .icon.search { display: none; }
    .icon { width: 44px; height: 44px; }
    .home { padding-left: 4px; }
    /* la riga di «Indietro» e dei comandi della pagina resta una: i comandi scorrono di lato invece di andare a capo */
    .backrow { flex-wrap: nowrap; gap: 12px; min-height: 0; padding: 0 0 6px 12px; }
    .back { flex: 0 0 auto; }
    .extra { overflow-x: auto; scrollbar-width: none; padding-right: 12px; }
    .extra::-webkit-scrollbar { display: none; }

    .tabs {
      position: fixed; left: 0; right: 0; bottom: 0; z-index: 45; display: flex;
      height: var(--tabbar-h); padding: 0 4px env(safe-area-inset-bottom);
      background: rgba(13, 16, 21, 0.96); border-top: 1px solid var(--line);
      backdrop-filter: blur(12px); -webkit-backdrop-filter: blur(12px);
    }
    .tabs a {
      flex: 1 1 0; min-width: 0; display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 2px;
      color: var(--muted); text-decoration: none; font-size: 11px; font-weight: 500; -webkit-tap-highlight-color: transparent;
    }
    .tabs a[aria-current='page'] { color: var(--text); font-weight: 700; }
    /* la voce aperta: una pastiglia chiara dietro l'icona (come le app Android), non il rosso che è della registrazione */
    .tic { position: relative; display: flex; align-items: center; justify-content: center; width: 56px; height: 30px; border-radius: 15px; transition: background 0.15s; }
    .tabs a[aria-current='page'] .tic { background: var(--raised); }
    .tabs .recdot { top: 3px; right: 12px; }
    .tlabel { max-width: 100%; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
  }
</style>
