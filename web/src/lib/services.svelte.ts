// Servizi collegati ai profili (10/12/2026, richiesta di Antonio: Telegram visibile nella scelta del profilo e con un
// badge nella barra in alto). Per ora c'è solo il bot Telegram di ogni profilo; l'elenco si rilegge quando la scelta
// del profilo si apre, quando cambia il profilo e dopo un collegamento o uno scollegamento.
import { api, type ProfileService } from './api/client';

class Services {
  byProfile = $state<Record<number, ProfileService[]>>({});

  async load(): Promise<void> {
    try {
      const all = await api.profileServices();
      this.byProfile = Object.fromEntries(all.map((p) => [p.profileId, p.services]));
    } catch {
      /* senza elenco niente badge: non è un errore da mostrare */
    }
  }

  of(profileId: number | undefined): ProfileService[] {
    return profileId == null ? [] : (this.byProfile[profileId] ?? []);
  }
}

export const services = new Services();
