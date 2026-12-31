# Brauzer sinhronizācija – protokols v1

Serveris (`src/worker.ts`, Cloudflare Worker + D1) glabā tikai šifrētus ierakstus. Visu šifrē un atšifrē ierīce
(Windows `Sync.cs`, Android `Sync.kt`). Serveris neredz ne URL, ne paroles, ne to, kurai kolekcijai ieraksts pieder.

## Atslēgas

- `K` = 32 nejauši baiti, ģenerē pirmā ierīce.
- Pārošanas kods (QR vai teksts): `BZSYNC1|<base64url(K) bez =>|<servera adrese>`.
- `acct  = hex(SHA256("bzsync-acct" || K))[0:32]` – konta id URL ceļā.
- `token = hex(HMAC-SHA256(K, "bzsync-auth"))` – `Authorization: Bearer`; serveris glabā tikai `sha256(token)`.
- `encKey = HMAC-SHA256(K, "bzsync-enc")` – AES-256-GCM atslēga.
- `macKey = HMAC-SHA256(K, "bzsync-id")`.
- `collId = hex(HMAC(macKey, "c:" + kolekcija))[0:16]`.
- `recId  = hex(HMAC(macKey, "r:" + kolekcija + "\n" + atslēga))[0:32]` – tā pati lieta visās ierīcēs dod to pašu id.
- `data = base64(nonce[12] || AES-GCM(encKey, nonce, plaintext, aad = recId) || tag[16])`.

Plaintext: `{"c": kolekcija, "k": atslēga, "t": ms UTC, "d": 0|1, "v": {...}}`. `d = 1` ir dzēsts (bez `v`).
Ierīce pārbauda, ka `recId(c, k)` sakrīt ar ieraksta id; ja ne, tas tiek ignorēts.

## API

| Metode | Ceļš | |
|---|---|---|
| GET | `/` | `{ok, service, v}` |
| POST | `/v1/:acct/push` | `{records: [{id, coll, data}]}`, līdz 500. Pirmais push izveido kontu. Atbilde `{ok, seq}` |
| GET | `/v1/:acct/pull?since=N&limit=500` | `{records: [{id, coll, seq, data}], seq, more}` |
| DELETE | `/v1/:acct` | dzēš kontu un visus ierakstus |

Katrs ieraksts saņem jaunu `seq` katrā push (pārraksta veco ar to pašu id).

## Kolekcijas

| c | atslēga | v |
|---|---|---|
| `bm` | url | `{url, title, folder: "A/B"}` (Android mapes nezina – lauks saglabājas) |
| `pw` | `host\nuser` | `{host, user, pass}` – parastais režīms |
| `s.pw` | `host\nuser` | tas pats otrajam režīmam |
| `s.ext` | `paplašinājums\natslēga` | `{x: vērtība kā JSON teksts}` – šifrēto paplašinājumu dati; tikai pievieno un maina, dzēšanu nesūta |
| `rule` | `host\nselektors` | `{host, sel}` (bez `::unlock-scroll`) |
| `tabs` | ierīces id | `{name, platform, time, tabs: [{u, t}]}` – tikai parastās cilnes, bez inkognito |
| `inbox` | nejaušs | `{to: "windows"\|"android"\|ierīces id\|"any", app: "tab"\|"Note+"\|"AniSprite", title, text, url, pageUrl, img?, ext?, from, fromDevice}` |

Inbox: saņēmējs to apstrādā (atver cilni vai ieliek `%LOCALAPPDATA%\JKapps\<App>\inbox\`) un nosūta dzēšanu (`d = 1`).
Ja lietotnes datorā nav, ieraksts paliek serverī citai ierīcei.

## Cikls

1. **Pull** no saglabātā `seq`; ieraksti ar jaunāku `t` nekā vietējā stāvoklī tiek lietoti lokāli.
2. **Diff**: katrai kolekcijai lokālais momentuzņēmums tiek salīdzināts ar stāvokli (`hash` + `t`). Jauns/mainīts → push, pazudis → dzēšana.
   Nezināmie lauki no iepriekšējās versijas tiek saglabāti (piem., Windows `folder`, sinhronizējot caur Android).
3. **Push**; tad saglabā jauno `seq`.

Stāvoklis un `K`: Windows `sync.dat` (DPAPI), Android `files/sync.dat` (Android Keystore AES-GCM).
Laiks: startā, ik ~3 min, pie loga aktivizēšanas (ne biežāk kā 30 s), un pēc pogas "Sinhronizēt tagad".

## Izvietošana

```
cd sync
node scripts/wrangler.mjs login          # lietotājs pats
node scripts/wrangler.mjs d1 create brauzer-sync   # database_id → wrangler.toml
node scripts/wrangler.mjs d1 execute brauzer-sync --remote --file schema.sql
node scripts/wrangler.mjs deploy
```

## Ierīces (no 2026-12-14)
- Katrs pieprasījums sūta galveni `X-Device: <ierīces id>` (nejaušs, 32 hex). Serveris tabulā `devices` glabā tikai: kad ierīce redzēta pirmo un pēdējo reizi un aptuveno vietu (`cf.city`, `cf.country`). IP adrese netiek glabāta. Nosaukums un platforma paliek šifrēti `tabs` ierakstā.
- `GET /v1/:acct/devices` → `{devices:[{dev,first,last,city,country,revoked}]}`.
- `DELETE /v1/:acct/devices/:dev` atzīmē ierīci kā atslēgtu. Tās pieprasījumi saņem `403 {"error":"revoked"}`, un klients pats izslēdz sinhronizāciju. Tas ir godīgo klientu atslēgšanas mehānisms. Pret nozagtu atslēgu palīdz tikai `DELETE /v1/:acct` un jauna pārošana.
- `tabs` ieraksta `v.cur = {u,t}` ir ierīces aktīvā cilne. Otra ierīce to rāda adreses joslā kā „Atvērts ierīcē …”.
- Ienākošs `inbox` ar `app:"tab"` vairs neatver cilni un nerāda paziņojumu. Tas nonāk lokālā buferī „Atsūtītās saites”, kas redzams izvēlnē (ar punktu uz izvēlnes pogas) un tukšas adreses joslas ieteikumos.
