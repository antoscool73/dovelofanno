import type { Snippet } from 'svelte';

/**
 * Comandi di una pagina nella riga di «Indietro», sotto la barra in alto (Antonio, 01/12/2026: «tutto su una riga
 * on top»): La mia lista ci mette Nascondi visti, Apri/Chiudi tutte e la legenda delle icone, Cerca la legenda.
 * La pagina lo imposta in un $effect e lo toglie quando si chiude; la riga resta ferma con l'intestazione.
 */
class HeaderExtra {
  snippet = $state<Snippet | null>(null);

  /** Da chiamare dentro un $effect della pagina: restituisce la funzione che lo toglie. */
  use(s: Snippet): () => void {
    this.snippet = s;
    return () => { if (this.snippet === s) this.snippet = null; };
  }
}

export const headerExtra = new HeaderExtra();
