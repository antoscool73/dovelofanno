-- 30/11/2026: la locandina si salva nella registrazione quando la si programma (richiesta di Antonio). Un programma senza
-- locandina TMDB (X Factor) ha solo l'immagine della guida, e la guida tiene i programmi pochi giorni: senza copia, in
-- Registrazioni una registrazione vecchia restava senza immagine. '' = nessuna immagine.
ALTER TABLE recordings ADD COLUMN poster TEXT NOT NULL DEFAULT '';

-- le registrazioni che ci sono già: l'immagine che si trova ancora (opera, serie, guida)
UPDATE recordings SET poster = coalesce(
    (SELECT nullif(w.poster, '') FROM works w WHERE w.id = recordings.work_id),
    (SELECT nullif(s.poster, '') FROM works w JOIN works s ON s.id = w.parent_id WHERE w.id = recordings.work_id),
    (SELECT p.icon FROM programmes p WHERE p.id = recordings.programme_id AND p.icon <> ''),
    (SELECT p.icon FROM programmes p WHERE p.work_id = recordings.work_id AND p.icon <> '' ORDER BY p.start DESC LIMIT 1),
    '');
