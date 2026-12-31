<p align="center"><img src="_materials/Brauzer.svg" width="96" alt="Brauzer"></p>

# Brauzer

Privāts pārlūks **Android un Windows**, kas spēj mazliet vairāk, nekā izskatās. Android lietotne ir veidota uz sistēmas WebView (Kotlin), un APK ir tikai 2 MB; Windows lietotne izmanto WebView2 (C#/WPF) un ir pieejama kā instalētājs vai viens pārnēsājams `.exe`. Bez konta un telemetrijas – sinhronizācija starp telefonu un datoru (pēc izvēles) ir šifrēta no ierīces līdz ierīcei.

**[Paplašinājumu veikals](https://jkdizains.lv/apps/brauzer/extensions/)** · **[Lejupielādēt](https://github.com/Jazekss/Brauzer/releases/latest)** · **[Mājaslapa](https://jkdizains.lv/apps/brauzer/)**

<p align="center">
  <img src="docs/screenshots/1_main.png" width="49%" alt="Brauzer datorā">
  <img src="docs/screenshots/2_video.png" width="49%" alt="Video lejupielāde">
</p>

## Jaunumi

**Windows 0.2.39**
- **Ātrāka lejupielāde pa daļām** (Windows): failus no 10 MB lejupielādē ar vairākiem savienojumiem reizē, ja serveris to atļauj, un progresa josla katru daļu rāda savā krāsā. Ieguvums atkarīgs no servera: vislielākais tas ir tur, kur ierobežots viena savienojuma ātrums. Ja serveris to neatbalsta, lejupielāde turpinās kā parasti. Iestatījumos: izslēgts, 4 vai 8 savienojumi.
- Šādas lejupielādes var apturēt, un tās turpinās arī pēc Brauzer pārstartēšanas.
- **Inkognito lejupielādes** pazūd no saraksta, kad aizver inkognito cilnes, un vēsturē netiek ierakstītas. Paši faili paliek mapē.
- Lejupielāžu panelis ir platāks un jaunu lejupielādi parāda uzreiz, arī ja tas jau ir atvērts.

**Android 0.9.24 · Windows 0.2.38**
- **Pieteikšanās lodziņi** (Google, Facebook u.c.) atveras atsevišķā mazā logā ar vietnes adresi un paši aizveras (Windows).
- **Sīkdatņu un privātuma logus tagad apstiprina**, nevis noraida, jo bez tā dažas lapas nestrādā. Windows iestatījumos var pārslēgt atpakaļ.
- **Paroles**: ja lapai ir sava «rādīt paroli» poga, mūsējo nerāda; vietnes adresi vairs nesaglabā kā paroli; mainītās paroles saglabā pareizi.
- **Sinhronizācija**: izdzēstas grāmatzīmes un paroles vairs neatgriežas; jaunās cilnes saites ir kopīgas telefonam un datoram.
- Android – **grāmatzīmes kā datorā**: mapes, meklēšana un ikonas, «Pievienot ★» virs adreses joslas, ★ poga cilņu skatā un ieslēdzama josla augšā.
- Android – paplašinājumu veikals telefonā.
- Windows – labais klikšķis nenoņem iezīmējumu; paroles laukā ir «Kopēt paroli».

**Android 0.9.23 · Windows 0.2.37**
- **Jaunās cilnes lapa**: sveiciens, pulkstenis, debesis pēc diennakts laika un laikapstākļiem, biežāk lietotās saites (līdz 8), uzdevumi, random rats, piezīme, atskaite un taimeris.
- **Ziņas par tavām interesēm**: izvēlies tēmas vai ieraksti savus vārdus ar komatu; raksti ar attēliem tevis izvēlētajā valodā. Papildu tēmas un savus vārdus meklē Bing ziņās, bez sīkdatnēm.
- **Mūzika**: Spotify vai SoundCloud saraksts skan fonā (Android – ar pogām paziņojumā).
- **Paroles un vietņu atļaujas**: lietotāju un paroli labo vienā logā; atrašanās vieta, kamera, mikrofons u.c. – atļaut, tikai šoreiz vai bloķēt.
- Windows: blokus var bīdīt un mainīt to platumu; vidējais klikšķis atver saiti cilnē fonā.

**Windows 0.2.24**
- **Ekrāna izmēri** (Ctrl+Shift+M): atvērtā lapa kā telefonā (3 platumi), planšetē, mazā klēpjdatorā un lielā monitorā – vai dators + planšete + telefons blakus. Katrs skats ir īsts pārlūka skats ar mobilo identifikāciju un skārienu; ritināšanu un saites var sinhronizēt.
- **Izkārtojuma tēmas**: sešas Iestatījumos → Izskats, katrai gaišā un tumšā versija – Klasisks, Apaļās cilnes, Plūstošs, Peldošās kartiņas, Kontrastains, Minimālisms. Pazīstams izskats, ja nāc no cita pārlūka; savas tēmas kā JSON faili.
- **Pipete** paplašinājumam «Krāsu pipete»: lupa virs lapas, klikšķis paņem precīzu krāsu.
- Veikala paplašinājumi atjaunināti: JSON un koda formatētājs (JSON/CSS/JS/HTML), formu aizpildītājs ar 10 valstīm, lapas krātuve ar dzēšanu vienā klikšķī un pa vienam, jauns **Lapas dizainers** (savs CSS/JS katrai vietnei, vizuālais dizaina režīms, paletes pārkrāsošana, CSS eksports).
- Labojums: jaunas cilnes poga vairs nenokrīt otrā rindā tēmās ar lielākām atstarpēm.

**Windows 0.2.23**
- Paplašinājumu ikonas noklusējumā vienkāršas – tādā pašā vienkrāsainā stilā kā pārējā rīkjosla (citu paplašinājumu ikonas pelēktoņos). Krāsainās var ieslēgt paplašinājumu iestatījumos («Krāsainas paplašinājumu ikonas»).

**Windows 0.2.22**
- Atjauninājums vienmēr uz jaunāko versiju: Brauzer tieši pirms lejupielādes (un atverot paziņojumu) vēlreiz pārbauda GitHub, tāpēc vairs neuzstāda pirms vairākām stundām atrasto versiju, lai pēc tam prasītu vēlreiz.

**Android 0.9.14 · Windows 0.2.21**
- Windows: atjauninājuma poga vairs nemirgo – zaļa bultiņa ar maigu, lēni "elpojošu" zaļu spīdumu: pamanāma, bet netraucē.
- Android: jkdizains.lv atpazīst Brauzer (tikai šajā vietnē) – vairs nepiedāvā izmēģināt Brauzer, bet piedāvā Windows versiju.

**Windows 0.2.20**
- **Lejupielādēti paplašinājumi**: lejupielādējot `.zip`/`.crx` paplašinājumu, Brauzer piedāvā to pievienot (lejupielāžu sarakstā ir «Pievienot kā paplašinājumu»). Paplašinājumiem no citām vietnēm – skaidrs brīdinājums; esošais tiek aizstāts, nevis dublēts.
- Jauns pievienošanas panelis Brauzer stilā pie paplašinājumu pogas: ikona, nosaukums, versija, apraksts un avots – arī paplašinājumu veikalam.

**Windows 0.2.19**
- **Paplašinājumu veikals**: [jkdizains.lv/apps/brauzer/extensions](https://jkdizains.lv/apps/brauzer/extensions/) – uzstādīšana ar vienu klikšķi (Brauzer vienmēr vispirms pajautā un pārbauda faila SHA-256). Pirmie rīki: JSON skatītājs, krāsu pipete, fontu noteicējs, lapas krātuve (sīkdatnes/localStorage), formu aizpildītājs. Darbojas tikai tavā datorā.
- **YouTube lejupielādes poga** pie Patīk/Nepatīk (iebūvēts paplašinājums, var izslēgt): iekrāsojas un pulsē, kad video var lejupielādēt; ja YouTube bloķē, atveras lejupielādes serviss. **MP3** mūzikai (ar izpildītāja/nosaukuma tagu).
- Grāmatzīmju josla: **»** izvēlne grāmatzīmēm, kas neietilpst, pārkārtošana velkot, trūkstošās vietņu ikonas ielādē no pašas vietnes un saglabā, krāsainas vai pelēkas ikonas.
- **Sava ikona jebkurai grāmatzīmei** (SVG vai simpleicons.org), ripulīša klikšķis izvēlnēs atver fona cilnē, iestatījums grāmatzīmes atvērt jaunā cilnē.
- Dzēšot mapi, grāmatzīmes paliek mapes vietā; sarkanais **«Dzēst mapi ar visu saturu»**.
- Iekšējām lapām un ķeksīšiem izvēlnēs sava ikonu krāsa (noklusēti gaiši pelēka).

**Windows 0.2.18**
- **Instalētājs**: `Brauzer_<versija>_windows-setup_<datums>.exe` uzstāda Brauzer mapē `Program Files\JKapps\Brauzer` ar saīsni izvēlnē Sākt (un, ja vēlies, uz darbvirsmas) un parastu atinstalēšanu; portatīvais `.exe` joprojām pieejams.
- Instalētā versija atjauninās ar jauno instalētāju; Brauzer tagad ir sava programmas ikona.

**Android 0.9.13 · Windows 0.2.17**
- **Ukraiņu valoda** telefonā un datorā.
- **Mierīgāks atjauninājuma paziņojums**: neliels burbulis pie atjauninājuma pogas logu vietā (vienreiz katrai versijai), pēc tam tikai mierīgi pulsējoša poga. Ja viens atjauninājums palaists garām un iznāk nākamais, burbulis par to pasaka vēlreiz.
- Telefonā atjauninājuma punkts vairs nepazūd pēc valodas vai tēmas maiņas.

**Android 0.9.12 · Windows 0.2.16**
- **YouTube lejupielāde datorā bez servisa**: izvēlies kvalitāti (144p–2160p vai tikai audio); video un skaņa tiek apvienoti vienā MP4 bez pārkodēšanas.
- **Iebūvēts URLguard** (Windows): brīdina par krāpnieku saitēm un viltotām pieteikšanās lapām; atjaunojas pats no GitHub.
- Video reklāmām «Izlaist» tagad tiek nospiests ar īstu klikšķi/pieskārienu.
- Lejupielādes servisi: var pievienot savus, novērtēt ar 👍/👎 adreses joslā un paslēpt nestrādājošos.
- Cilnes aizvēršanas poga parādās vienmērīgi uz izgaistoša fona, garš nosaukums to vairs neaizsedz.
- Windows: iespēja katram logam sava ikona uzdevumjoslā; saites uz mājaslapu un GitHub sadaļā „Par”.

**Android 0.9.11 · Windows 0.2.14**
- **Windows versija**: cilnes ar krāsainām grupām un dalīto ekrānu, grāmatzīmju josla, vēsture, paroles (Windows DPAPI), lejupielādes, paplašinājumi, uzdevumu pārvaldnieks, lasīšanas režīms, imports no Chrome, Edge, Opera, Brave un Firefox.
- **Sinhronizācija starp telefonu un datoru**: grāmatzīmes, paroles, paslēptie elementi un atvērtās cilnes, šifrēti no ierīces līdz ierīcei (AES-256-GCM) – serveris glabā tikai nesalasāmus datus. Ierīces savieno ar QR kodu; ierīču pārvaldniekā redzama katra ierīce, un to var atslēgt.
- **Sūtīt uz ierīci**: no telefona sūtītās saites gaida datora adreses joslā (un otrādi) – bez paziņojumiem. Otrā ierīcē atvērtā lapa parādās, noklikšķinot adreses joslā.
- **Konvertētājs** (Windows, uzstādāms no [paplašinājumu veikala](https://jkdizains.lv/apps/brauzer/extensions/)): labais klikšķis uz attēla, video vai audio lapā → «Konvertēt…». Attēli: JPG, PNG, WebP, ICO, GIF, BMP, TIFF, PDF; video un audio: MP4, MP3, M4A, WAV, FLAC ar kvalitāti, izmēru un izgriešanu. Viss notiek datorā.
- **Video lejupielāde**: YouTube, Vimeo, TikTok, Instagram u.c. vietnēs lejupielādes poga atver video cobalt.tools (vai citā izvēlētā servisā). Windows versija tagad pati atrod arī audio/video failus un HLS straumes.
- **Video reklāmas**: bez skaņas, pārtītas uz beigām, «Izlaist» tiek nospiests pats; īstais YouTube video vairs netiek pārtīts kļūdas pēc.
- Grāmatzīmju ieteikumi adreses joslā pēc nosaukuma; grāmatzīmju mapes ar savām ikonām (paša SVG vai meklēšana simpleicons.org).
- Izņēmumi sīkdatņu un uznirstošo logu aizvērējam pa vietnēm.
- Telefons: pavelc adreses joslu uz sāniem, lai pārslēgtu cilnes ar kartiņu priekšskatījumu; ielādes laikā logo pelēka ekrāna vietā.
- Windows: atjauninājumu pārbaude (vienreiz logs, tad pulsējoša ikona rīkjoslā).

**0.6.0**
- 10 valodas: angļu, latviešu, lietuviešu, igauņu, ukraiņu, krievu, poļu, vācu, zviedru un norvēģu. Valoda seko sistēmai, to var mainīt Iestatījumi → Valoda.

**0.5.0**
- Pavelc lapu uz sāniem, lai ietu atpakaļ vai uz priekšu.
- Lasīšanas režīms ar **"Lasi man priekšā"**. Tas lasa latviski caur Google runas sintēzi un turpina arī ar izslēgtu ekrānu.
- **Lasīt vēlāk**: raksti saglabājas lasīšanai bezsaistē.
- **Lapu sargi**: iezīmē cenu vai sarakstu jebkurā lapā un saņem paziņojumu, kad tas mainās.
- **Datu patēriņš** pa vietnēm un mobilo datu limits mēnesī. Pie 80 % pārlūks pārslēdzas taupīgajā režīmā, pie 100 % uz tikai tekstu.
- **Ātri paslēpt**: apgriez telefonu ar ekrānu uz leju, sakrati to vai ilgi turi ciļņu pogu.
- Sīkdatņu logi tiek noraidīti automātiski, bet vecuma apstiprinājumi netiek aiztikti.

**0.4.0**
- Ciļņu režģis ar priekšskatījumiem, grupām un vilkšanu.
- Velc uz leju, lai pārlādētu.
- Jauna ikona.
- Atjauninājumu pārbaude.

**0.3.0**
- Paplašinājumi.
- Video un audio (arī HLS) lejupielāde.

**0.2.0**
- Filtru saraksti un elementu bloķētājs.
- Grāmatzīmes.
- Lēnā interneta režīmi.

## Iespējas

**Pārlūkošana**
- Cilnes ar priekšskatījumiem un krāsainām grupām. Secību maina, velkot; aizver, pavelkot uz sāniem.
- Apakšējā josla.
- Datora vai telefona skats katrai cilnei.
- Gaišā, tumšā vai sistēmas tēma.
- Velc uz leju, lai pārlādētu; velc pa labi vai pa kreisi, lai ietu atpakaļ vai uz priekšu.
- Inkognito cilnes.

**Privātums un bloķēšana**
- Iebūvēts reklāmu un izsekotāju bloķētājs ar filtru sarakstiem.
- Jebkuru elementu var paslēpt, pieskaroties tam.
- Uznirstošo logu aizvērējs.
- Sīkdatņu un privātuma logus apstiprina automātiski (Windows versijā var izvēlēties noraidīt).

**Lasīšana**
- Lasīšanas režīms ar regulējamu teksta izmēru.
- Lasīšana priekšā ar rindkopas izcelšanu un ātruma regulēšanu.
- "Lasīt vēlāk", pieejams arī bezsaistē.

**Sekošana un saglabāšana**
- Lapu sargi pārbauda lapas fonā un paziņo par izmaiņām.
- Video un audio lejupielāde, arī HLS (.m3u8), saglabā MP4.
- Lielus failus lejupielādē pa daļām ar vairākiem savienojumiem (Windows).

**Lēns vai dārgs internets**
- Taupīgais un minimālais režīms.
- Datu statistika pa vietnēm.
- Mobilo datu limits mēnesī, kas pats par sevi parūpējas.

**Otrā telpa**

Šeit ir vairāk nekā viena istaba. Tai ir sava vēsture, paroles un cilnes. Pirmajā nekas neliecina, ka tā eksistē. Ja tev tā vajadzīga, tu zināsi, kā tajā iekļūt.

---
Izstrādāja Jazekss.
