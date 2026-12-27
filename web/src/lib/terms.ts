// Avvertenze da accettare (24/11/2026, «Backlog verso il pubblico»): dal 27/12/2026 ogni profilo, la prima volta che entra. Lo stesso testo è nell'installatore
// Windows: deploy/windows/installer/avvertenze.txt. Cambiando il testo si alza TERMS_VERSION e si aggiorna anche quel file:
// ogni profilo le rivede una volta.
export const TERMS_VERSION = 3;

export const TERMS: { title: string; text: string }[] = [
  {
    title: 'Software libero, senza garanzie',
    text: 'DoveLoFanno è software libero (GPL-3.0 o successive), fornito così com\'è: nessuna garanzia che registri sempre tutto o che funzioni senza errori.',
  },
  {
    title: 'Nessun contenuto incluso',
    text: 'DoveLoFanno non fornisce canali, playlist, guide TV né film: usa solo quello che aggiungi tu. Aggiungi soltanto flussi che hai il diritto di vedere.',
  },
  {
    title: 'Registrazioni solo per uso personale',
    text: 'La registrazione è pensata per uso privato, in casa: serve solo a te e alla tua famiglia. Le registrazioni non si vendono, non si pubblicano, non si condividono fuori casa e non si usano a scopo commerciale. Programmi e film sono protetti dal diritto d\'autore: registrarli può richiedere l\'autorizzazione di chi ne ha i diritti, e DoveLoFanno non può darla. Sta a te rispettare la legge sul diritto d\'autore e le condizioni dei servizi che usi. Alcune emittenti vietano di registrare i loro flussi in streaming: controlla le loro condizioni.',
  },
  {
    title: 'Dati di altri servizi',
    text: 'Voti, locandine e trame arrivano da TMDB con la tua chiave personale, secondo le condizioni di TMDB; i voti IMDb, se attivi, vengono dal file pubblico di IMDb per uso personale e non commerciale. DoveLoFanno non è affiliato a TMDB, IMDb, JustWatch né alle emittenti.',
  },
  {
    title: 'Il server è tuo',
    text: 'Sei tu a gestirlo: tienilo aggiornato e, se lo raggiungi da fuori casa, proteggilo con una password (Impostazioni › Accesso).',
  },
  {
    title: 'Collegamenti a internet',
    text: 'Nessuna telemetria. Il server si collega solo a quello che scegli tu: playlist e guide TV, TMDB con la tua chiave, il file dei voti IMDb se lo attivi, Telegram se lo colleghi. In più, una volta al giorno, legge da dovelofanno.it qual è l\'ultima versione, senza inviare dati: si spegne in Impostazioni › Aggiornamenti.',
  },
];
