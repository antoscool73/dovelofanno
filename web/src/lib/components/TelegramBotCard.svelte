<script lang="ts">
  // Il bot Telegram di un profilo: collegamento con il token, link da aprire sul telefono, logo, scollegamento.
  // Sta in Impostazioni › Telegram, una scheda per profilo (10/12/2026, scelta di Antonio: il collegamento è
  // un'impostazione del server; in Preferenze › Notifiche restano solo le scelte del profilo).
  import Button from './Button.svelte';
  import NoticeDialog from './NoticeDialog.svelte';
  import { ask } from '../confirm.svelte';
  import { api, ApiError, type Profile, type ProfileTelegram } from '../api/client';
  import { services } from '../services.svelte';
  import ServiceBadges from './ServiceBadges.svelte';
  import qrcode from 'qrcode-generator';

  let { profile }: { profile: Profile } = $props();

  let tg = $state<ProfileTelegram | null>(null);
  let token = $state('');
  let busy = $state(false);
  let error = $state('');
  let message = $state('');

  async function load() {
    try { tg = await api.telegram(profile.id); }
    catch (e) { error = e instanceof ApiError ? e.message : 'Stato di Telegram non letto'; }
  }
  load();
  // mentre si aspetta il /start dal telefono si rilegge ogni 3 secondi: il collegamento compare da solo
  $effect(() => {
    if (!tg?.pending || !tg.link) return;
    const t = setInterval(async () => { await load(); if (tg?.linked) services.load(); }, 3000);
    return () => clearInterval(t);
  });

  // QR del link t.me (10/12/2026): la pagina si apre di solito sul PC, il bot va avviato dal telefono; si inquadra con
  // la fotocamera. Disegnato come un unico path SVG dai moduli della libreria, senza HTML iniettato.
  const qr = $derived.by(() => {
    if (!tg?.pending || !tg.link) return null;
    const q = qrcode(0, 'M');
    q.addData(tg.link);
    q.make();
    const n = q.getModuleCount();
    let d = '';
    for (let r = 0; r < n; r++) for (let c = 0; c < n; c++) if (q.isDark(r, c)) d += `M${c + 4} ${r + 4}h1v1h-1z`;
    return { size: n + 8, d };
  });

  async function act(fn: () => Promise<ProfileTelegram | void>, ok: string): Promise<boolean> {
    busy = true;
    error = '';
    try {
      const r = await fn();
      if (r) tg = r;
      await load();
      services.load();
      message = ok;
      return true;
    } catch (e) {
      error = e instanceof ApiError ? e.message : 'Operazione non riuscita';
      return false;
    } finally { busy = false; }
  }
</script>

{#if message}<NoticeDialog text={message} onclose={() => (message = '')} />{/if}
<form class="card" onsubmit={async (e) => { e.preventDefault(); const t = token.trim(); if (await act(() => api.linkTelegram(profile.id, t), '')) token = ''; }}>
  <div class="top">
    <h3>{profile.name}</h3>
    <ServiceBadges items={services.of(profile.id)} />
  </div>
  {#if !tg}
    {#if error}<p class="f-error" role="alert">{error}</p>{:else}<p class="tg">…</p>{/if}
  {:else}
    {#if tg.linked}
      <p class="tg on">● Collegato{tg.bot ? ` al bot @${tg.bot}` : ''}: qui arrivano le notifiche di {profile.name} e quelle della famiglia che sceglie in Preferenze › Notifiche.</p>
      <p class="f-muted">Sotto proposte e avvisi c'è il pulsante «🔴 Registra»: programma il prossimo passaggio a nome di {profile.name}, anche fuori casa.
        {#if tg.homeLinks}Il pulsante «Apri la scheda» apre <code>{tg.homeLinks}</code> e funziona con il telefono sul Wi-Fi di casa.{/if}</p>
    {:else if tg.pending && tg.link}
      <p class="tg wait">◐ Manca un passo: apri il bot sul telefono di {profile.name} e premi Avvia.</p>
      <div class="link">
        {#if qr}<svg class="qr" viewBox="0 0 {qr.size} {qr.size}" role="img" aria-label="Codice QR del link per @{tg.bot}" shape-rendering="crispEdges"><rect width={qr.size} height={qr.size} fill="#fff" /><path d={qr.d} fill="#000" /></svg>{/if}
        <div class="how">
          <p><strong>Inquadra il codice con la fotocamera del telefono</strong> e premi Avvia nella chat del bot che si apre. Se sei già sul telefono, usa il pulsante.</p>
          <p><a class="tglink" href={tg.link} target="_blank" rel="noopener">Apri @{tg.bot} in Telegram</a></p>
          <p class="f-muted">Oppure cerca @{tg.bot} in Telegram e scrivigli esattamente <code class="cmd">{tg.command}</code> (un semplice «/start» non basta). Il codice vale un'ora. Questa pagina si aggiorna da sola quando il bot risponde.</p>
        </div>
      </div>
    {:else}
      <p class="tg">○ Nessun bot</p>
      <p class="f-muted">Crea un bot con @BotFather in Telegram (comando <code>/newbot</code>), copia il token che ti dà e mettilo qui: DoveLoFanno darà un link per finire il collegamento dal telefono.</p>
    {/if}
    {#if tg.problem}<p class="f-error">{tg.problem}</p>{/if}
    {#if error}<p class="f-error" role="alert">{error}</p>{/if}
    <div class="f-row">
      {#if !tg.linked}
        <label class="f-field w2">Token del bot<input bind:value={token} autocomplete="off" placeholder="123456:ABC…" /></label>
        <Button variant="primary" type="submit" disabled={busy || !token.trim()}>{tg.pending ? 'Nuovo link' : 'Collega'}</Button>
      {/if}
      {#if tg.linked}<Button disabled={busy} onclick={async () => { if (await ask({ title: 'Mettere il logo sul bot?', text: `La foto del bot${tg?.bot ? ` @${tg.bot}` : ''} diventa il logo di DoveLoFanno, anche se ne era già stata messa una in BotFather.`, ok: 'Metti il logo' })) act(() => api.setBotPhoto(profile.id), 'Fatto: il bot ha il logo di DoveLoFanno.'); }}>Metti il logo sul bot</Button>{/if}
      {#if tg.linked || tg.pending}<span class="trash" title="Scollega il bot di {profile.name}"><Button label="Scollega il bot di {profile.name}" disabled={busy} onclick={async () => { if (await ask({ title: `Scollegare il bot di ${profile.name}?`, text: `Le notifiche di ${profile.name} non arriveranno più su Telegram; per ricollegarlo servirà di nuovo il token del bot.`, ok: 'Scollega' })) act(() => api.unlinkTelegram(profile.id), `Bot di ${profile.name} scollegato.`); }}><svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M3 6h18M8 6V4a1 1 0 0 1 1-1h6a1 1 0 0 1 1 1v2M19 6l-1 14a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2L5 6M10 11v6M14 11v6" /></svg></Button></span>{/if}
    </div>
  {/if}
</form>

<style>
  .card { display: flex; flex-direction: column; gap: 12px; background: var(--surface); border: 1px solid var(--line); border-radius: var(--radius-l); padding: 18px 20px; }
  .top { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; }
  h3 { font-size: 17px; margin: 0; }
  p { margin: 0; }
  .tg { color: var(--muted); }
  .tg.on { color: var(--green-text); }
  .tg.wait { color: var(--orange-text); font-weight: 600; }
  .tglink { display: inline-flex; align-items: center; min-height: 40px; padding: 0 16px; border-radius: 20px; background: var(--text); color: var(--bg); font-weight: 600; text-decoration: none; }
  .tglink:hover { background: var(--text-2); }
  .w2 { flex: 1 1 280px; }
  .link { display: flex; gap: 20px; align-items: flex-start; flex-wrap: wrap; }
  .qr { flex: 0 0 180px; width: 180px; height: 180px; border-radius: 8px; }
  .how { flex: 1 1 280px; display: flex; flex-direction: column; gap: 12px; }
  code { font-size: 13px; overflow-wrap: anywhere; }
  code.cmd { font-size: 15px; font-weight: 600; color: var(--text); user-select: all; }
  .trash { display: contents; }
  .trash :global(.btn) { padding-inline: 10px; color: var(--muted); }
  .trash :global(.btn:hover:not(:disabled)) { color: var(--orange-text); border-color: var(--orange); }
</style>
