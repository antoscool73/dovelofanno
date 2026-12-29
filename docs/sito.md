# Sito dovelofanno.it

Progetto Astro con Starlight in `site/` (dal 27/11/2026; prima erano file HTML scritti a mano), pubblicato con
Cloudflare Pages: progetto collegato a questo repository, ramo `main`, **cartella principale `site`, comando di build
`npm ci && npm run build`, cartella di output `dist`**, Node 24 (variabile `NODE_VERSION=24` nelle impostazioni di
Pages). In locale: `cd site`, `npm ci`, `npm run build` (o `npm run dev` per le modifiche al volo).

- `src/pages/index.astro`: la home. `src/pages/404.astro`: pagina non trovata per tutto il sito.
- `src/pages/installa/`: istruzioni d'installazione, pubbliche come `download.dovelofanno.it` dal 27/11/2026 (prima
  erano in `/beta/` dietro Cloudflare Access; `public/_redirects` rimanda i vecchi indirizzi, usati da `version.json`
  delle app fino alla 0.5.0). `index.astro` (scelta dell'installazione, primi passi, aggiornare,
  problemi, sorgenti), una pagina per area (`synology`, `qnap`, `linux`, `windows`) scritta per chi non è pratico, con
  download, passi e «Cosa vedrai», e `novita.astro`, che legge `CHANGELOG.md` mentre il sito si compila. Barra in alto
  e piede una volta sola in `src/layouts/Installa.astro`; le icone stanno in `public/installa/icone.svg`.
- `src/content/docs/manuale/`: la **Guida Operativa** (il manuale pubblico, `/manuale/`; si chiama così dall'08/12/2026,
  scelta di Antonio al posto di «Manuale»: l'indirizzo `/manuale/` resta per non rompere i collegamenti), pagine MDX con il menu laterale di Starlight
  (gruppi in `astro.config.mjs`), ricerca Pagefind e `<CosaVedrai>` (`src/components/`). Playlist, chiave TMDB,
  Telegram e telefono sono passati qui dalla pagina di installazione, che ora rimanda al manuale (le ancore restano).
- `public/`: copiato così com'è (`_headers`, `version.json`, `robots.txt`, `llms.txt`, `style.css` di home e installazione, `_redirects`,
  immagini, intro). La sitemap la genera Astro (`sitemap-index.xml`).
- I download stanno su Cloudflare R2 (`download.dovelofanno.it/<versione>/`), non qui: Pages accetta file fino a 25 MB.
  Li carica `.github/workflows/release.yml` quando ci sono i segreti `R2_ACCESS_KEY_ID`, `R2_SECRET_ACCESS_KEY`,
  `R2_ENDPOINT` (`https://<account-id>.r2.cloudflarestorage.com`) e `R2_BUCKET`.
- **R2 sempre sotto i 10 GB gratuiti** (scelta di Antonio, 08/12/2026, dopo l'aumento di prezzo di R2 del 2027).
  `.github/workflows/r2-pulizia.yml` lancia `tools/r2-cleanup.py` dopo ogni copia di `release.yml`, ogni lunedì e a
  mano (Actions › Pulizia R2, con «Solo prova» non cancella). Tiene le ultime due versioni (il sito punta alla
  precedente finché non si lancia `site-release.py`) e quella di `site/src/data/release.json`; cancella le altre e i
  file di `media/` che `promo.json` non usa, se caricati da almeno 14 giorni. Non tocca `prova-qnap/` né cartelle
  sconosciute. Se dopo la pulizia R2 supera 8 GB il workflow fallisce (email di GitHub). Le versioni vecchie restano
  come sorgenti nel rilascio GitHub e come immagini su ghcr.io e Docker Hub. Prova in locale senza R2:
  `python tools/r2-cleanup.py --listing elenco.json` (uscita di `aws s3api list-objects-v2`).
- A ogni versione nuova, finito `release.yml`: `python tools/site-release.py vX.Y.Z`. Scarica il `release.json` che
  `release.yml` allega al rilascio (nomi, byte, SHA-256) in `site/src/data/release.json`, da cui le pagine di installazione
  prendono versione, collegamenti, dimensioni (MB decimali) e impronte. Anche la pagina QNAP: fino al 09/12/2026
  restava sui `.tar` «classici» della 0.2.2 (`prova-qnap/`, ancora su R2 e protetta da `tools/r2-cleanup.py`); poi
  Antonio ha scelto di fidarsi della guida di Container Station 3, che importa `.tar`, `.tar.gz` e `.tgz` (da
  Immagine › Importa). L'importazione di un `.tar.gz` su un QNAP vero non è ancora stata provata.
- `public/version.json`: l'ultima versione pubblicata, letta una volta al giorno da ogni server (Impostazioni ›
  Aggiornamenti). Lo scrive `python tools/changelog.py` da `CHANGELOG.md` nel commit del tag: `release.yml` si ferma se
  non coincide con il tag. Pages lo pubblica appena il commit arriva su `main`, quindi qualche minuto prima che i file
  siano su R2.
- **Barra in alto ferma** (08/12/2026): nella home `.h-top` è `position: fixed`, trasparente sopra la testata e con lo
  sfondo appena si scorre (animazione legata allo scorrimento, `animation-timeline: scroll()`; dove non c'è, come in
  Firefox, ha sempre lo sfondo). Installazione e 404 avevano già la barra `sticky`, la Guida Operativa quella di Starlight.
- **Tema chiaro, scuro o sistema** (08/12/2026): `public/tema.js`, caricato nel `<head>` senza `defer` (niente lampo
  del tema sbagliato), mette `data-theme` sull'`<html>` e fa funzionare `src/components/TemaSelect.astro` (pulsante
  tondo con l'icona che apre un menu disegnato, Scuro / Chiaro / Come il sistema, dal 09/12 al posto della tendina
  del sistema; stili in `public/tema.css`). Usa la stessa chiave di Starlight
  (`starlight-theme` in localStorage: `dark`, `light` o vuoto = sistema), quindi la scelta vale in tutto il sito.
  Predefinito: sistema. Senza script il sito resta scuro. Colori chiari in `public/style.css`
  (`:root[data-theme='light']`); la testata con le schermate resta sempre scura perché l'app è scura. Dal 09/12 anche la
  Guida Operativa usa lo stesso menu: `ThemeSelect` di Starlight sostituito da `src/components/StarlightTema.astro`
  (barra in alto e, sul telefono, in fondo al menu, dove si apre verso l'alto); `tema.js` lì è caricato due volte e
  prepara ogni menu una volta sola (`data-ready`).
- **Schema degli apparecchi** (09/12/2026, Antonio): `src/components/ArchitetturaHw.astro`, nella pagina Installa e in
  Introduzione › Cos'è DoveLoFanno, sempre subito prima dello schema client-server. Griglia di icone senza riquadri
  (disposizione della bozza approvata): a sinistra internet e sotto il telefono fuori casa (avvisi Telegram, via
  internet); nel tratteggio «A casa tua» il router con sotto computer e telefoni, e il server con sotto il disco
  (interno, esterno USB o di rete), in verde. Stili `.hw` in `public/architettura.css`; aree della griglia per classe
  (`g-*`) perché la CSP di Installa vieta `style=""`. Resta su tre colonne anche sul telefono, più piccola.
- **Schema client-server** (08/12/2026): `src/components/Architettura.astro` (HTML, non un'immagine: si legge sul
  telefono e segue il tema), stili in `public/architettura.css` collegati dal componente, così vanno bene con la CSP
  rigida della home e in Starlight. È nella home («Come funziona», sotto il riquadro della beta) e nella Guida
  Operativa in Introduzione › Cos'è DoveLoFanno. Tre colonne (da internet, a casa tua, dove lo usi) che vanno una
  sotto l'altra quando lo schema è stretto (container query, non la larghezza dello schermo).
- **«Perché usarlo» con il titolo fermo** (09/12/2026, Antonio dopo aver visto accenture.com): il titolo grande resta
  al centro (sticky) e le sei schede gli scorrono sopra alternate a sinistra e a destra, ognuna con uno spostamento
  diverso (`--spd`) per dare profondità. Solo CSS (`.h-why` in `public/style.css`); senza `animation-timeline` o con
  «riduci le animazioni» resta la griglia a due colonne.
- **«Come si presenta» in orizzontale** (09/12/2026, Antonio): la sezione è alta 260svh, il palco resta fermo sotto la
  barra e scendendo la fila delle schermate scorre tutta di lato (`translateX(calc(-100% + 100cqw))` legato alla
  `view-timeline` della sezione); finita la fila la pagina riprende in verticale. La fila arriva ai bordi della finestra
  (`overflow-x: clip` su html e body della home). Senza supporto o con «riduci le animazioni» resta la fila a scorrimento
  manuale. In basso a destra c'è il pulsante «torna all'inizio» (`.h-totop`), che compare dopo 400-560 px.
- Nessuna risorsa esterna (caratteri di sistema). Content-Security-Policy in `public/_headers`: rigida per home, installazione e
  404 (niente in linea). Il manuale ne ha una sua, che `tools/csp-headers.mjs` calcola dopo la compilazione dalle
  pagine vere e scrive nell'intestazione di `/manuale/*`: gli script e i blocchi `<style>` in linea di Starlight (tema,
  menu…) passano solo con la loro impronta SHA-256; gli attributi `style=` (Starlight, blocchi di codice) hanno
  `'unsafe-inline'` solo in `style-src-attr`; `'wasm-unsafe-eval'` serve alla ricerca. Anche `/pagefind/*` ha
  `'wasm-unsafe-eval'`, perché la ricerca gira in un Worker che prende la CSP dalla sua risposta. Niente `security.csp`
  di Astro: improntava solo gli script elaborati da lui e bloccava quelli `is:inline` di Starlight (prova nel browser
  del 27/11/2026). `csp-headers.mjs` fa fallire la compilazione se in home, installazione o 404 compare qualcosa in linea.
- `tools/check-links.mjs` (dopo la compilazione): collegamenti interni, ancore, icone degli sprite e email fuori da
  `email_off`. Se fallisce, Pages non pubblica.
- Gli indirizzi email stanno tra `<!--email_off-->` e `<!--/email_off-->` (componente `Email.astro`): altrimenti
  l'«Email Address Obfuscation» di Cloudflare li sostituisce con «[email protected]» e uno script che la nostra
  Content-Security-Policy blocca.
- `compressHTML: false`: la compressione di Astro toglie gli a capo accanto ai tag in riga e attacca le parole
  («scrivi a <code>…» diventava «scrivi a…» senza spazio).
- **`overrides` in `package.json` (29/12/2026).** SVGO 4.1.0, che arriva con Astro, chiede versioni di `css-select`,
  `css-what` e `domutils` con avvisi di sicurezza: si forzano quelle corrette. Si tolgono quando SVGO le aggiorna.
- **Schermate (04/12/2026).** Manuale in `src/assets/manuale/*.webp` (Astro le ottimizza; nelle pagine
  `![testo](../../../../assets/manuale/nome.webp)`, quelle del telefono affiancate dentro `<div class="phones">`),
  home in `public/img/` (`lista`, `cerca`, `opera` 1440x900, `guida` 1440x712, `telefono` 780x1560, `anteprima.jpg`
  1200x630 per i link). Prese con Playwright dal server WSL ripulito con dati di prova (profili Marco, Giulia, Bimbi);
  nelle risposte JSON le playlist e i percorsi con nomi veri vengono sostituiti prima della cattura. PC 1280x800 con
  scala 1,5 (WebP a 1440 di larghezza), telefono 390x844 con scala 2. Le stesse scene a 1920x1080 (telefono 1170x2532)
  sono le schermate del video promozionale. Locandine e loghi sono veri: scelta di Antonio del 04/12, uso
  descrittivo come negli altri progetti open source, con la nota di indipendenza (non affiliato, marchi e locandine
  dei rispettivi proprietari) nel piede di home, installazione e manuale (`src/components/Footer.astro`) e nel README.
  **Rifatte l'08/12/2026** (0.6.3-dev) con lo stesso metodo e le stesse inquadrature: profilo Marco, nomi e percorsi
  sostituiti nelle risposte JSON, anteprima della guida spenta (niente fotogrammi di canali veri), primo avvio su un
  secondo server vuoto sulla porta 8766 (cartella dati in /tmp), ritagliato sul riquadro della procedura. Prese a
  mezzanotte: «La mia lista» mostra «Ancora stasera» e il film di stanotte. `scheda-inprogramma.webp` è rimasta quella
  del 04/12 perché sul server di prova non c'erano registrazioni in programma. Le immagini della home hanno `?v=2`
  nell'indirizzo (cache di Cloudflare e dei browser): a ogni rifacimento aumentare il numero.
  **10/12/2026** (Telegram per profilo): rifatte `chi-guarda`, `pref-notifiche`, `imp-notifiche` e nuove
  `pref-telegram`, con lo stesso metodo (`imp-notifiche` = il bot del profilo attivo in attesa, con il QR); lo stato dei bot viene da
  risposte finte di `/profiles/services` e `/profiles/{id}/telegram` nello script di cattura (bot inventati
  marco_dovelofanno_bot e giulia_dovelofanno_bot), perché il server di prova non ha bot collegati.
- **Video promozionale (04/12/2026).** Nella home, sopra «Come si presenta», compare solo con `ready: true` in
  `src/data/promo.json`. I file stanno su R2 in `download.dovelofanno.it/media/` (Pages accetta file fino a 25 MB);
  `media-src` in `public/_headers` permette quel dominio. Lettore HTML5 con copertina (`public/img/promo.jpg`),
  `preload="none"`: non scarica niente finché non si preme play, niente servizi esterni. Per pubblicarlo:
  `python tools/promo-video.py <video finito>` (MP4 H.264 con faststart, WebM VP9, copertina), caricare i due file su
  R2 con i comandi che stampa, poi `ready: true`, build e commit. Pubblicato il 06/12/2026 (versione v2 da Google Vids,
  1:31, volume a -14 LUFS), file caricati dalla dashboard di R2. Dal 07/12/2026 c'è la v3 (Storia v4, 1:32, file `dovelofanno-promo-v3.*`, audio normalizzato a -14 LUFS e picco -1 dBTP prima di `promo-video.py`). Sottotitoli in italiano: `public/promo-v3.it.vtt`
  (`captions` in promo.json), spenti di partenza, si accendono dal lettore. Se si cambia il video, cambiare anche i
  nomi dei file (`dovelofanno-promo-vN.*`, `promo-vN.it.vtt`): Cloudflare e i browser tengono in cache quelli vecchi.
  **Fa parte del rilascio** (07/12/2026): a ogni versione, insieme a `site-release.py`, se c'è un video nuovo lo si
  pubblica così (file su R2, controllo HTTP 200, `promo.json` e sottotitoli nuovi nello stesso commit); se non c'è,
  si controlla solo che i file a cui punta la home rispondano.

## Piano: il sito con la documentazione (disegno del 25/11/2026)

**Stato al 27/11/2026.** Fatto: impianto Starlight, home e beta portate in Astro, `release.json`, controllo dei
collegamenti e della CSP, `llms.txt`, prime pagine del manuale (introduzione e primi passi). Decisi con Antonio:
Starlight (la prova sulla CSP è sopra), sezione **«Manuale»** (`/manuale/`, non «Guida», che si confonde con la Guida
TV; dall'08/12/2026 si chiama «Guida Operativa», scelta di Antonio), installazione pubblica in `/installa/` (27/11/2026, prima `/beta` dietro Access). Da fare: le altre pagine del
manuale a gruppi, i moduli (Pages Functions), le schermate con Playwright e dati finti (oggi la home mostra locandine
vere), `_redirects` quando un indirizzo cambia, `/novita/` pubblica e le pagine fuori dal manuale.

Modello: la documentazione di Tvheadend (docs.tvheadend.org). Da lì prendiamo l'impianto: installazione per
piattaforma, una pagina per ogni schermata, concetti, problemi, sviluppatori, `llms.txt`. Non prendiamo: servizio
ospitato (loro usano GitBook), schermate vecchie su un altro sito, sezione «WIP» pubblica, tono per tecnici. Le pagine
seguono lo stile di `/installa/synology/`: per chi non è pratico, con «Cosa vedrai».

### Motore
Con 40–60 pagine l'HTML scritto a mano non regge (barra ripetuta, numero di versione da sostituire ovunque).
Proposta: **Astro Starlight** dentro `site/` (pagine in Markdown, menu laterale generato, ricerca Pagefind senza
servizi esterni, Node già nel repository per `web/`; Cloudflare Pages compila con `npm ci && npm run build`).
Da verificare prima: la nostra CSP (`script-src 'self'`) contro lo script interno di Starlight per il tema
chiaro/scuro (impronte nella CSP generate da Astro?). Se non si risolve: **Hugo** con modelli tutti nostri.

### Repository
```
site/
├─ astro.config.mjs          menu laterale, Pagefind, collegamenti in alto
├─ package.json
├─ public/                   copiato così com'è
│  ├─ _headers               CSP, noindex per *.pages.dev
│  ├─ _redirects             vecchi indirizzi → nuovi
│  ├─ version.json           resta qui: lo leggono i server
│  ├─ robots.txt  llms.txt   (sitemap generata)
│  ├─ favicon.svg  og.png
│  └─ media/intro.mp4 intro.jpg
├─ src/
│  ├─ pages/index.astro      la home attuale
│  ├─ content/docs/          le pagine
│  ├─ components/            Passi, CosaVedrai, Download (dalla versione), Novità
│  ├─ data/release.json      versione, file, dimensioni, SHA256: da tools/site-release.py
│  ├─ assets/
│  │  ├─ screens/<sezione>/<pagina>-<n>.webp
│  │  ├─ diagrams/*.svg
│  │  └─ brand/
│  └─ styles/dlf.css         colori del logo; il rosso solo per «registra»
├─ functions/api/            Pages Functions dei moduli (contatto.ts)
└─ tools/
   ├─ screenshots.ts         Playwright sul server demo con dati finti
   └─ check-links.ts
```
`release.json` sostituisce il «cerca e sostituisci la versione» in `site/beta/`. `docs/` e `deploy/` restano dove sono.

### Pagine (`/manuale/…`)
- Introduzione: cos-e, come-funziona (server + client, schema), requisiti, sorgenti (TV, streaming, casa; niente DRM).
- Installazione: panoramica («Dove lo installi?»), synology, qnap, docker (Linux e altri NAS, amd64/arm64), windows,
  aggiornare, backup-e-ripristino, disinstallare.
- Primi passi: primo-avvio (procedura guidata), playlist, guida-tv, chiave-tmdb, profili, telefono-e-tablet,
  app-windows.
- Usare DoveLoFanno (una pagina per schermata): stasera, guida, cerca, scheda-opera, liste, registrazioni,
  avvisi-e-telegram, impostazioni/* (una per scheda).
- Come funziona: registrazione (margini, spezzoni, unione), voti-dei-film, proposte, dove-lo-vedo.
- Problemi: domande-frequenti, registrazione-incompleta, sospensione-e-standby, playlist-non-si-carica,
  accesso-da-fuori-casa (proxy, HTTPS), log-e-diagnostica.
- Sviluppatori: api (vista dell'OpenAPI), compilare, contribuire, sicurezza, licenze-terze-parti.

Fuori da `/manuale`: `/`, `/novita/` (da `CHANGELOG.md`), `/sostieni/`, `/contatti/`, `/privacy/`, `/note-legali/`,
`/stampa/` (logo e schermate). Le pagine di installazione sono in `/installa/`, pubbliche. Solo italiano, struttura pronta per `/en/`. Una sola documentazione (l'ultima versione),
con l'etichetta «dalla 0.x» dove serve.

### Moduli (Pages Functions, funzionano anche senza script nella pagina)
1. Contatti / segnala un problema (pubblico): nome facoltativo, email, argomento (domanda, problema, proposta,
   stampa), messaggio, versione, privacy. Mail a info@; contro lo spam campo nascosto e limite di invii.
2. ~~Richiedi la beta~~: non serve più, l'installazione è pubblica dal 27/11/2026.
3. «Questa pagina ti è stata utile? 👍/👎» in fondo al manuale: solo contatori, niente cookie.

Turnstile solo se arriva spam (serve un'eccezione alla CSP per challenges.cloudflare.com). Donazioni solo con
collegamenti esterni.

### Immagini
- Schermate generate da `tools/screenshots.ts` (server demo, dati finti senza loghi né locandine con diritti),
  chiaro e scuro, PC e telefono, rigenerate a ogni versione.
- Nomi `screens/manuale/scheda-opera-1.webp`, testo alternativo in italiano, WebP con `<picture>` per chiaro/scuro.
- Schemi in SVG con i colori del logo.

### Pubblicazione
Cloudflare Pages con cartella principale `site` e compilazione Node; anteprime per ramo con noindex; download su R2.
CI prima della pubblicazione: collegamenti rotti, CSP, `version.json` uguale al tag.

### Decisioni (27/11/2026)
1. Starlight: gli script passano per impronta; per gli attributi `style=` serve `'unsafe-inline'` solo in
   `style-src-attr` e solo nel manuale (provato nel browser: tema, menu e ricerca funzionano senza errori di CSP). Hugo avrebbe tenuto la CSP rigida ma con menu, ricerca e modelli da scrivere.
2. Nome della sezione: «Manuale».
3. ~~Modulo beta~~: tolto, installazione e download pubblici (27/11/2026, dopo il repo pubblico).
4. Installazione: in `/installa/`, pubblica (27/11/2026).
