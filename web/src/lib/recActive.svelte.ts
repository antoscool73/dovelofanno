import { api } from './api/client';

/**
 * C'è almeno una registrazione in corso? Per il pallino rosso accanto a «Registrazioni» nella barra in alto (Antonio,
 * 01/12/2026). Si chiede al server ogni 20 secondi, finché c'è un'intestazione che lo mostra; la pagina Registrazioni,
 * che le legge già più spesso, lo aggiorna anche lei con set().
 */
class RecActive {
  on = $state(false);
  #users = 0;
  #timer: ReturnType<typeof setInterval> | null = null;

  set(states: string[]): void {
    this.on = states.some((s) => s === 'recording' || s === 'merging');
  }

  async #load(): Promise<void> {
    try { this.set((await api.recordings()).map((r) => r.state)); } catch { /* resta com'era */ }
  }

  /** Da chiamare in un $effect: restituisce la funzione che smette. */
  watch(): () => void {
    if (this.#users++ === 0) {
      this.#load();
      this.#timer = setInterval(() => this.#load(), 20_000);
    }
    return () => {
      if (--this.#users === 0 && this.#timer) { clearInterval(this.#timer); this.#timer = null; }
    };
  }
}

export const recActive = new RecActive();
