<!--
Testo della pagina https://hub.docker.com/r/antoscool73/dovelofanno (si incolla a mano da Docker Hub ›
Repositories › dovelofanno › General).
- Short description (massimo 100 caratteri): la riga qui sotto, senza il segno «>».
- Repository overview: tutto quello che segue la riga «8< ---».
Docker Hub non mostra immagini o link relativi: solo indirizzi completi.
-->

> Guida TV, registratore IPTV e libreria di casa in un server domestico. Interfaccia in italiano.

8< ---

# DoveLoFanno

**La risposta a «stasera che si guarda?»**

Guida TV, registratore e libreria di casa in un solo server domestico, da usare dal browser di qualunque dispositivo
della casa: PC, telefono, tablet, TV.

[dovelofanno.it](https://dovelofanno.it) · [Istruzioni di installazione](https://dovelofanno.it/installa/) ·
[Manuale](https://dovelofanno.it/manuale/) · [Codice su GitHub](https://github.com/antoscool73/dovelofanno)

> Versione 0.x: funziona ed è usata ogni giorno, ma interfaccia e API possono ancora cambiare.

## Cosa fa

- **Guida TV** a griglia e a elenco dalle guide XMLTV delle tue playlist, con ricerca per titolo, regista e attori,
  generi e voto dei film (TMDB e IMDb).
- **Stasera**: i titoli in onda che piacciono a ogni profilo della famiglia.
- **Registrazione** dei canali delle tue playlist M3U con ffmpeg, senza ricodifica, resistente alle cadute di rete;
  file MP4 (o MP3 per la radio) con `.nfo` per Jellyfin e Kodi.
- **Libreria** delle cartelle di casa: film e serie riconosciuti dal nome del file, player nel browser con ripresa
  dal punto, liste personali e di famiglia.
- **Avvisami**: quando un titolo passa in TV (anche con registrazione automatica), arriva nei tuoi abbonamenti o si
  può noleggiare.
- **Notifiche** nell'app, nel browser e su Telegram. **Profili** per la famiglia, anche per i bambini.

DoveLoFanno **non include canali né sorgenti**: usa solo le playlist e le guide che aggiungi tu, ed è utile anche
senza IPTV. Nessun account, nessun servizio in cloud, nessuna raccolta di dati.

## Avvio rapido

`compose.yaml`:

```yaml
services:
  dovelofanno:
    image: antoscool73/dovelofanno:latest
    container_name: dovelofanno
    restart: unless-stopped
    user: "1000:1000"                 # proprietario delle due cartelle (id -u; id -g)
    ports:
      - "8765:8765"
    volumes:
      - ./data:/data                  # database, log, backup
      - ./registrazioni:/recordings   # registrazioni (anche una cartella vista da Jellyfin o Plex)
    environment:
      TZ: Europe/Rome
```

```bash
mkdir -p data registrazioni
docker compose up -d
```

Poi apri `http://<indirizzo-del-server>:8765` dal browser.

Senza compose:

```bash
docker run -d --name dovelofanno --restart unless-stopped --user "$(id -u):$(id -g)" \
  -p 8765:8765 -v "$PWD/data:/data" -v "$PWD/registrazioni:/recordings" -e TZ=Europe/Rome \
  antoscool73/dovelofanno:latest
```

Istruzioni passo per passo per [Linux e altri NAS](https://dovelofanno.it/installa/linux/),
[Synology](https://dovelofanno.it/installa/synology/) e [QNAP](https://dovelofanno.it/installa/qnap/).

## Dettagli

| | |
| --- | --- |
| Architetture | `linux/amd64`, `linux/arm64` (Raspberry Pi 4/5 con sistema a 64 bit) |
| Porta | `8765` (interfaccia web e API) |
| Volumi | `/data` (database e impostazioni), `/recordings` (registrazioni) |
| Utente | `app` (uid 1654) se non indichi `user:`; le due cartelle devono essere scrivibili da chi gira |
| Fuso orario | `TZ`, predefinito `Europe/Rome` |
| Contenuto | server .NET 10, ffmpeg e ffprobe di Ubuntu |

Senza password il server risponde solo alla rete di casa; per usarlo da fuori casa si imposta una password in
Impostazioni › Accesso.

## Etichette e aggiornamenti

- `latest`: l'ultima versione; `0.6`: l'ultima 0.6.x; `0.6.0`: proprio quella versione.
- DoveLoFanno avvisa da solo quando c'è una versione nuova. Per aggiornare:
  `docker compose pull && docker compose up -d`. Il database si aggiorna all'avvio, dopo averne fatto una copia.
- La stessa immagine è anche su `ghcr.io/antoscool73/dovelofanno`; per i NAS che importano un file c'è il `.tar.gz` su
  [dovelofanno.it/installa](https://dovelofanno.it/installa/).

## Licenza e marchio

Software libero con licenza [GPL-3.0-or-later](https://github.com/antoscool73/dovelofanno/blob/main/LICENSE).
DoveLoFanno™ è un marchio depositato in Italia: la licenza copre il codice, non il nome e il logo
([TRADEMARKS.md](https://github.com/antoscool73/dovelofanno/blob/main/TRADEMARKS.md)).

---

### English

DoveLoFanno is a self-hosted home server for Italian households: TV guide (XMLTV), recorder for your own M3U
playlists (ffmpeg, no re-encoding), media library with a browser player, family profiles, recommendations and
"notify me" alerts. No channels or sources included, no cloud, no accounts, no telemetry. The user interface is in
Italian. Run it with the compose file above and open port 8765 in a browser.
