# JKapps vienotais dizains (Windows lietotnes)

Avots: `WinXplorer/src/WinXplorer/Themes/Styles.xaml` → pārnests uz `Brauzer/windows/Brauzer/Themes/Controls.xaml`.
Jaunām lietotnēm kopē `Controls.xaml` un saskaņo krāsu atslēgas (zemāk).

## Krāsas (DynamicResource, gaišā + tumšā tēma, maināmas lidojumā)
| Atslēga | Lietojums |
|---|---|
| `Bg` | loga / lapas fons |
| `Bar` | virsraksta josla, sānu josla |
| `TabActive` | aktīvā cilne, rīkjoslas fons |
| `Field` | ievades lauki, meklēšana |
| `Hover` / `Selected` | virs peles / izvēlēts |
| `Popup` | izvēlnes, uznirstošie logi, kartes (`Card`) |
| `Text` / `Dim` | galvenais / sekundārais teksts |
| `Divider` | līnijas, rāmji |
| `Accent` / `AccentFg` | zilā akcentkrāsa un teksts uz tās |
| `Danger` | dzēšana, kļūdas |
| `Incognito` | (Brauzer) inkognito violetā |

## Burti un ikonas
- Teksts: `Segoe UI Variable Text, Segoe UI`, 13 px; virsraksti 24–26 px SemiBold; sadaļu virsraksti 15 px SemiBold.
- Ikonas: `Segoe Fluent Icons` (rezerve `Segoe MDL2 Assets`), 13–16 px.

## Vadīklas (stili `Controls.xaml`)
- `Btn` (parasta poga), `AccentBtn` (galvenā darbība), `LinkBtn` (teksta saite), `IconBtn` (tikai ikona).
- `InputBox` – lauks ar akcentkrāsas līniju fokusā.
- `Switch` – Windows 11 slēdzis visiem ieslēgt/izslēgt iestatījumiem (nevis CheckBox).
- `Chip` – izvēle no 2–4 variantiem (tēma, režīms).
- `TopTab` – augšējās teksta cilnes ar akcentsvītru (kā Opera GX iestatījumos).
- `NavItem` – sānu izvēlnes punkts ar akcenta "pilīti" kreisajā malā.
- `Card` – noapaļota karte (radius 10) ar rindām, starp rindām plānas līnijas.
- ComboBox, CheckBox, ScrollBar (plāns), ToolTip, ContextMenu/MenuItem – implicīti stili tēmas krāsās.

## Izkārtojuma likumi
1. Iestatījumi ir **iekšēja lapa/cilne** lietotnes logā, nevis atsevišķs modāls logs (logu var brīvi pārvietot).
2. Iestatījumu lapa: augšā teksta cilnes, kreisajā pusē sadaļas + meklēšana, labajā kartes ar rindām
   "virsraksts + paskaidrojums | vadīkla labajā malā".
3. Nekādu standarta balto Windows dialogu: arī apstiprinājumi un teksta ievade – tēmas krāsās, bez Windows rāmja.
4. Uznirstošie paneļi (lejupielādes, paplašinājumi) – noapaļoti (12), ēna, max viens atvērts.
5. Pirmajā palaišanā – ceļvedis (sistēmas pārbaude, valoda pēc sistēmas, tēma, mapes), vēlāk atkārtojams no iestatījumiem.
6. Katrā lietotnē – atjauninājuma indikators (sk. skill `app-release`).
