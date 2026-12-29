// Condividere una scheda (29/12/2026, richiesta di Antonio): un messaggio con quello che serve a chi lo riceve e il link
// alla pagina TMDB del titolo, che si apre anche fuori casa e dà l'anteprima con locandina e trama. L'indirizzo del
// server di casa da fuori non funziona, e un servizio nostro in rete non c'è. Nel messaggio non va niente di personale:
// né l'indirizzo di casa, né gli abbonamenti del profilo, né i file, né il visto o il voto dato.
import type { WorkDetail } from './api/client';
import { minutes, time, vote } from './format';
import { payPlatform } from './pay';
import { platforms } from './platforms.svelte';

/** Pagina TMDB del titolo in italiano; '' se il titolo non è su TMDB. */
export function tmdbUrl(w: Pick<WorkDetail, 'tmdbId' | 'tmdbKind'>): string {
  return w.tmdbId && (w.tmdbKind === 'movie' || w.tmdbKind === 'tv') ? `https://www.themoviedb.org/${w.tmdbKind}/${w.tmdbId}?language=it-IT` : '';
}

const MAX_NAMES = 4;
function names(w: WorkDetail, kinds: string[]): string {
  const all = platforms.sort([...new Set(w.availability.filter((a) => kinds.includes(a.kind)).map((a) => a.platform))]);
  const short = [...new Set(all.map((n) => platforms.of(n).short.replace(/ (basic |standard )?with ads$/i, '')))];
  return short.slice(0, MAX_NAMES).join(', ') + (short.length > MAX_NAMES ? ' e altri' : '');
}

/** Il messaggio, una riga per informazione; il link in fondo. year, genre e runtime sono quelli che mostra la Scheda. */
export function shareText(w: WorkDetail, facts: { year: number; genre: string; runtime: number | null }): string {
  const sub = names(w, ['subscription']), free = names(w, ['free']), pay = names(w, ['rent', 'buy']);
  // il primo passaggio in chiaro, con la data scritta per intero: «Stasera» letto domani sarebbe sbagliato
  const tv = w.airings.find((a) => !payPlatform(a));
  const tvDay = tv ? new Date(tv.start).toLocaleDateString('it-IT', { weekday: 'long', day: 'numeric', month: 'long' }) : '';
  return [
    `${w.title}${facts.year ? ` (${facts.year})` : ''}${w.rating != null ? ` · ★ ${vote(w.rating)} ${w.ratingSource}` : ''}`,
    [facts.genre, facts.runtime ? minutes(facts.runtime) : ''].filter(Boolean).join(' · '),
    tv ? `In TV: ${tv.channelName || tv.guideChannelName}, ${tvDay} alle ${time(tv.start)}` : '',
    free ? `Gratis: ${free}` : '',
    sub ? `In abbonamento: ${sub}` : '',
    pay ? `A noleggio o in vendita: ${pay}` : '',
    tmdbUrl(w),
  ].filter(Boolean).join('\n');
}

const enc = encodeURIComponent;
export const whatsappUrl = (text: string) => `https://wa.me/?text=${enc(text)}`;
export const mailUrl = (title: string, text: string) => `mailto:?subject=${enc(title)}&body=${enc(text.replace(/\r?\n/g, '\r\n'))}`;
/** Telegram vuole il link a parte (lo mette in cima, con l'anteprima): si toglie dal testo per non averlo due volte. */
export const telegramUrl = (link: string, text: string) => `https://t.me/share/url?url=${enc(link)}&text=${enc(text.split(link).join('').trim())}`;

/**
 * Copia il testo. Il server di casa è in http, dove i browser non danno navigator.clipboard: si seleziona allora il
 * riquadro del messaggio e si usa il comando di copia di prima. false se il browser rifiuta anche quello.
 */
export async function copyText(text: string, box: HTMLTextAreaElement | undefined): Promise<boolean> {
  try {
    if (navigator.clipboard && window.isSecureContext) { await navigator.clipboard.writeText(text); return true; }
  } catch { /* permesso negato: si prova nell'altro modo */ }
  if (!box) return false;
  box.focus({ preventScroll: true });
  box.select();
  box.setSelectionRange(0, box.value.length);
  try { return document.execCommand('copy'); } catch { return false; }
}
