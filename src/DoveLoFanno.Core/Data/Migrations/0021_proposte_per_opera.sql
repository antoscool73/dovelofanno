-- 08/12/2026: le proposte notificate si ricordano per opera ('L:w<id opera>'), non più per passaggio ('L:<id>@<inizio>'):
-- la replica della settimana dopo veniva notificata di nuovo (segnalato da Antonio). Le chiavi vecchie diventano una per
-- opera, con la data dell'ultima notifica, così dopo l'aggiornamento non riparte una raffica di proposte già viste.
INSERT OR IGNORE INTO proposals_seen (profile_id, key, seen_at)
SELECT profile_id, 'L:w' || substr(key, 3, instr(key, '@') - 3), max(seen_at)
FROM proposals_seen
WHERE key GLOB 'L:[0-9]*@*'
GROUP BY profile_id, substr(key, 3, instr(key, '@') - 3);

DELETE FROM proposals_seen WHERE key GLOB 'L:[0-9]*@*';
