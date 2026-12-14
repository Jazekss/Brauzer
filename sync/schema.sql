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
-- Ierīces: tikai nejaušs ierīces id, kad pirmo/pēdējo reizi redzēta un aptuvena vieta (Cloudflare pēc IP; IP netiek glabāta).
-- Nosaukums un platforma glabājas šifrēti (tabs ierakstā) – serveris tos neredz.
CREATE TABLE IF NOT EXISTS devices (
  acct TEXT NOT NULL,
  dev TEXT NOT NULL,
  first INTEGER NOT NULL,
  last INTEGER NOT NULL,
  city TEXT NOT NULL DEFAULT '',
  country TEXT NOT NULL DEFAULT '',
  revoked INTEGER NOT NULL DEFAULT 0,
  PRIMARY KEY (acct, dev)
);
