# Novità di DoveLoFanno

Le novità di ogni versione, dalla più recente. La 0.5.0 è la prima versione pubblica: le versioni precedenti, provate
da pochi amici, non sono elencate.

Da questo file il sito genera la pagina <https://dovelofanno.it/installa/novita/> e `tools/changelog.py` le note di
`site/public/version.json` (quelle che l'app mostra in Impostazioni › Aggiornamenti e nella campanella).

<!-- Le novità ancora da rilasciare vanno in una sezione «## Prossima versione», senza numero né data: tools/changelog.py
     la salta, così version.json non annuncia un aggiornamento che non c'è ancora. Al rilascio diventa
     «## X.Y.Z · gg/mm/aaaa» e si lancia lo script. -->
## Prossima versione

- Corretto: in Make my day, svuotando il campo di ricerca, restavano i titoli e il testo della ricerca di prima
- In Make my day un cerchio che gira accompagna «Cerco…», così si vede che la ricerca è in corso
- Condividi nella scheda di un titolo: un messaggio pronto per WhatsApp, Telegram, email o da copiare, con dove si vede e il link alla pagina TMDB, che si apre anche fuori casa. Si può cambiare prima di mandarlo, e dentro non ci sono i tuoi abbonamenti né l'indirizzo del server

## 0.7.2 · 29/12/2026

- Avvertenze più chiare sulle registrazioni, che sono solo per uso personale. Ora le accetta ogni profilo, la prima volta che entra, e non più una persona per tutta la famiglia: dopo l'aggiornamento compaiono una volta a tutti
- Corretto: in «Dove Lo Fanno» film di anni fa risultavano su Netflix, Prime Video o Disney+ come originali anche se in Italia non ci sono («Vi presento Joe Black», per esempio). Ora la piattaforma si deduce solo per gli originali usciti nell'ultimo mese, e le indicazioni sbagliate già salvate si tolgono con l'aggiornamento

## 0.7.1 · 27/12/2026

- Taglio delle registrazioni: con le forbici nel player si segnano i pezzi che non servono, anche più di uno, si prova come viene il salto e il server li toglie tutti insieme, senza ricodificare. Si può tenere anche l'originale o sostituirlo, e alla fine arriva una notifica. Vale per MP4, MKV e MP3
- La foto del bot Telegram si sceglie tra sei in Impostazioni › Telegram: il logo di DoveLoFanno, l'icona del profilo, televisore, ciak, popcorn e campanella
- Corretto: alla fine di una conversione o di una copia per il browser il server si fermava invece di mandare la notifica
- Corretto: se la copia per il browser di un film non è più sul disco, il film torna «Da preparare» invece di risultare pronto e non partire
- In Continua a guardare si vede subito se un film è da preparare per il browser, prima di premere «Riprendi»
- Prima di preparare un film per il browser si legge quanto spazio prenderà la copia e quanto ne resterà libero sul server; se resterebbe meno dello «Spazio libero da lasciare», la preparazione non parte, così una copia non fa fallire una registrazione
- Le copie per il browser vanno nella cartella delle registrazioni, in «copie-browser», e non più accanto al database; quelle già fatte restano dove sono. In Impostazioni › Cartelle si può scegliere un'altra cartella, anche sullo stesso disco dei film
- Lo «Spazio libero da lasciare» predefinito passa da 20 a 10 GB; chi l'aveva salvato nelle impostazioni tiene il suo
- In Spazio su disco c'è l'elenco delle copie per il browser, dalle più grandi e con chi le ha viste: si scelgono i film che non servono e si cancellano le copie, senza toccare gli originali
- In Preferenze › Notifiche gli avvisi sullo schermo si possono spegnere, e i riquadri sono distinti
- Alla fine degli orari di silenzio le proposte e gli avvisi «è in TV» arrivano su Telegram uno per uno, con la locandina e i pulsanti «🔴 Registra» e «Apri la scheda», come se arrivassero in quel momento: si decide film per film. «Registra» guarda i passaggi al momento dell'invio, quindi non compare se nel frattempo il passaggio è finito o qualcuno l'ha già programmato
- Le altre notifiche della notte (registrazioni finite, spazio su disco, aggiornamenti) restano in un messaggio solo, con il link a ciascuna; uno stesso film in coda due volte arriva una volta sola
- Dopo «🔴 Registra» su Telegram la conferma arriva sempre: se Telegram non risponde il server riprova finché il messaggio non parte, e anche un errore nel programmare ha la sua risposta. Sotto la conferma (e sotto «già in programma») c'è «🗑 Annulla»: toglie la registrazione, o la ferma se è già partita, e il messaggio lo scrive al posto dei pulsanti

## 0.7.0 · 14/12/2026

- Telegram per profilo: ogni profilo ha il suo bot, collegato in Impostazioni › Telegram dal proprio profilo, incollando il token e premendo Avvia nel link che DoveLoFanno gli dà (non serve più cercare il numero della chat). Le notifiche per tutta la famiglia arrivano al bot di ognuno che le vuole. Il bot che avevi già passa al primo profilo adulto, senza rifare nulla
- Dal telefono, anche fuori casa: sotto proposte e avvisi il bot mette il pulsante «🔴 Registra», che programma il prossimo passaggio a tuo nome e ti risponde con giorno, ora e canale. Non servono porte aperte sul router
- Gli orari di silenzio sono di ogni profilo (quelli di prima passano a tutti)
- Per finire il collegamento basta inquadrare con il telefono il codice QR che compare in Impostazioni › Telegram
- Un aeroplanino accanto alla campanella e sotto i profili in «Chi guarda?» mostra chi ha Telegram collegato; il pallino arancione dice che c'è qualcosa da fare
- Impostazioni › Telegram mostra il bot del profilo attivo: collegamento, logo e bidone per scollegare (per un altro profilo si cambia profilo); in Preferenze › Notifiche restano cosa ricevere, lo stato del bot e gli orari di silenzio
- Spazio su disco: quando programmi una registrazione, DoveLoFanno stima quanto occuperà (imparando dalle registrazioni già fatte sullo stesso canale) insieme a quelle già in programma, e se non ci sta ti dice a che ora finirà lo spazio, con il pulsante «Libera spazio»
- Con meno di 10 GB liberi, o registrazioni in programma che non ci stanno, compare un triangolo giallo accanto alla campanella e arriva una notifica, al massimo una al giorno, che si può spegnere in Preferenze › Notifiche
- Pagina «Spazio su disco», dal triangolo o da Registrazioni: lo spazio occupato e libero, e le registrazioni finite dalle più grandi, con chi le ha già viste; si cancellano una o più alla volta con il bidone
- Se il disco si riempie durante una registrazione, la registrazione si ferma lasciando 1 GB libero e tiene quello che ha registrato, invece di andare avanti a vuoto fino alla fine
- In Preferenze › Notifiche ogni tipo di notifica ha la sua icona

## 0.6.4 · 10/12/2026

- In Impostazioni › Cartelle della libreria e in Profili e abbonamenti, «Togli» ed «Elimina» sono diventati il bidone, come nel resto dell'app (la conferma resta)
- In Impostazioni la scheda «Notifiche» si chiama «Telegram», perché lì si collega il bot; quali avvisi ricevere resta in Preferenze › Notifiche

## 0.6.3 · 10/12/2026

- Plex e Jellyfin vengono avvisati quando una registrazione finisce, così il file compare subito nella loro libreria. Si collegano in Impostazioni › Plex e Jellyfin: Plex con il tuo account su plex.tv, Jellyfin con un codice Quick Connect, senza copiare nessuna chiave
- Il bot Telegram prende il logo di DoveLoFanno e una descrizione quando lo colleghi (anche quelli già collegati, alla prossima apertura di Impostazioni › Notifiche); se gli hai già messo una foto o una descrizione tue in BotFather, restano quelle
- In Impostazioni › Notifiche il pulsante «Metti il logo sul bot» rimette il logo di DoveLoFanno come foto del bot, anche al posto di una foto scelta in BotFather
- Nella Guida tv Rai 1 e Rai 4 non mostrano più i programmi due volte (per esempio «Storie italiane» e «Stag. 2026 - Storie italiane» alla stessa ora): la guida ha questi canali due volte, con titoli scritti in modo diverso

## 0.6.2 · 07/12/2026

- Nella scheda «Dove Lo Fanno» sta a destra della trama, sopra l'immagine del titolo, e resta in vista mentre scorri la scheda (se è lungo scorre per conto suo); sul telefono viene subito dopo l'immagine
- Una serie resta una serie sola anche quando la guida aggiunge «1^TV» o «(Diretta)» al titolo: le puntate finiscono nella stessa cartella (Plex e Jellyfin non la dividono più in tre serie), «Registra la serie» le prende tutte e le repliche si riconoscono
- «Continua a guardare» compare subito in Libreria e nella pagina principale anche quando la cartella di rete dei film non è raggiungibile: prima il server la interrogava per ogni titolo iniziato e poteva farti aspettare mezzo minuto

## 0.6.1 · 04/12/2026

- Sul telefono le pagine principali (La mia lista, Guida tv, Cerca, Registrazioni, Libreria) stanno in una barra in basso, come nelle app di streaming; in alto una riga sola con profilo, campanella, impostazioni e logo. I miei avvisi e Preferenze sono nel menu del profilo
- Sul telefono Cerca mette prima la casella di ricerca e il pulsante «Filtri»: i filtri si aprono sotto e si chiudono con «Mostra i risultati»; nei risultati il titolo ha una riga tutta sua
- Sul telefono la scheda mostra subito «Guarda» e «Registra»: la trama è tagliata a quattro righe con «Altro»
- Sul telefono giorni della guida, filtri delle registrazioni, ordine dei risultati, legenda e comandi di La mia lista stanno su una riga che scorre di lato invece di andare a capo; I miei avvisi con il titolo largo e i pulsanti sotto
- Manuale nuovo su dovelofanno.it/manuale/: il primo avvio passo per passo e una guida per ogni funzione, con le schermate da computer e telefono

## 0.6.0 · 02/12/2026

- Registro attività in Impostazioni (solo per i profili adulti): chi ha programmato, cancellato o cambiato qualcosa sul server, quando, da quale dispositivo e con quale esito, negli ultimi 90 giorni
- Avvisi «in TV» e scheda contano solo i passaggi sui canali che vedi: niente più avvisi per un film su Sky se non hai Sky (o NOW); nella scheda i passaggi sui canali a pagamento che non hai sono riassunti in una riga
- Pulsanti della scheda a icone tonde, tutte uguali, con la spiegazione al passaggio del mouse (sul telefono una parola sotto): ciak per il trailer, più per le liste, occhio per il visto, campanella per gli avvisi
- Anteprima live più fluida: un fotogramma al secondo invece di uno ogni 6-8 secondi
- In Registrazioni lo spazio libero sui dischi delle registrazioni, con le ore che ci stanno ancora; il titolo «Finite» diventa «Completate»
- Modifica di una registrazione: gli orari del programma restano quelli della guida; si cambiano gli orari della registrazione oppure i minuti prima e dopo, e l'altro segue
- Avvertenze con un punto nuovo, «Collegamenti a internet»: al primo accesso dopo l'aggiornamento vanno accettate di nuovo
- Un solo «più» per le liste: si sceglie La mia lista, la Lista di famiglia (vale per tutti i profili) o una o più delle altre, e se ne crea una nuova al volo
- «Non proporre più» si accende e si spegne con lo stesso pulsante
- Il tuo voto si cancella con il bidone accanto alle stelle; un titolo visto e senza voto ha «Il tuo voto» in verde
- Nella scheda niente più scritte che spostano la pagina: gli avvisi compaiono in un riquadro in basso
- Nella scheda di un programma, «In casa» mostra le registrazioni di tutte le puntate, non solo di quella aperta
- Una registrazione avviata a programma già iniziato non risulta più «Incompleta» per la parte andata in onda prima
- In Registrazioni anche i programmi senza locandina TMDB hanno l'immagine della guida, salvata quando si programma: resta anche dopo che la guida non ha più il programma
- Nelle ricerche, nelle liste e nella scheda l'anno è quello di TMDB quando c'è: compare anche per i film Mediaset (la guida non lo dà) ed è giusto per quelli di Rai Movie (che mette spesso 2019); sparisce anche «(Film)» in fondo ai titoli
- Freccine su e giù accanto ai minuti prima e dopo, per fare tutto col mouse (tenendo premuto i minuti scorrono)
- La legenda delle icone (In TV gratis, Nella mia Libreria, Nei miei abbonamenti, A pagamento) sta nella riga di «Indietro», in La mia lista e in Cerca; in La mia lista sulla stessa riga anche Nascondi visti e Apri/Chiudi tutte
- Gli esiti delle azioni («Telegram collegato», «Salvato»…) compaiono in un popup invece che in una riga che spingeva giù la pagina
- Pallino rosso accanto a «Registrazioni» nella barra in alto quando una registrazione è in corso
- Lo spazio libero per gli avvisi prima di programmare è quello del disco vero delle registrazioni (in Docker e WSL si leggeva il disco di sistema)
- La notifica di fine registrazione (registrata, incompleta, non riuscita) arriva solo a chi l'ha programmata; le puntate di una serie a chi ha chiesto la serie

## 0.5.0 · 27/11/2026

- Prima versione pubblica: il codice è su GitHub con licenza GPL-3.0-or-later; installatore e immagini Docker su dovelofanno.it
- Registrazioni da LA7 e Mediaset (DASH) di nuovo complete: prima potevano salvarne solo pezzi da mezzo minuto
- Registrazioni «Incomplete» anche quando il canale si interrompe o salta dei pezzi, non solo con il PC in sospensione: i minuti mancanti con l'orario sono nell'elenco delle registrazioni
- Notifiche a scelta: per ogni tipo (registrazioni, serie, avvisi, proposte, pronti da guardare, aggiornamenti) decidi se arrivano nel sito, su Telegram o in tutti e due, in Preferenze › Notifiche
- Proposte più ricche: una notifica per film con voto, anno, genere, paese, regia, attori e quando passa
- «Indietro» sempre in alto, sotto la barra, in tutte le pagine
- Barra in alto: il profilo a sinistra, il logo a destra; nome del profilo al massimo 16 caratteri
- «Visto» sempre con l'occhio, anche nella scheda
- In Cerca «Avvisami» diventa «Avvisi attivi» quando hai già un avviso sul titolo
- Guida TV: i filtri restano tornando indietro da una scheda
- Il trailer si apre in una nuova scheda del browser
- «Il top per la serata»: tocca il nome di una colonna per vedere tutti i film in TV gratis (in ordine di data e ora) o tutti quelli di quel servizio
- Cerca: filtro per servizio di streaming e ordine per data e ora del passaggio in TV
- Libreria: la sezione dei titoli che hai visto o votato si chiama «Visti o votati»
