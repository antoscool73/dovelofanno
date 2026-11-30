# Novità di DoveLoFanno

Le novità di ogni versione, dalla più recente. La 0.5.0 è la prima versione pubblica: le versioni precedenti, provate
da pochi amici, non sono elencate.

Da questo file il sito genera la pagina <https://dovelofanno.it/installa/novita/> e `tools/changelog.py` le note di
`site/public/version.json` (quelle che l'app mostra in Impostazioni › Aggiornamenti e nella campanella).

<!-- Le novità ancora da rilasciare vanno in una sezione «## Prossima versione», senza numero né data: tools/changelog.py
     la salta, così version.json non annuncia un aggiornamento che non c'è ancora. Al rilascio diventa
     «## X.Y.Z · gg/mm/aaaa» e si lancia lo script. -->
## Prossima versione

- Avvertenze con un punto nuovo, «Collegamenti a internet»: al primo accesso dopo l'aggiornamento vanno accettate di nuovo
- Pulsanti della scheda a icone tonde, tutte uguali, con la spiegazione al passaggio del mouse (sul telefono una parola sotto): ciak per il trailer, più per le liste, occhio per il visto, campanella per gli avvisi
- Un solo «più» per le liste: si sceglie La mia lista, la Lista di famiglia (vale per tutti i profili) o una o più delle altre, e se ne crea una nuova al volo
- «Non proporre più» si accende e si spegne con lo stesso pulsante
- Il tuo voto si cancella con il bidone accanto alle stelle; un titolo visto e senza voto ha «Il tuo voto» in verde
- Nella scheda niente più scritte che spostano la pagina: gli avvisi compaiono in un riquadro in basso
- Nella scheda di un programma, «In casa» mostra le registrazioni di tutte le puntate, non solo di quella aperta
- Una registrazione avviata a programma già iniziato non risulta più «Incompleta» per la parte andata in onda prima
- In Registrazioni anche i programmi senza locandina TMDB hanno l'immagine della guida, salvata quando si programma: resta anche dopo che la guida non ha più il programma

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
