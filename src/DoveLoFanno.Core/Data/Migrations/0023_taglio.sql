-- 23/12/2026: taglio delle registrazioni (pubblicità, testa e coda). Usa la stessa coda delle conversioni: cuts = pezzi da
-- togliere in JSON ([{"FromS":0,"ToS":95.2}, ...]; vuoto = conversione normale), replace_source = il file tagliato prende
-- il posto dell'originale, item_id = file della libreria di partenza, source_size = grandezza del file quando si sono
-- scelti i punti (se cambia, i punti non valgono più). La tabella si ricrea perché il CHECK sul formato non ammetteva
-- «mkv»: un taglio tiene il formato dell'originale.
CREATE TABLE conversions_new (
    id             INTEGER PRIMARY KEY,
    profile_id     INTEGER REFERENCES profiles (id) ON DELETE SET NULL,
    source         TEXT    NOT NULL,
    title          TEXT    NOT NULL,
    format         TEXT    NOT NULL CHECK (format IN ('mp4', 'mp3', 'mkv')),
    state          TEXT    NOT NULL DEFAULT 'queued' CHECK (state IN ('queued', 'running', 'done', 'failed', 'cancelled')),
    output         TEXT    NOT NULL DEFAULT '',
    method         TEXT    NOT NULL DEFAULT '',
    error          TEXT    NOT NULL DEFAULT '',
    log            TEXT    NOT NULL DEFAULT '',
    created_at     INTEGER NOT NULL,
    finished_at    INTEGER,
    cuts           TEXT    NOT NULL DEFAULT '',
    replace_source INTEGER NOT NULL DEFAULT 0 CHECK (replace_source IN (0, 1)),
    item_id        INTEGER,
    source_size    INTEGER NOT NULL DEFAULT 0
);
INSERT INTO conversions_new (id, profile_id, source, title, format, state, output, method, error, log, created_at, finished_at)
    SELECT id, profile_id, source, title, format, state, output, method, error, log, created_at, finished_at FROM conversions;
DROP TABLE conversions;
ALTER TABLE conversions_new RENAME TO conversions;
CREATE INDEX conversions_state ON conversions (state, id);
