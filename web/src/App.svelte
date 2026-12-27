<script lang="ts">
  import AppHeader from './lib/components/AppHeader.svelte';
  import ConfirmDialog from './lib/components/ConfirmDialog.svelte';
  import SeriesDialog from './lib/components/SeriesDialog.svelte';
  import ConvertDialog from './lib/components/ConvertDialog.svelte';
  import Button from './lib/components/Button.svelte';
  import Profili from './screens/Profili.svelte';
  import NonTrovata from './screens/NonTrovata.svelte';
  import Preferenze from './screens/Preferenze.svelte';
  import Benvenuto from './screens/Benvenuto.svelte';
  import Registrazioni from './screens/Registrazioni.svelte';
  import Avvisi from './screens/Avvisi.svelte';
  import Spazio from './screens/Spazio.svelte';
  import ScheduleWarnDialog from './lib/components/ScheduleWarnDialog.svelte';
  import Impostazioni from './screens/Impostazioni.svelte';
  import Guida from './screens/Guida.svelte';
  import Stasera from './screens/Stasera.svelte';
  import Scheda from './screens/Scheda.svelte';
  import Libreria from './screens/Libreria.svelte';
  import Player from './screens/Player.svelte';
  import Cerca from './screens/Cerca.svelte';
  import Accesso from './screens/Accesso.svelte';
  import Avvertenze from './screens/Avvertenze.svelte';
  import { TERMS_VERSION } from './lib/terms';
  import Intro from './lib/components/Intro.svelte';
  import { introDue } from './lib/intro';
  // intro col jingle all'ingresso nell'app (dopo la scelta del profilo), una volta per scheda
  let intro = $state(introDue());
  import { api, ApiError, type Profile } from './lib/api/client';
  import { router } from './lib/router.svelte';
  import { session } from './lib/session.svelte';

  let profiles = $state<Profile[]>([]);
  let loading = $state(true);
  let error = $state('');
  // primo avvio: dopo il primo profilo, la procedura guidata (una volta sola per server)
  let setupDone = $state(true);
  // avvertenze: ogni profilo le accetta la prima volta che entra (27/12/2026, Antonio; prima una volta per server)
  const termsOk = $derived((session.profile?.termsAccepted ?? 0) >= TERMS_VERSION);
  function termsAccepted(p: Profile) {
    profiles = profiles.map((x) => (x.id === p.id ? p : x));
    session.profile = p;
  }

  // password del server (24/11/2026): senza accesso valido si mostra solo la schermata della password
  let needLogin = $state(false);
  if (typeof window !== 'undefined') window.addEventListener('dlf-auth', () => (needLogin = true));

  async function load() {
    error = '';
    try {
      const auth = await api.authStatus();
      needLogin = auth.passwordSet && !auth.loggedIn;
      if (needLogin) return;
      const [list, general, sources] = await Promise.all([api.profiles(), api.generalSettings(), api.sources()]);
      profiles = list;
      // un server già configurato prima di questa versione non rivede il primo avvio
      if (!general.setupDone && sources.length > 0) api.updateGeneralSettings({ setupDone: true }).catch(() => {});
      setupDone = general.setupDone || sources.length > 0;
      // il profilo ricordato su questo dispositivo, se c'è ancora
      const stored = profiles.find((p) => p.id === session.storedId);
      if (stored && !session.profile) session.profile = stored;
      else if (session.profile) session.profile = profiles.find((p) => p.id === session.profile?.id) ?? null;
    } catch (e) {
      error = e instanceof ApiError ? e.message : 'Errore imprevisto';
    } finally {
      loading = false;
    }
  }

  load();

  const titles: Record<string, string> = {
    stasera: 'La mia lista', cerca: 'Cerca', opera: 'Scheda', guida: 'Guida TV', libreria: 'Libreria', guarda: 'Player', registrazioni: 'Registrazioni', spazio: 'Spazio su disco', avvisi: 'I miei avvisi',
    preferenze: 'Preferenze', impostazioni: 'Impostazioni', profili: 'Chi guarda?', 'non-trovata': 'Pagina non trovata',
  };

  $effect(() => {
    document.title = (titles[router.route] ?? '') + ' · DoveLoFanno';
  });

  const showProfiles = $derived(router.route === 'profili' || !session.profile);
</script>

{#if needLogin}
  <Accesso ondone={() => { needLogin = false; loading = true; load(); }} />
{:else if loading}
  <p class="center" role="status">Un momento…</p>
{:else if error}
  <div class="center" role="alert">
    <p>{error}</p>
    <Button variant="primary" onclick={load}>Riprova</Button>
  </div>
{:else if showProfiles}
  <Profili {profiles} onchange={load} />
{:else if !termsOk && session.profile}
  {#key session.profile.id}<Avvertenze profile={session.profile} ondone={termsAccepted} />{/key}
{:else if !setupDone && !session.profile?.isChild}
  <Benvenuto ondone={() => (setupDone = true)} />
{:else if router.route === 'guarda'}
  <Player id={router.itemId} />
{:else}
  {#if intro}<Intro onclose={() => (intro = false)} />{/if}
  <AppHeader />
  <!-- cambiando profilo dal menu in alto si resta sulla stessa pagina, ricreata con i dati del profilo nuovo -->
  {#key session.profile?.id}
  <main>
    {#if router.route === 'stasera'}
      <Stasera />
    {:else if router.route === 'cerca'}
      {#key router.nav}<Cerca />{/key}
    {:else if router.route === 'opera'}
      <Scheda id={router.workId} />
    {:else if router.route === 'guida'}
      <Guida />
    {:else if router.route === 'libreria'}
      <Libreria />
    {:else if router.route === 'registrazioni'}
      <Registrazioni />
    {:else if router.route === 'spazio'}
      <Spazio />
    {:else if router.route === 'avvisi'}
      <Avvisi />
    {:else if router.route === 'preferenze'}
      <Preferenze />
    {:else if router.route === 'impostazioni'}
      <Impostazioni />
    {:else}
      <NonTrovata />
    {/if}
  </main>
  {/key}
{/if}

<!-- conferme delle azioni che cancellano o fermano qualcosa -->
<ConfirmDialog />
<!-- avvisi dopo aver programmato (limite, spazio su disco), da qualunque pagina -->
<ScheduleWarnDialog />
<!-- «Registra la serie»: solo questa puntata o tutte -->
<SeriesDialog />
<!-- «Converti...»: registrazioni e file in MP4 o MP3 -->
<ConvertDialog />

<style>
  /* sul telefono la barra delle pagine copre il fondo: si lascia il suo spazio */
  main { padding-bottom: var(--tabbar-h, 0px); }
  .center { min-height: 100vh; display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 16px; color: var(--text-2); }
</style>
