// Le sei foto del bot Telegram (23/12/2026, Antonio): il logo, l'icona del profilo e quattro disegni. Sono testo SVG
// scritto qui, senza angoli arrotondati e con il soggetto al centro, perché Telegram ritaglia la foto a cerchio.
// Il server non sa disegnare: il JPG da mandare a Telegram si fa qui, nel browser.
import type { Profile } from './api/client';
import { profileIcon } from './profileIcons';

export type BotPhoto = { id: string; label: string; svg: string };

const NAVY = '#1B2440', WHITE = '#F2F4F7', GREEN = '#34C77B', BLUE = '#6E9BFF', ORANGE = '#F5A25D', YELLOW = '#FFC94D';
const wrap = (bg: string, inner: string) =>
  `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64" width="640" height="640"><rect width="64" height="64" fill="${bg}"/>${inner}</svg>`;

const logo = wrap(NAVY, `<g transform="translate(32 33) scale(.72) translate(-32 -33)" stroke-linecap="round" stroke-linejoin="round"><path d="M20 21a12 12 0 1 1 18 10.4C35 33.4 32 35.5 32 39" fill="none" stroke="${WHITE}" stroke-width="9"/><path d="M25 45v15l14-7.5z" fill="${GREEN}" stroke="${GREEN}" stroke-width="3"/></g>`);

const televisore = wrap('#21407F', `<g stroke-linecap="round" stroke-linejoin="round"><path d="M24 11l8 9 8-9" fill="none" stroke="${WHITE}" stroke-width="3"/><path d="M22 47l-3 5M42 47l3 5" stroke="${WHITE}" stroke-width="3.4"/><rect x="13" y="20" width="38" height="27" rx="6" fill="${WHITE}"/><rect x="17.5" y="24.5" width="29" height="18" rx="3" fill="${NAVY}"/><path d="M29 28.7v9.6l8-4.8z" fill="${GREEN}" stroke="${GREEN}" stroke-width="1.6"/></g>`);

const ciak = wrap('#1C6B52', `<g stroke-linejoin="round"><rect x="14" y="29" width="36" height="21" rx="3" fill="${WHITE}"/><g transform="rotate(-13 15 27)"><rect x="14" y="19" width="36" height="8" rx="2" fill="${WHITE}"/><path d="M19 19h6l-4 8h-6zM31 19h6l-4 8h-6zM43 19h6l-4 8h-6z" fill="${NAVY}"/></g><path d="M28.5 34v11l9-5.5z" fill="${GREEN}" stroke="${GREEN}" stroke-width="1.6"/></g>`);

const popcorn = wrap('#7A3B2E', `<g fill="#FFE9B0" stroke="${YELLOW}" stroke-width="1.2"><circle cx="22" cy="25" r="5.5"/><circle cx="42" cy="25" r="5.5"/><circle cx="27" cy="18.5" r="5.5"/><circle cx="37" cy="18.5" r="5.5"/><circle cx="32" cy="24" r="6"/></g><path d="M17 27h30l-4.2 25H21.2z" fill="${WHITE}"/><path d="M23 27h6l.6 25h-4.4zM35 27h6l-2.2 25h-4.4z" fill="${ORANGE}"/>`);

const campanella = wrap('#4B3A8C', `<g stroke-linecap="round" stroke-linejoin="round"><path d="M20 41V30a12 12 0 0 1 24 0v11l4 4H16z" fill="${YELLOW}" stroke="${YELLOW}" stroke-width="2"/><path d="M32 14v3" stroke="${YELLOW}" stroke-width="4"/><path d="M27.5 49.5a4.6 4.6 0 0 0 9 0z" fill="${WHITE}" stroke="${WHITE}" stroke-width="1.5"/><path d="M12.5 27a19 19 0 0 1 5-9M51.5 27a19 19 0 0 0-5-9" fill="none" stroke="${BLUE}" stroke-width="2.6"/></g>`);

const esc = (s: string) => s.replace(/[&<>"]/g, (c) => `&#${c.charCodeAt(0)};`);

/** L'icona del profilo (o l'iniziale) sul suo colore, come nel riquadro «Chi guarda?». */
function profilo(p: Profile): string {
  const color = /^#[0-9a-f]{3,8}$/i.test(p.avatar) ? p.avatar : BLUE;
  const icon = profileIcon(p.icon);
  const inner = icon
    ? `<g transform="translate(15.2 15.2) scale(1.4)" fill="none" stroke="#0d1015" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">${icon.svg}</g>`
    : `<text x="32" y="42" text-anchor="middle" font-family="system-ui, sans-serif" font-weight="700" font-size="29" fill="#0d1015">${esc(([...p.name.trim()][0] ?? '?').toUpperCase())}</text>`;
  return wrap(color, inner);
}

export const botPhotos = (p: Profile): BotPhoto[] => [
  { id: 'logo', label: 'Logo di DoveLoFanno', svg: logo },
  { id: 'profilo', label: `Icona di ${p.name}`, svg: profilo(p) },
  { id: 'televisore', label: 'Televisore', svg: televisore },
  { id: 'ciak', label: 'Ciak', svg: ciak },
  { id: 'popcorn', label: 'Popcorn', svg: popcorn },
  { id: 'campanella', label: 'Campanella', svg: campanella },
];

export const svgUrl = (svg: string) => `data:image/svg+xml;charset=utf-8,${encodeURIComponent(svg)}`;

/** Il disegno come JPG 640×640 in base64, il formato che vuole Telegram. */
export async function toJpeg(svg: string): Promise<string> {
  const img = new Image();
  img.src = svgUrl(svg);
  await img.decode();
  const canvas = document.createElement('canvas');
  canvas.width = canvas.height = 640;
  const g = canvas.getContext('2d');
  if (!g) throw new Error('il browser non disegna l\'immagine');
  g.drawImage(img, 0, 0, 640, 640);
  return canvas.toDataURL('image/jpeg', 0.92).split(',')[1] ?? '';
}
