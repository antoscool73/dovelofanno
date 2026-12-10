import { api, type ScheduledRecording, type SpaceStatus } from './api/client';

/**
 * Spazio su disco (10/12/2026, richiesta di Antonio): il triangolo giallo nella barra in alto quando restano meno di
 * LowSpaceGB liberi o le registrazioni in programma non ci stanno. Si chiede al server ogni minuto, finché c'è
 * un'intestazione che lo mostra; dopo una programmazione o una cancellazione si rilegge subito con refresh().
 */
class Space {
  status = $state<SpaceStatus | null>(null);
  #users = 0;
  #timer: ReturnType<typeof setInterval> | null = null;

  async refresh(): Promise<void> {
    try { this.status = await api.space(); } catch { /* resta com'era */ }
  }

  /** Da chiamare in un $effect: restituisce la funzione che smette. */
  watch(): () => void {
    if (this.#users++ === 0) {
      this.refresh();
      this.#timer = setInterval(() => this.refresh(), 60_000);
    }
    return () => {
      if (--this.#users === 0 && this.#timer) { clearInterval(this.#timer); this.#timer = null; }
    };
  }
}

export const space = new Space();

/** Testo del triangolo: quanto resta o quando finisce lo spazio. */
export function spaceTitle(s: SpaceStatus): string {
  const free = s.freeGb != null ? `${s.freeGb.toLocaleString('it-IT', { maximumFractionDigits: 1 })} GB liberi` : '';
  if (s.runsOutAt) {
    const t = new Date(s.runsOutAt).toLocaleString('it-IT', { weekday: 'short', hour: '2-digit', minute: '2-digit' });
    return `Le registrazioni in programma non ci stanno: lo spazio finisce ${t}${s.runsOutTitle ? ` durante «${s.runsOutTitle}»` : ''} (${free})`;
  }
  return `Disco quasi pieno: ${free}, circa ${s.hoursLeft.toLocaleString('it-IT', { maximumFractionDigits: 1 })} ore di registrazione`;
}

/**
 * Avvisi dopo aver programmato (limite di registrazioni, spazio su disco) in un popup con «Libera spazio» (10/12/2026),
 * da qualunque pagina: prima erano righe in cima alla pagina, o non comparivano affatto (La mia lista).
 */
class ScheduleWarn {
  shown = $state<{ title: string; warnings: string[]; space: string } | null>(null);

  /** Mostra il popup se ci sono avvisi; rilegge comunque lo spazio. */
  show(r: ScheduledRecording, title = 'Registrazione programmata'): void {
    space.refresh();
    if (r.warnings.length > 0) this.shown = { title, warnings: r.warnings, space: r.space ?? 'ok' };
  }

  close(): void { this.shown = null; }
}

export const scheduleWarn = new ScheduleWarn();
