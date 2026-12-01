<script lang="ts">
  // Anteprima live muta: un fotogramma del canale preso dal server ogni pochi secondi, solo mentre la pagina è visibile.
  // Il fotogramma nuovo si carica a parte e sostituisce il vecchio solo se arriva: niente immagini rotte.
  import { api } from '../api/client';

  let { channelId, label = '' }: { channelId: number; label?: string } = $props();

  let src = $state('');
  let phase = $state<'wait' | 'ok' | 'fail'>('wait');

  $effect(() => {
    const ch = channelId;
    src = '';
    phase = 'wait';
    let alive = true;
    const next = (done: () => void) => {
      if (document.visibilityState !== 'visible') { done(); return; }
      const url = api.previewUrl(ch);
      const img = new Image();
      // dopo un errore si riprova più piano (ogni 5 s), per non bussare di continuo a un canale che non risponde
      img.onload = () => { if (alive) { src = url; phase = 'ok'; } done(); };
      img.onerror = () => { if (alive && phase !== 'ok') phase = 'fail'; setTimeout(done, 5000); };
      img.src = url;
    };
    // un fotogramma al secondo (01/12/2026, prima ogni 6 s): il server tiene ffmpeg collegato e dà l'ultimo; una
    // richiesta nuova parte solo quando la precedente è arrivata, così una rete lenta non accumula richieste
    let loading = false;
    const tick = () => {
      if (loading) return;
      loading = true;
      next(() => (loading = false));
    };
    tick();
    const t = setInterval(tick, 1000);
    return () => { alive = false; clearInterval(t); };
  });
</script>

<figure class="live">
  {#if src}<img {src} alt={label ? `Anteprima di ${label}` : 'Anteprima del canale'} />{/if}
  {#if phase === 'wait'}<span class="note">Anteprima in arrivo…</span>{/if}
  {#if phase === 'fail'}<span class="note">Anteprima non disponibile: il canale non risponde o la playlist è occupata.</span>{/if}
  {#if phase === 'ok'}<span class="tag">● LIVE · muto</span>{/if}
</figure>

<style>
  .live { position: relative; margin: 0; aspect-ratio: 16 / 9; border-radius: var(--radius); background: #0a0c10; overflow: hidden; display: flex; align-items: center; justify-content: center; }
  img { position: absolute; inset: 0; width: 100%; height: 100%; object-fit: cover; }
  .note { position: absolute; padding: 12px; text-align: center; font-size: 14px; color: var(--muted); }
  .tag { position: absolute; top: 8px; left: 8px; background: rgba(13, 16, 21, 0.8); color: var(--rec-text); font-size: 12px; font-weight: 700; border-radius: 6px; padding: 2px 8px; }
</style>
