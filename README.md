<p align="center">
  <a href="https://dovelofanno.it"><img src="site/public/favicon.svg" width="96" alt="Logo di DoveLoFanno"></a>
</p>

<h1 align="center">DoveLoFanno</h1>

<p align="center"><b>La risposta a <i>stasera che si guarda?</i></b></p>

<p align="center"><a href="https://dovelofanno.it"><b>dovelofanno.it</b></a> · schermate, presentazione e installazione</p>

Guida TV, registratore e libreria di casa in un solo server domestico
(Docker su NAS o mini-PC, oppure servizio Windows), da usare dal browser di qualunque dispositivo della casa.

> **Stato: pre-release 0.x.** Funziona ed è usato ogni giorno, ma interfaccia e API possono ancora cambiare.
> Le versioni per Windows non sono ancora firmate (vedi [Code signing policy](#code-signing-policy)).

*English summary below.*

## Cosa fa

- **Guida TV** a griglia e a elenco dalle guide XMLTV indicate nelle playlist; ricerca anche per regista e attori,
  generi, voto dei film (TMDB e IMDb, con la propria chiave TMDB).
- **Stasera**: i titoli in onda stasera che piacciono a ogni profilo, e «la mia serata».
- **Registrazione** dei canali delle playlist M3U dell'utente con ffmpeg, senza ricodifica: spezzoni MPEG-TS che
  sopravvivono alle cadute di rete, unione finale in MP4 (o MP3 per la radio), file `.nfo` per Jellyfin e Kodi.
- **Taglio** delle parti che non servono dal player, anche più pezzi in una volta, senza ricodifica.
- **Libreria** delle cartelle di casa (anche sul NAS): riconoscimento di film e serie dal nome del file, player nel
  browser con ripresa dal punto, sottotitoli, liste personali e di famiglia, voto da 1 a 5 stelle.
- **Proposte per te**: ogni profilo dice cosa gli piace (generi, voto minimo, attori, registi) e Stasera propone
  i programmi giusti, senza quelli già visti, già in casa o già in programma.
- **Avvisami**: per ogni titolo tre avvisi indipendenti (quando passa in chiaro in TV, anche con registrazione
  automatica; quando arriva nei tuoi abbonamenti; quando si può noleggiare o comprare).
- **Notifiche** nella campanella dell'app, nel browser e su Telegram, con un bot per ogni profilo: dal bot il pulsante
  «Registra» programma una registrazione anche fuori casa (senza porte aperte); orari di silenzio per profilo.
- **Anteprima live** muta dei canali delle playlist nella guida e nelle registrazioni in corso.
- **Profili** per la famiglia, con PIN facoltativo, profilo bambino e abbonamenti ereditati dalla famiglia.

DoveLoFanno **non include canali né sorgenti**: usa solo le playlist e le guide che l'utente aggiunge, ed è utile anche
senza IPTV (guida, libreria, liste). Nessun account, nessun servizio in cloud, nessuna raccolta di dati.

**Registrazioni solo per uso personale.** La funzione di registrazione è pensata per uso privato, in casa: le
registrazioni non si vendono, non si pubblicano, non si condividono fuori casa e non si usano a scopo commerciale.
Programmi e film sono protetti dal diritto d'autore: registrarli può richiedere l'autorizzazione di chi ne ha i diritti,
che DoveLoFanno non può dare. Rispettare la legge e le condizioni dei servizi è responsabilità di chi registra.
Alcune emittenti vietano di registrare i loro flussi in streaming: controlla le loro condizioni.

## Installazione

Istruzioni complete in [docs/installazione.md](docs/installazione.md).

> L'installatore Windows e le immagini Docker si scaricano da [dovelofanno.it/installa](https://dovelofanno.it/installa/),
> con le istruzioni passo per passo. Nella pagina [Releases](https://github.com/antoscool73/dovelofanno/releases)
> ci sono i sorgenti di ogni versione e le impronte SHA-256 di tutti i file.

- **Docker** (NAS, mini-PC, Linux, amd64 e arm64): `ghcr.io/antoscool73/dovelofanno`, esempio in
  [deploy/compose.yaml](deploy/compose.yaml). Per i NAS che importano un file (Synology, QNAP) o un server senza
  internet c'è anche il `.tar.gz` da caricare con `docker load`.
- **Windows**: installatore `DoveLoFanno-<versione>-setup.exe`: installa il servizio e, se mancano, il runtime .NET
  di Microsoft e ffmpeg.

  L'app non è firmata: all'apertura compare la finestra blu «Windows ha protetto il PC». Clicca
  `Ulteriori informazioni` → `Esegui comunque` (su Windows in inglese: `More info` → `Run anyway`).

Poi si apre `http://<indirizzo-del-server>:8765` dal browser.

## Compilare

Servono .NET SDK 10 e Node.js 24.

```bash
cd web && npm ci && npm run build && cd ..
dotnet build DoveLoFanno.slnx -c Release
dotnet test DoveLoFanno.slnx -c Release
```

L'API è descritta in [docs/api/openapi-v1.json](docs/api/openapi-v1.json); la grafica dell'interfaccia in
[docs/prototipo.md](docs/prototipo.md).

## Contribuire

Domande e idee nelle [Discussions](https://github.com/antoscool73/dovelofanno/discussions), errori nelle
[segnalazioni](https://github.com/antoscool73/dovelofanno/issues). Come proporre modifiche in
[CONTRIBUTING.md](CONTRIBUTING.md); i problemi di sicurezza si segnalano in privato, vedi [SECURITY.md](SECURITY.md).

## Code signing policy

Per ora i rilasci Windows **non sono firmati**: la domanda di firma gratuita alla SignPath Foundation è stata respinta
il 28/11/2026 perché il progetto è ancora giovane, e verrà ripresentata più avanti. Ogni file si controlla con le
impronte di `SHA256SUMS.txt`, allegato a ogni [rilascio](https://github.com/antoscool73/dovelofanno/releases).
Regole, ruoli e privacy in [CODE_SIGNING.md](CODE_SIGNING.md).

## Licenza

Copyright (C) 2026 Antonio Scaglione.

DoveLoFanno è software libero: puoi ridistribuirlo e modificarlo secondo i termini della GNU General Public License
pubblicata dalla Free Software Foundation, versione 3 o (a tua scelta) qualunque versione successiva
(GPL-3.0-or-later). È distribuito senza alcuna garanzia. Testo completo in [LICENSE](LICENSE); componenti di terzi
in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Marchio

DoveLoFanno™ è un marchio depositato in Italia. La licenza copre il codice, non il nome e il logo: le versioni
modificate distribuite ad altri vanno pubblicate con un altro nome. Cosa si può fare e cosa chiede il permesso in
[TRADEMARKS.md](TRADEMARKS.md).

DoveLoFanno è un progetto open source indipendente e non è affiliato, approvato o sponsorizzato da Netflix, Amazon, Disney, Apple, Rai, Mediaset, Sky, TMDB, IMDb o dalle altre emittenti e piattaforme citate. Tutti i marchi, i loghi e le locandine appartengono ai rispettivi proprietari e sono mostrati solo per indicare dove si vede un titolo.

---

## English summary

DoveLoFanno ("where is it on?") is a self-hosted home server for Italian households: a TV guide (XMLTV), a recorder
for the user's own M3U playlists (ffmpeg, stream copy to MPEG-TS segments merged into MP4), a media library for home
folders with a resumable browser player, family profiles, personal recommendations from the guide, "notify me" alerts
(free-to-air, subscriptions, rent/buy, with optional automatic recording) and notifications (in-app, browser, and a Telegram bot per profile whose «Record» button schedules recordings from anywhere). It ships no channels or sources and has no cloud
service, accounts or telemetry. It runs as a Docker container (amd64/arm64) or as a Windows service, and is used from
any browser on the home network. The user interface is in Italian.

Recording is intended for private, personal use at home only. Programmes and films are protected by copyright: recording
them may require permission from the rights holders, which DoveLoFanno cannot grant. Complying with copyright law and with
the terms of the services used is the user's responsibility. Some broadcasters forbid recording their streams: check
their terms.

- Website: [dovelofanno.it](https://dovelofanno.it)
- Install: [docs/installazione.md](docs/installazione.md) (Docker image for amd64/arm64, Windows installer).
  Installers and images are downloaded from [dovelofanno.it/installa](https://dovelofanno.it/installa/);
  [Releases](https://github.com/antoscool73/dovelofanno/releases) carry the source code and SHA-256 checksums.
- License: GPL-3.0-or-later, see [LICENSE](LICENSE) and [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
- Trademark: DoveLoFanno™ is a trademark; modified versions must use another name. See [TRADEMARKS.md](TRADEMARKS.md).
- Code signing policy: [CODE_SIGNING.md](CODE_SIGNING.md). The Windows installer is not signed yet, so SmartScreen
  shows a warning when you open it: select `More info` → `Run anyway`.
