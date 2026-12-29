-- 29/12/2026: le piattaforme dedotte dalla data di uscita erano sbagliate per i film di anni fa ("Vi presento Joe Black" come
-- originale Netflix). Si tolgono tutte e i dettagli di quei titoli si riscaricano con la regola nuova.
UPDATE works SET details_at = NULL WHERE id IN (SELECT work_id FROM availability WHERE source = 'release');
DELETE FROM availability WHERE source = 'release';
