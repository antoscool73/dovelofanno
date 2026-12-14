// Notifiche di sistema (fuori dal browser) accese o spente su questo dispositivo (14/12/2026, richiesta di Antonio).
// Il permesso del browser una pagina non lo può togliere: questo interruttore, in Preferenze › Notifiche, fa sì che la
// campanella non le mostri pur avendo il permesso. Accese di partenza, come prima.
const KEY = 'dlf.notifiche.sistema';

export function sysNotifyOn(): boolean {
  try { return localStorage.getItem(KEY) !== 'off'; } catch { return true; }
}
export function setSysNotifyOn(v: boolean): void {
  try { if (v) localStorage.removeItem(KEY); else localStorage.setItem(KEY, 'off'); } catch { /* solo per questa visita */ }
}
