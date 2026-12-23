-- 23/12/2026: il CHECK sul tipo ammetteva solo recording, alert, proposals e system. I tipi aggiunti dopo (series, library,
-- disk) venivano rifiutati: a fine conversione o copia per il browser l'errore fermava il server. Il CHECK si toglie: i
-- tipi li decide il codice (NotifyPrefs.Kinds) e quelli sconosciuti passano sempre.
CREATE TABLE notifications_new (
    id          INTEGER PRIMARY KEY,
    profile_id  INTEGER REFERENCES profiles (id) ON DELETE CASCADE,
    kind        TEXT    NOT NULL,
    title       TEXT    NOT NULL,
    text        TEXT    NOT NULL DEFAULT '',
    link        TEXT    NOT NULL DEFAULT '',
    created_at  INTEGER NOT NULL
);
INSERT INTO notifications_new (id, profile_id, kind, title, text, link, created_at)
    SELECT id, profile_id, kind, title, text, link, created_at FROM notifications;
DROP TABLE notifications;
ALTER TABLE notifications_new RENAME TO notifications;
CREATE INDEX notifications_profile ON notifications (profile_id, id);
