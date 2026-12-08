-- 08/12/2026: profilo dei gusti senza AI (richiesta di Antonio). Il profilo si calcola ogni volta dai segnali che ci sono
-- già (stelle, visti, registrazioni, avvisi, liste, «Non proporre più», proposte lasciate lì); qui solo quello che prima
-- non si salvava.

-- risposte esplicite sui titoli: source 'start' = «Scegli i film che ti piacciono» (value +2), 'continue' = tolto da
-- Continua a guardare con «Non mi è piaciuto» (value -2). Una riga per profilo, opera e fonte.
CREATE TABLE taste_feedback (
    profile_id  INTEGER NOT NULL REFERENCES profiles (id) ON DELETE CASCADE,
    work_id     INTEGER NOT NULL REFERENCES works (id) ON DELETE CASCADE,
    source      TEXT    NOT NULL CHECK (source IN ('start', 'continue')),
    value       REAL    NOT NULL,
    at          INTEGER NOT NULL,
    PRIMARY KEY (profile_id, work_id, source)
) WITHOUT ROWID;

-- «Non mi interessa» su un genere, una persona, un paese o un decennio della pagina I tuoi gusti: feature come
-- 'g:27' (genere TMDB), 'd:<regia>', 'a:<attore>', 'c:<paese>', 'y:1980' (decennio)
CREATE TABLE taste_mutes (
    profile_id  INTEGER NOT NULL REFERENCES profiles (id) ON DELETE CASCADE,
    feature     TEXT    NOT NULL,
    at          INTEGER NOT NULL,
    PRIMARY KEY (profile_id, feature)
) WITHOUT ROWID;

-- titoli consigliati da TMDB per un'opera («recommendations»: chi ha visto questo ha visto anche…), riletti dopo 30
-- giorni; items = JSON di "movie:123" / "tv:45" nell'ordine di TMDB
CREATE TABLE tmdb_recs (
    work_id     INTEGER PRIMARY KEY REFERENCES works (id) ON DELETE CASCADE,
    fetched_at  INTEGER NOT NULL,
    items       TEXT    NOT NULL DEFAULT '[]'
);
