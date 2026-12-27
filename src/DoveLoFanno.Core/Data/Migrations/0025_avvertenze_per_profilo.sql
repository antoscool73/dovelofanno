-- 27/12/2026: le avvertenze si accettano per profilo, la prima volta che si entra (prima: una volta per tutto il server).
-- Versione del testo accettata; 0 = mai accettate.
ALTER TABLE profiles ADD COLUMN terms_accepted INTEGER NOT NULL DEFAULT 0;
