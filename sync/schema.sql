-- Brauzer sinhronizācija. Serveris glabā TIKAI šifrētus ierakstus: ne saturu, ne kolekciju nosaukumus tas neredz.
CREATE TABLE IF NOT EXISTS accounts (
  id TEXT PRIMARY KEY,          -- konta id (atvasināts no sinhronizācijas atslēgas ierīcē)
  auth TEXT NOT NULL,           -- SHA-256 no piekļuves tokena
  seq INTEGER NOT NULL DEFAULT 0,
  created INTEGER NOT NULL,
  seen INTEGER NOT NULL,
  bytes INTEGER NOT NULL DEFAULT 0
);
CREATE TABLE IF NOT EXISTS records (
  acct TEXT NOT NULL,
  id TEXT NOT NULL,             -- ieraksta id (HMAC – serverim nav nozīmes)
  coll TEXT NOT NULL,           -- kolekcijas id (HMAC)
  seq INTEGER NOT NULL,
  data TEXT NOT NULL,           -- AES-256-GCM, base64
  PRIMARY KEY (acct, id)
);
CREATE INDEX IF NOT EXISTS records_seq ON records (acct, seq);
