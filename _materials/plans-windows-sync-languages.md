# Brauzer – plāns: valodas, Windows versija, sinhronizācija

Lietotāja piezīmes (2026-12-12), sakārtotas.

## Valodas (abām versijām)
Tās pašas 9 valodas, kas ir WinXplorer: en, lv, de, et, lt, nb, pl, ru, sv.
- Valoda pēc sistēmas valodas; maināma iestatījumos (no/nn → nb).
- Daudzskaitļa formas kā WinXplorer `Loc.cs` (lv, lt, ru, pl).

## Windows versija
1. **Saderība:** Windows 10 un 11. Windows 7/8 – skatīt "Ierobežojums" zemāk.
2. **Cilnes:**
   1. **Piespraušana.** Piespraustā cilne pārvietojas pa kreisi, uzreiz aiz iepriekšējās piespraustās.
   2. **Grupas**, kā citos pārlūkos:
      - grupu var izvērst un sakļaut;
      - grupai var mainīt fona krāsu: grupas etiķete ir piesātinātā krāsā, pašas cilnes – blāvākā.
   3. **Apklusināt cilni** (mute).
   4. **Logo izvēlne** pašā augšējā kreisajā stūrī. Tā atbild par augšējo joslu:
      - var ieslēgt **otru ciļņu rindu**;
      - cilnes un grupas var vilkt starp rindām.
3. **Viegls pārlūks vājiem datoriem:**
   - Instalējot (un vēlāk) nosaka datora jaudu un iesaka, kuras funkcijas atslēgt, lai mazinātu slodzi.
   - **Iekšējais uzdevumu pārvaldnieks** logo izvēlnē:
     - kura cilne patērē cik atmiņas un procesora;
     - poga aizvērt vai iemidzināt cilni.
   - Ja cilnes kļūst par smagām, pie logo pulsē **sarkans burbulis**: "cilnes patērē X no Y, aizver kādu, lai paātrinātu".
   - Logo izvēlnē ir arī ātrie izskata, funkcionalitātes un veiktspējas iestatījumi.
4. Pārējais kā citiem pārlūkiem, plus mūsu funkcijas:
   - slepenais režīms (sinhronizējas ar telefonu);
   - bloķētājs;
   - lasīšana priekšā;
   - lapu sargi;
   - u.c.
5. **Instalēšana** pēc JKapps shēmas:
   - programma: `C:\Program Files\JKapps\Brauzer`;
   - dati: `%LOCALAPPDATA%\JKapps\Brauzer`.
6. **Panika uz klaviatūras:** ja ~150 ms laikā nospiesti 5 vai vairāk taustiņi ("plauksta uz klaviatūras"), pārlūks pārslēdzas.

### Ierobežojums: Windows 7/8
WebView2 un mūsdienu Chromium (no v110, 2023) Windows 7/8/8.1 vairs neatbalsta, un drošības labojumus tie nesaņem. Uz Win7/8 varētu darboties tikai "iesaldēts" vecs dzinējs, piemēram, CEF 109, bez drošības atjauninājumiem. Bankām un parolēm tas nav droši.

Ieteikums: atbalstīt Win10/11. Ja Win7/8 tomēr vajag, tad tikai atsevišķa "Legacy" versija ar brīdinājumu.

## Sinhronizācija (dators ↔ telefons)
Plāns: Cloudflare Worker, E2E šifrēta, ietver arī slepeno režīmu.

Ātrums:
- Ja abas ierīces ir atvērtas: ~1 s (WebSocket / Durable Objects).
- Ja telefons ir aizvērts: dati pienāk brīdī, kad pārlūku atver (<0,5 s). Tūlītējam paziņojumam bez atvēršanas vajadzētu Google FCM, ko pagaidām neplānojam.

**"No otras ierīces"** (kā Brave):
- Pēdējā atvērtā vai nokopētā saite no otras ierīces kļūst par pirmo ieteikumu adreses joslā, ja tā ir nesenāka par ~30 min.
- Datorā: var sekot starpliktuvei arī fonā.
- Android: starpliktuve ir pieejama tikai tad, kad Brauzer ir atvērts. Tāpēc nokopētas saites paņem brīdī, kad pārlūku atver, un vienmēr sinhronizē saites, kas nokopētas pašā Brauzer.

## Windows rīkjosla (precizēts 2026-12-12)
- Josla: atpakaļ, uz priekšu, pārlādēt, adreses josla, piespraustie paplašinājumi, paplašinājumu poga, pašā labajā malā izvēlne (opcijas).
- **Paplašinājumu izvēlne:** katram paplašinājumam ieslēgt/izslēgt slēdzis (izslēgts nedarbojas un netērē resursus) un piespraust joslai.
- **Logo izvēlne** (augšā pa kreisi):
  - uzdevumu pārvaldnieks (cilnes, patēriņš, aizvērt vai iemidzināt);
  - ķeksis "rādīt joslā patēriņu": CPU, RAM, GPU, disks – kompakts indikators rīkjoslā;
  - otra ciļņu rinda;
  - ātrie izskata un veiktspējas iestatījumi.
- Papildu funkcijas, ko var neinstalēt (atsevišķi paplašinājumi), lai pārlūks paliek viegls.

## Idejas rītdienai
1. **Rīki dizaineriem un web izstrādātājiem** (paplašinājumi datoram), piemēram:
   - krāsu pipete un palete no lapas;
   - fontu noteicējs;
   - lineāls un atstarpju mērītājs;
   - režģa pārklājums;
   - ekrāna izmēru (responsive) priekšskatījums;
   - CSS un elementu pārbaudītājs;
   - attēlu un SVG eksports;
   - salīdzināšana ar dizaina maketu (pārklāt PNG ar caurspīdīgumu).
2. **JKapps sasaiste:**
   - Brauzer → Note+: iezīmē tekstu (ar attēliem vai bez) → "Saglabāt Note+" → izvēlas esošu piezīmi vai jaunu (nosaukums = lapas nosaukums, ikona = vietnes favicon, plus avota saite).
   - Vēlāk → AniSprite.
   - Kopīgs "JKapps" saskarnes formāts, lai lietotnes strādā gan atsevišķi, gan kopā.

## Brauzer → Note+ (lietotāja precizējums 2026-12-13)
- Ceļš: telefona Brauzer "Saglabāt Note+" → E2E sinhronizācija (Cloudflare Worker rinda glabājas, kamēr dators izslēgts) → datora Brauzer → Note+.
- Var nosūtīt vairākus; kad dators ieslēgts, datora Brauzer tos pievieno Note+ AUTOMĀTISKI, Note+ logu neatverot.
- Datora Brauzer parāda paziņojumu: "Pievienoti Note+: N ieraksti (nosaukumi)" (+ Atsaukt / Atvērt).
- Tehniski: datora Brauzer raksta Note+ mapē `%LOCALAPPDATA%\JKapps\Note+\inbox\*.jkclip`; Note+ tos pievieno klusi (startā un, kamēr atvērts, uzreiz), lai nepārrakstītu atvērtas piezīmes.
- Mērķa piezīme: pēc noklusējuma jauna piezīme lapai (nosaukums = lapas virsraksts, ikona = favicon, avota saite) vai esoša – telefonā izvēle no Note+ piezīmju saraksta, ko sinhronizē no datora.
- Atkarīgs no: Windows Brauzer + sinhronizācija. Telefona daļu (iezīmēšana + rinda "Gaida datoru: N") var uztaisīt jau iepriekš.
- Note+ pusē: izgriezumi nonāk atsevišķā kategorijā **"Brauzer"**; ja tādas nav, Note+ to izveido pats. Esošās kategorijas netiek aiztiktas; kartītēm jau ir izveides datums (lietotājs to jau izveidoja manuāli 2026-12-13).
- Nova (failu pārvaldnieks + Nova Transfer) – rezerves ceļš failu/APK pārsūtīšanai, ne Note+ integrācijai.
