# Brauzer tēmu paketes (formāts 1)

Katra tēma ir viens JSON fails. Iebūvētās atrodas šeit (kopējas uz `themes\` blakus exe);
lietotāja/veikala tēmas – `%LOCALAPPDATA%\JKapps\Brauzer\themes\*.json` (tāds pats `id` aizstāj iebūvēto).

- `id` – unikāls (a–z, 0–9, `-`), `order` – kārtība izvēlē.
- `name`, `desc` – teksts latviski (tulko `i18n-win`) vai objekts pa valodām: `{"lv": "…", "en": "…"}`.
- `metrics` – izkārtojums: `tabShape` (`tab` – augšējie stūri, savienota ar rīkjoslu; `card` – kartiņa ar atstarpi;
  `pill` – kapsula; `cut` – izgriezums: aktīvā cilne dziļāk, zem pārlūka virsmas), `tabRadius`, `tabHeight`, `tabGap`, `tabLift` (atstarpe zem cilnes), `tabTop`,
  `activeLine` (`none` / `top` / `bottom`), `toolbarPad`, `addressHeight`, `addressRadius`, `addressBorder`,
  `buttonWidth`, `buttonHeight`, `buttonRadius`. Trūkstošās vērtības – kā «Klasisks».
- `light`, `dark` – krāsas (`#RRGGBB` vai `#AARRGGBB`): Bg, Bar, TabActive, Toolbar, Hover, Field, Text, Dim, Divider,
  Accent, AccentFg, Popup, Selected, ScrollThumb, Incognito, Danger, Icon. Trūkstošās – no Brauzer gaišās/tumšās tēmas;
  `Toolbar` pēc noklusējuma = `TabActive`.

Tēmās nav citu pārlūku logotipu, ikonu vai zīmolu grafikas – tikai krāsas un izmēri.
