-- 02/12/2026: registro delle azioni fatte sul server (richiesta di Antonio). Una riga per ogni richiesta all'API che cambia
-- qualcosa (POST, PUT, PATCH, DELETE), riuscita o no: quando, chi (profilo attivo sul dispositivo, se il client lo dice),
-- da dove (indirizzo e browser), che cosa (descrizione dell'endpoint e indirizzo) ed esito (codice HTTP). Mai il contenuto
-- delle richieste (password, PIN, token). Il nome del profilo si copia: il registro resta leggibile anche se il profilo
-- si cancella. Si tiene 90 giorni.
CREATE TABLE audit_log (
    id           INTEGER PRIMARY KEY,
    at           INTEGER NOT NULL,
    profile_id   INTEGER,
    profile_name TEXT NOT NULL DEFAULT '',
    ip           TEXT NOT NULL DEFAULT '',
    device       TEXT NOT NULL DEFAULT '',
    method       TEXT NOT NULL,
    path         TEXT NOT NULL,
    action       TEXT NOT NULL DEFAULT '',
    status       INTEGER NOT NULL
);
CREATE INDEX audit_log_at ON audit_log (at);
CREATE INDEX audit_log_profile ON audit_log (profile_id, at);
