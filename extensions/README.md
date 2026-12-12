# Brauzer paplašinājumi

Paplašinājums ir `.zip` fails ar `manifest.json` saknē vai vienā virsmapē. Formāts ir vienkāršota
Chrome paplašinājumu (Manifest V3 `content_scripts`) versija, tāpēc vienkāršus satura skriptus var pārnest
bez lielām izmaiņām. Instalē no **Izvēlne → Paplašinājumi → Pievienot paplašinājumu no ierīces**.

## manifest.json

```json
{
  "id": "lv.mans.paplasinajums",
  "name": "Nosaukums",
  "version": "1.0",
  "description": "Ko tas dara",
  "author": "Autors",
  "permissions": ["media"],
  "content_scripts": [
    {
      "matches": ["*://*.delfi.lv/*"],
      "js": ["content.js"],
      "css": ["style.css"],
      "run_at": "document_end",
      "all_frames": false
    }
  ]
}
```

| Lauks | Nozīme |
|---|---|
| `id` | Unikāls, `a-z 0-9 . _ -`, 3–64 rakstzīmes. Tāds pats id = atjaunināšana. |
| `matches` | `<all_urls>`, `*://*/*`, `https://lapa.lv/*`, `*://*.lapa.lv/raksti/*` |
| `run_at` | `document_start` (pirms lapas skriptiem) vai `document_end` (pēc DOM ielādes, noklusējums) |
| `all_frames` | `true`, lai darbotos arī iframe |
| `permissions` | Brauzer atļaujas (sk. zemāk) |

Ierobežojumi: kopā līdz 5 MB. Nav `background`, `popup` un `chrome.*` API.

## brauzer API skriptā

```js
brauzer.id                 // paplašinājuma id
brauzer.send(tips, dati)   // ziņa pārlūkam
```

| Tips | Atļauja | Dati | Ko dara |
|---|---|---|---|
| `media` | `media` | `{url, kind: "video"/"audio"/"link", label}` | Pievieno failu lejupielādes pogai virs adreses joslas |

## Paraugi

- `samples/copy-unlock`: atļauj kopēt tekstu lapās, kas to bloķē.
- `app/src/main/assets/extensions/media`: iebūvētais satura lejupielādētājs.

Lai izveidotu zip: `Compress-Archive samples\copy-unlock\* copy-unlock.zip`
