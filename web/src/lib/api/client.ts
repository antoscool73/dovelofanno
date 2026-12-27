// Client dell'API v1. I tipi vengono da schema.d.ts, generato da docs/api/openapi-v1.json (npm run gen:api):
// se l'API cambia, la CI fallisce finché i tipi non sono rigenerati, così interfaccia e server restano allineati.
import type { components } from './schema';
import { session } from '../session.svelte';

type S = components['schemas'];
export type Health = S['Health'];
export type Profile = S['ProfileRow'];
export type NewProfile = S['NewProfile'];
export type ProfilePatch = S['ProfilePatch'];
export type Source = S['SourceRow'];
export type SourcePatch = S['SourcePatch'];
export type Channel = S['ChannelRow'];
export type Stream = S['StreamRow'];
// recordFrom e recordTo (orari con i margini) sono calcolati dal server e arrivano sempre, ma OpenAPI li segna facoltativi
export type Recording = S['RecordingRow'] & { recordFrom: string; recordTo: string };
export type RecordingDetail = Omit<S['RecordingDetail'], 'recording'> & { recording: Recording };
export type NewRecording = S['NewRecording'];
export type ScheduledRecording = S['ScheduledRecording'];
export type SeriesRule = S['SeriesRule'];
export type SeriesCheck = S['SeriesCheck'];
export type SeriesEpisode = S['SeriesEpisode'];
export type SeriesPreview = S['SeriesPreview'];
export type ConversionRow = S['ConversionRow'];
export type HomeSections = S['HomeSections'];
export type ImportResult = S['ImportResult'];
export type BackupInfo = S['BackupInfo'];
export type RatingSettings = S['RatingSettings'];
export type GuideProgramme = S['GuideProgramme'];
export type GuideStatus = S['GuideStatus'];
export type TonightItem = S['TonightItem'];
export type WorkDetail = S['WorkDetail'];
export type RatingSettingsPatch = S['RatingSettingsPatch'];
export type UpdateStatus = S['UpdateStatus'];
export type LibraryEntry = S['LibraryEntry'];
export type LibraryFile = S['LibraryFile'];
export type LibraryItem = S['LibraryItemDetail'];
export type BrowserCopy = S['BrowserCopy'];
export type CopiesDetail = S['CopiesDetail'];
export type CopyPlan = S['CopyPlan'];
export type LibraryStatus = S['LibraryStatus'];
export type LibraryFolder = S['LibraryFolderRow'];
export type ListSummary = S['ListSummary'];
export type ListDetail = S['ListDetail'];
export type ListEntry = S['ListEntry'];
export type MatchCandidate = S['MatchCandidate'];
export type MatchBody = S['MatchBody'];
export type PreferenceRow = S['PreferenceRow'];
export type PreferenceBody = S['PreferenceBody'];
export type Proposal = S['Proposal'];
export type IgnoredWork = S['IgnoredWork'];
export type AlertRow = S['AlertRow'];
export type AlertBody = S['AlertBody'];
export type AlertKind = 'tv' | 'subscription' | 'rent_buy';
export type NotificationRow = S['NotificationRow'];
export type NotificationList = S['NotificationList'];
export type ProfileSubscriptions = S['ProfileSubscriptions'];
export type FamilySubscriptions = S['FamilySubscriptions'];
export type Platform = S['Platform'];
export type SearchHit = S['SearchHit'];
export type SearchResult = S['SearchResult'];
export type FromTmdbBody = S['FromTmdbBody'];
export type SearchOptions = S['SearchOptions'];
export type ForYouResult = S['ForYouResult'];
export type ForYouItem = S['ForYouItem'];
export type TasteSummary = S['TasteSummary'];
export type TasteFeatureView = S['TasteFeatureView'];
export type TasteSignalView = S['TasteSignalView'];
export type StarterFilm = S['StarterFilm'];
/** Scorecard di «Scelti per te» (08/12/2026): vista nascosta, fuori dal contratto v1, quindi tipi scritti qui. */
export type ScoreContribution = { feature: string; group: string; label: string; profileWeight: number; idf: number; typeWeight: number; value: number };
export type ScoreRow = {
  workId: number; title: string; year: number; kind: string; rating: number | null; when: string;
  status: 'picked' | 'explore' | 'below' | 'muted' | 'negative' | 'beyond'; position: number; match: number;
  raw: number; taste: number; quality: number; recommendedBy: string; mutedBy: string; reason: string; contributions: ScoreContribution[];
};
export type Scorecard = { coldStart: boolean; liked: number; loved: number; pool: number; candidates: number; counts: Partial<Record<ScoreRow['status'], number>>; profile: ScoreContribution[]; rows: ScoreRow[] };
/**
 * Filtri della ricerca avanzata: tutti facoltativi (vuoto o 0 = filtro spento). genres: uno qualsiasi; hideSeen e
 * hideHome tolgono i titoli già visti e quelli in casa. È anche la ricerca salvata di una lista dinamica (SavedQuery).
 */
export type SearchQuery = {
  q: string; kind: 'all' | 'film' | 'series' | 'documentary'; genres: number[]; yearFrom: number; yearTo: number;
  country: string; minRating: number; avail: ('tv' | 'paytv' | 'mine' | 'paid' | 'home')[]; hideSeen: boolean; hideHome: boolean;
  /** servizi di streaming (uno qualsiasi), 27/11/2026: i link delle colonne di «Il top per la serata» */
  services: string[]; limit?: number;
};
export type SavedQuery = S['SavedQuery'];
export const EMPTY_QUERY: SearchQuery = { q: '', kind: 'all', genres: [], yearFrom: 0, yearTo: 0, country: '', minRating: 0, avail: [], hideSeen: false, hideHome: false, services: [] };
const AVAILS = ['tv', 'paytv', 'mine', 'paid', 'home'] as const;
/** Ricerca salvata di una lista dinamica → filtri della pagina Cerca. */
export function fromSaved(q: SavedQuery | null | undefined): SearchQuery {
  if (!q) return { ...EMPTY_QUERY, genres: [], avail: [], services: [] };
  const kind = q.kind === 'film' || q.kind === 'series' || q.kind === 'documentary' ? q.kind : 'all';
  return {
    q: q.q ?? '', kind, genres: [...(q.genres ?? [])], yearFrom: q.yearFrom ?? 0, yearTo: q.yearTo ?? 0, country: q.country ?? '',
    minRating: q.minRating ?? 0, avail: (q.avail ?? []).filter((a): a is SearchQuery['avail'][number] => (AVAILS as readonly string[]).includes(a)),
    hideSeen: !!q.hideSeen, hideHome: !!q.hideHome, services: [...(q.services ?? [])],
  };
}
/** Filtri della pagina Cerca → ricerca da salvare in una lista dinamica. */
export function toSaved(f: SearchQuery): SavedQuery {
  return {
    q: f.q.trim(), kind: f.kind, genres: [...f.genres], yearFrom: f.yearFrom, yearTo: f.yearTo, country: f.country,
    minRating: f.minRating, avail: [...f.avail], hideSeen: f.hideSeen, hideHome: f.hideHome, services: [...f.services],
  };
}
export type GeneralSettings = S['GeneralSettings'];
export type SpaceStatus = S['SpaceStatus'];
export type SpaceDetail = S['SpaceDetail'];
export type SpaceRecording = S['SpaceRecording'];
export type GeneralSettingsPatch = S['GeneralSettingsPatch'];
export type ProfileTelegram = S['ProfileTelegram'];
export type ProfileServices = S['ProfileServices'];
export type ProfileService = S['ProfileService'];
/** Un tipo di notifica e dove arriva per il profilo (26/11/2026): web = campanella, telegram = bot del profilo. */
export type NotifyPref = S['NotifyPref'];
export type AuthStatus = S['AuthStatus'];
/** Plex e Jellyfin avvisati a fine registrazione (10/12/2026). */
export type MediaServersStatus = S['MediaServersStatus'];
export type MediaServerLibrary = S['MediaServerLibrary'];
export type MediaServerLink = S['MediaServerLink'];
export type MediaServerLinkState = S['MediaServerLinkState'];
export type GenreCount = S['GenreCount'];
/** Registro delle azioni fatte sul server (02/12/2026). */
export type AuditRow = S['AuditRow'];
export type AuditPage = S['AuditPage'];
export type LibrarySection = 'all' | 'films' | 'series' | 'documentaries' | 'programmes' | 'recordings' | 'unmatched' | 'watched';
export type LibrarySort = 'added' | 'title' | 'rating' | 'stars';

/** Errore dell'API con il messaggio del server (campo "error"), già in italiano. */
export class ApiError extends Error {
  constructor(public status: number, message: string) {
    super(message);
  }
}

async function call<T>(method: string, path: string, body?: unknown): Promise<T> {
  let res: Response;
  const headers: Record<string, string> = body === undefined ? { Accept: 'application/json' } : { Accept: 'application/json', 'Content-Type': 'application/json' };
  // il profilo attivo sul dispositivo: per il registro delle azioni del server (02/12/2026)
  if (session.profile) headers['X-DLF-Profile'] = String(session.profile.id);
  try {
    res = await fetch('/api/v1' + path, {
      method,
      headers,
      body: body === undefined ? undefined : JSON.stringify(body),
    });
  } catch {
    throw new ApiError(0, 'Il server di casa non risponde: è acceso?');
  }
  if (res.status === 204 || res.status === 202) return undefined as T;
  const text = await res.text();
  const data: unknown = text ? JSON.parse(text) : undefined;
  // password del server (24/11/2026): senza accesso l'app mostra la schermata della password
  if (res.status === 401 && !path.startsWith('/auth/') && typeof window !== 'undefined') window.dispatchEvent(new Event('dlf-auth'));
  if (!res.ok) {
    const msg = typeof data === 'object' && data !== null && 'error' in data ? String((data as { error: unknown }).error) : `errore ${res.status}`;
    throw new ApiError(res.status, msg);
  }
  return data as T;
}

export const api = {
  health: () => call<Health>('GET', '/health'),

  // accesso al server (24/11/2026)
  authStatus: () => call<AuthStatus>('GET', '/auth/status'),
  login: (password: string) => call<void>('POST', '/auth/login', { password }),
  logout: () => call<void>('POST', '/auth/logout'),
  setPassword: (current: string | null, password: string) => call<void>('PUT', '/auth/password', { current, password }),
  removePassword: (password: string) => call<void>('POST', '/auth/password/remove', { password }),

  profiles: () => call<Profile[]>('GET', '/profiles'),
  createProfile: (p: NewProfile) => call<Profile>('POST', '/profiles', p),
  updateProfile: (id: number, p: ProfilePatch) => call<Profile>('PATCH', `/profiles/${id}`, p),
  deleteProfile: (id: number) => call<void>('DELETE', `/profiles/${id}`),
  unlockProfile: (id: number, pin: string | null) => call<void>('POST', `/profiles/${id}/unlock`, { pin }),
  acceptTerms: (id: number, version: number) => call<Profile>('POST', `/profiles/${id}/terms`, { version }),
  tonight: (profileId: number) => call<TonightItem[]>('GET', `/profiles/${profileId}/tonight`),
  addTonight: (profileId: number, workId: number) => call<void>('POST', `/profiles/${profileId}/tonight`, { workId }),
  removeTonight: (profileId: number, workId: number) => call<void>('DELETE', `/profiles/${profileId}/tonight/${workId}`),
  setStars: (profileId: number, workId: number, stars: number | null) => call<void>('PUT', `/profiles/${profileId}/works/${workId}/stars`, { stars }),
  work: (id: number, profileId?: number) => call<WorkDetail>('GET', `/works/${id}` + (profileId ? `?profileId=${profileId}` : '')),
  watchedIds: (profileId: number) => call<number[]>('GET', `/profiles/${profileId}/watched`),
  watched: (profileId: number, workId: number) => call<void>('POST', `/profiles/${profileId}/watched`, { workId }),
  unwatched: (profileId: number, workId: number) => call<void>('DELETE', `/profiles/${profileId}/watched/${workId}`),

  sources: () => call<Source[]>('GET', '/sources'),
  addSource: (name: string, url: string) => call<ImportResult>('POST', '/sources', { name, url }),
  updateSource: (id: number, p: SourcePatch) => call<Source>('PATCH', `/sources/${id}`, p),
  deleteSource: (id: number) => call<void>('DELETE', `/sources/${id}`),
  refreshSource: (id: number) => call<ImportResult>('POST', `/sources/${id}/refresh`),
  checkSource: (id: number) => call<void>('POST', `/sources/${id}/check`),
  channels: () => call<Channel[]>('GET', '/channels'),
  setChannelsGuide: (ids: number[], show: 'auto' | 'show' | 'hide') => call<{ changed: number }>('PUT', '/channels/guide', { ids, show }),
  streams: (channelId: number) => call<Stream[]>('GET', `/channels/${channelId}/streams`),
  allStreams: () => call<Stream[]>('GET', '/streams'),

  guide: (q: { from: Date; to: Date; channelId?: number; text?: string; group?: string; sub?: string; minRating?: number; onlyRecordable?: boolean; max?: number }) => {
    const p = new URLSearchParams({ from: q.from.toISOString(), to: q.to.toISOString() });
    if (q.channelId) p.set('channelId', String(q.channelId));
    if (q.text) p.set('text', q.text);
    if (q.group) p.set('group', q.group);
    if (q.sub) p.set('sub', q.sub);
    if (q.minRating) p.set('minRating', String(q.minRating));
    if (q.onlyRecordable) p.set('onlyRecordable', 'true');
    if (q.max) p.set('max', String(q.max));
    return call<GuideProgramme[]>('GET', '/guide?' + p.toString());
  },
  guideProgramme: (id: number) => call<GuideProgramme>('GET', `/guide/programmes/${id}`),
  guideStatus: () => call<GuideStatus>('GET', '/guide/status'),
  refreshGuide: () => call<void>('POST', '/guide/refresh'),

  ratingSettings: () => call<RatingSettings>('GET', '/settings/ratings'),
  updateRatingSettings: (p: RatingSettingsPatch) => call<RatingSettings>('PUT', '/settings/ratings', p),

  updates: () => call<UpdateStatus>('GET', '/settings/updates'),
  setUpdateCheck: (enabled: boolean) => call<UpdateStatus>('PUT', '/settings/updates', { enabled }),
  checkUpdates: () => call<UpdateStatus>('POST', '/settings/updates/check'),

  library: (section: LibrarySection, profileId?: number, sort: LibrarySort = 'added', text = '') => {
    const p = new URLSearchParams({ section, sort });
    if (profileId) p.set('profileId', String(profileId));
    if (text) p.set('text', text);
    return call<LibraryEntry[]>('GET', '/library?' + p.toString());
  },
  libraryStatus: () => call<LibraryStatus>('GET', '/library/status'),
  scanLibrary: () => call<void>('POST', '/library/scan'),
  addFolder: (path: string, kind: string) => call<LibraryFolder>('POST', '/library/folders', { path, kind }),
  updateFolder: (id: number, p: { kind?: string | null; enabled?: boolean | null }) => call<LibraryFolder>('PATCH', `/library/folders/${id}`, { kind: p.kind ?? null, enabled: p.enabled ?? null }),
  deleteFolder: (id: number) => call<void>('DELETE', `/library/folders/${id}`),
  libraryItem: (id: number, profileId?: number) => call<LibraryItem>('GET', `/library/items/${id}` + (profileId ? `?profileId=${profileId}` : '')),
  copies: () => call<CopiesDetail>('GET', '/library/copies'),
  setCopiesFolder: (path: string) => call<CopiesDetail>('PUT', '/library/copies/folder', { path }),
  deleteCopy: (id: number) => call<void>('DELETE', `/library/items/${id}/copy`),
  copyPlan: (id: number) => call<CopyPlan>('GET', `/library/items/${id}/prepare`),
  prepareItem: (id: number, profileId?: number) => call<void>('POST', `/library/items/${id}/prepare` + (profileId ? `?profileId=${profileId}` : '')),
  matchItem: (id: number, body: MatchBody) => call<LibraryItem>('PUT', `/library/items/${id}/match`, body),
  removeItem: (id: number, deleteFile: boolean) => call<void>('DELETE', `/library/items/${id}?deleteFile=${deleteFile}`),
  searchMatch: (q: string, kind: 'movie' | 'tv', year?: number) => {
    const p = new URLSearchParams({ q, kind });
    if (year) p.set('year', String(year));
    return call<MatchCandidate[]>('GET', '/library/match?' + p.toString());
  },
  /** version: cambia quando il file viene sostituito (taglio), così il browser non riusa pezzi di quello vecchio. */
  streamUrl: (id: number, version = 0) => `/api/v1/library/items/${id}/stream` + (version ? `?v=${version}` : ''),
  subtitleUrl: (id: number, track: string) => `/api/v1/library/items/${id}/subtitles/${track}`,
  saveProgress: (profileId: number, itemId: number, positionS: number, durationS: number, keepalive = false) =>
    fetch(`/api/v1/profiles/${profileId}/items/${itemId}/progress`, {
      method: 'PUT', keepalive, headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
      body: JSON.stringify({ positionS: Math.floor(positionS), durationS: Math.floor(durationS) }),
    }).then((r) => (r.ok ? (r.json() as Promise<{ watched: boolean }>) : { watched: false })).catch(() => ({ watched: false })),
  itemWatched: (profileId: number, itemId: number) => call<void>('POST', `/profiles/${profileId}/items/${itemId}/watched`),
  continueWatching: (profileId: number) => call<LibraryItem[]>('GET', `/profiles/${profileId}/continue`),
  /** Toglie un file da Continua a guardare: dislike conta nei gusti, later riparte dall'inizio, seen è già visto (08/12/2026). */
  dismissContinue: (profileId: number, itemId: number, reason: 'dislike' | 'later' | 'seen') =>
    call<void>('POST', `/profiles/${profileId}/continue/${itemId}/dismiss`, { reason }),

  // profilo dei gusti (08/12/2026)
  forYou: (profileId: number, max = 36) => call<ForYouResult>('GET', `/profiles/${profileId}/for-you?max=${max}`),
  taste: (profileId: number) => call<TasteSummary>('GET', `/profiles/${profileId}/taste`),
  scorecard: (profileId: number) => call<Scorecard>('GET', `/profiles/${profileId}/for-you/scorecard`),
  setTasteMute: (profileId: number, feature: string, muted: boolean) => call<void>('PUT', `/profiles/${profileId}/taste/mute`, { feature, muted }),
  tasteStarter: (profileId: number) => call<StarterFilm[]>('GET', `/profiles/${profileId}/taste/starter`),
  setTasteLikes: (profileId: number, workIds: number[]) => call<void>('PUT', `/profiles/${profileId}/taste/likes`, { workIds }),

  lists: (profileId: number) => call<ListSummary[]>('GET', `/profiles/${profileId}/lists`),
  list: (profileId: number, listId: number, sort: LibrarySort = 'added') => call<ListDetail>('GET', `/profiles/${profileId}/lists/${listId}?sort=${sort}`),
  createList: (profileId: number, name: string, family: boolean, query: SavedQuery | null = null) =>
    call<ListSummary>('POST', `/profiles/${profileId}/lists`, { name, family, query }),
  /** I titoli di una lista dinamica: i risultati della sua ricerca, come in Cerca. */
  listResults: (profileId: number, listId: number, limit = 40) => call<SearchResult>('GET', `/profiles/${profileId}/lists/${listId}/results?limit=${limit}`),
  updateList: (profileId: number, listId: number, p: { name?: string | null; family?: boolean | null; query?: SavedQuery | null; onHome?: boolean | null }) =>
    call<ListSummary>('PATCH', `/profiles/${profileId}/lists/${listId}`, { name: p.name ?? null, family: p.family ?? null, query: p.query ?? null, onHome: p.onHome ?? null }),
  deleteList: (profileId: number, listId: number) => call<void>('DELETE', `/profiles/${profileId}/lists/${listId}`),
  addToList: (profileId: number, listId: number, workId: number) => call<void>('POST', `/profiles/${profileId}/lists/${listId}/items`, { workId }),
  removeFromList: (profileId: number, listId: number, workId: number) => call<void>('DELETE', `/profiles/${profileId}/lists/${listId}/items/${workId}`),

  preferences: (profileId: number) => call<PreferenceRow[]>('GET', `/profiles/${profileId}/preferences`),
  addPreference: (profileId: number, b: PreferenceBody) => call<PreferenceRow>('POST', `/profiles/${profileId}/preferences`, b),
  updatePreference: (profileId: number, id: number, b: PreferenceBody) => call<PreferenceRow>('PUT', `/profiles/${profileId}/preferences/${id}`, b),
  deletePreference: (profileId: number, id: number) => call<void>('DELETE', `/profiles/${profileId}/preferences/${id}`),
  excludedGroups: (profileId: number) => call<{ groups: string[] }>('GET', `/profiles/${profileId}/excluded-groups`),
  setExcludedGroups: (profileId: number, groups: string[]) => call<{ groups: string[] }>('PUT', `/profiles/${profileId}/excluded-groups`, { groups }),
  proposals: (profileId: number, days = 7) => call<Proposal[]>('GET', `/profiles/${profileId}/proposals?days=${days}`),
  ignored: (profileId: number) => call<IgnoredWork[]>('GET', `/profiles/${profileId}/ignored`),
  ignore: (profileId: number, workId: number) => call<void>('POST', `/profiles/${profileId}/ignored`, { workId }),
  unignore: (profileId: number, key: string) => call<void>('DELETE', `/profiles/${profileId}/ignored?key=${encodeURIComponent(key)}`),
  genres: () => call<GenreCount[]>('GET', '/guide/genres'),

  alerts: (profileId: number, workId?: number) => call<AlertRow[]>('GET', `/profiles/${profileId}/alerts` + (workId ? `?workId=${workId}` : '')),
  saveAlert: (profileId: number, b: AlertBody) => call<AlertRow>('PUT', `/profiles/${profileId}/alerts`, b),
  deleteAlert: (profileId: number, id: number) => call<void>('DELETE', `/profiles/${profileId}/alerts/${id}`),

  notifications: (profileId: number) => call<NotificationList>('GET', `/profiles/${profileId}/notifications`),
  markRead: (profileId: number, upTo: number) => call<void>('POST', `/profiles/${profileId}/notifications/read`, { upTo }),

  familySubscriptions: () => call<FamilySubscriptions>('GET', '/subscriptions'),
  platforms: () => call<Platform[]>('GET', '/platforms'),
  search: (s: SearchQuery, profileId?: number) => {
    const p = new URLSearchParams();
    if (s.q.trim()) p.set('q', s.q.trim());
    if (profileId) p.set('profileId', String(profileId));
    if (s.kind !== 'all') p.set('kind', s.kind);
    if (s.genres.length) p.set('genres', s.genres.join(','));
    if (s.yearFrom) p.set('yearFrom', String(s.yearFrom));
    if (s.yearTo) p.set('yearTo', String(s.yearTo));
    if (s.country) p.set('country', s.country);
    if (s.minRating) p.set('minRating', String(s.minRating));
    if (s.avail.length) p.set('avail', s.avail.join(','));
    if (s.hideSeen) p.set('hideSeen', 'true');
    if (s.hideHome) p.set('hideHome', 'true');
    if (s.services.length) p.set('services', s.services.join(','));
    if (s.limit) p.set('limit', String(s.limit));
    return call<SearchResult>('GET', '/search?' + p.toString());
  },
  searchOptions: () => call<SearchOptions>('GET', '/search/options'),
  workFromTmdb: (b: FromTmdbBody) => call<{ workId: number }>('POST', '/works/from-tmdb', b),
  setFamilySubscriptions: (services: string[]) => call<FamilySubscriptions>('PUT', '/subscriptions', { services }),
  profileSubscriptions: (profileId: number) => call<ProfileSubscriptions>('GET', `/profiles/${profileId}/subscriptions`),
  setProfileSubscriptions: (profileId: number, inherits: boolean, services: string[] | null) =>
    call<ProfileSubscriptions>('PUT', `/profiles/${profileId}/subscriptions`, { inherits, services }),

  generalSettings: () => call<GeneralSettings>('GET', '/settings/general'),
  updateGeneralSettings: (p: Partial<GeneralSettingsPatch>) =>
    call<GeneralSettings>('PUT', '/settings/general', { beforeMin: null, afterMin: null, format: null, maxParallel: null, minFreeGb: null, setupDone: null, ...p }),
  /** Telegram per profilo (10/12/2026): un bot per profilo, collegato con il token e il link /start. */
  telegram: (profileId: number) => call<ProfileTelegram>('GET', `/profiles/${profileId}/telegram`),
  linkTelegram: (profileId: number, token: string) => call<ProfileTelegram>('PUT', `/profiles/${profileId}/telegram`, { token }),
  unlinkTelegram: (profileId: number) => call<ProfileTelegram>('DELETE', `/profiles/${profileId}/telegram`),
  /** Mette il logo di DoveLoFanno come foto del bot Telegram del profilo, anche al posto di quella che c'è (09/12/2026). */
  /** Foto del bot: una delle sei di lib/botPhotos.ts, già disegnata in JPG (base64). */
  setBotPhoto: (profileId: number, photo: string, jpeg: string) => call<void>('PUT', `/profiles/${profileId}/telegram/bot-photo`, { photo, jpeg }),
  /** Orari di silenzio del profilo (10/12/2026; prima uno per la famiglia). */
  setQuiet: (profileId: number, quietFrom: string, quietTo: string) => call<ProfileTelegram>('PUT', `/profiles/${profileId}/quiet`, { quietFrom, quietTo }),
  /** Servizi collegati a ogni profilo (per ora Telegram): scelta del profilo e barra in alto. */
  profileServices: () => call<ProfileServices[]>('GET', '/profiles/services'),
  mediaServers: () => call<MediaServersStatus>('GET', '/settings/media-servers'),
  setMediaRecordingsPath: (recordingsPath: string) => call<MediaServersStatus>('PUT', '/settings/media-servers', { recordingsPath }),
  refreshMediaServers: () => call<MediaServerLinkState>('POST', '/settings/media-servers/refresh'),
  linkPlex: () => call<MediaServerLink>('POST', '/settings/media-servers/plex/link'),
  checkPlex: () => call<MediaServerLinkState>('POST', '/settings/media-servers/plex/check'),
  unlinkPlex: () => call<void>('DELETE', '/settings/media-servers/plex'),
  linkJellyfin: (url: string) => call<MediaServerLink>('POST', '/settings/media-servers/jellyfin/link', { url }),
  checkJellyfin: () => call<MediaServerLinkState>('POST', '/settings/media-servers/jellyfin/check'),
  unlinkJellyfin: () => call<void>('DELETE', '/settings/media-servers/jellyfin'),
  previewUrl: (channelId: number) => `/api/v1/channels/${channelId}/preview?t=${Date.now()}`,

  backups: () => call<BackupInfo[]>('GET', '/backups'),
  createBackup: () => call<BackupInfo>('POST', '/backups'),

  // registro delle azioni (02/12/2026): solo per i profili adulti
  audit: (q: { profileId?: number; days?: number; before?: number; limit?: number; errors?: boolean } = {}) => {
    const p = new URLSearchParams();
    if (q.profileId) p.set('profileId', String(q.profileId));
    if (q.days) p.set('days', String(q.days));
    if (q.before) p.set('before', String(q.before));
    if (q.limit) p.set('limit', String(q.limit));
    if (q.errors) p.set('errors', 'true');
    return call<AuditPage>('GET', '/audit' + (p.toString() ? '?' + p.toString() : ''));
  },

  recordings: () => call<Recording[]>('GET', '/recordings'),
  recording: (id: number) => call<RecordingDetail>('GET', `/recordings/${id}`),
  scheduleRecording: (r: NewRecording) => call<ScheduledRecording>('POST', '/recordings', r),
  updateRecording: (id: number, r: NewRecording) => call<ScheduledRecording>('PUT', `/recordings/${id}`, r),
  stopRecording: (id: number) => call<void>('POST', `/recordings/${id}/stop`),
  // fine effettiva (margine compreso) di una registrazione in corso o in programma (24/11/2026)
  changeRecordingEnd: (id: number, recordTo: string) => call<ScheduledRecording>('PUT', `/recordings/${id}/end`, { recordTo }),
  cancelRecording: (id: number) => call<void>('DELETE', `/recordings/${id}`),
  /** Cancella il file di una registrazione finita e la toglie dall'elenco (26/11/2026). */
  deleteRecordingFile: (id: number) => call<void>('DELETE', `/recordings/${id}/file`),
  /** Spazio su disco adesso e durante le registrazioni in programma (10/12/2026). */
  space: () => call<SpaceStatus>('GET', '/space'),
  /** Spazio su disco con le registrazioni finite, le più grandi prima. */
  spaceRecordings: () => call<SpaceDetail>('GET', '/space/recordings'),

  // «Registra la serie» (20/11/2026)
  seriesRules: () => call<SeriesRule[]>('GET', '/series'),
  recordSeries: (b: { programmeId?: number | null; workId?: number | null; profileId?: number | null }) =>
    call<SeriesCheck>('POST', '/series', { programmeId: null, workId: null, profileId: null, ...b }),
  checkSeries: (id: number) => call<SeriesCheck>('POST', `/series/${id}/check`),
  seriesPreview: (programmeId: number) => call<SeriesPreview>('GET', `/series/preview?programmeId=${programmeId}`),
  stopSeries: (id: number) => call<void>('DELETE', `/series/${id}`),

  // sezioni predefinite di La mia lista nascoste dal profilo (20/11/2026)
  notifyPrefs: (profileId: number) => call<NotifyPref[]>('GET', `/profiles/${profileId}/notification-prefs`),
  setNotifyPrefs: (profileId: number, prefs: NotifyPref[]) => call<NotifyPref[]>('PUT', `/profiles/${profileId}/notification-prefs`, prefs),
  homeSections: (profileId: number) => call<HomeSections>('GET', `/profiles/${profileId}/home`),
  setHomeSections: (profileId: number, hidden: string[]) => call<HomeSections>('PUT', `/profiles/${profileId}/home`, { hidden }),

  // «Converti...» (20/11/2026)
  conversions: () => call<ConversionRow[]>('GET', '/conversions'),
  convert: (b: { recordingId?: number | null; libraryItemId?: number | null; format: 'mp4' | 'mp3'; profileId?: number | null }) =>
    call<ConversionRow>('POST', '/conversions', { recordingId: null, libraryItemId: null, profileId: null, ...b }),
  /** Taglio delle parti che non servono (23/12/2026): in coda con le conversioni. */
  cutItem: (id: number, b: { cuts: { fromS: number; toS: number }[]; replace: boolean; profileId: number | null }) => call<ConversionRow>('POST', `/library/items/${id}/cut`, b),
  cancelConversion: (id: number) => call<void>('DELETE', `/conversions/${id}`),
};
