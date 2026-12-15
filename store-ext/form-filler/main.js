// Formu aizpildītājs testēšanai: izvēlies valsti → aizpilda redzamos laukus ar izdomātiem, bet tai valstij ticamiem datiem
// (vārdi, adrese, pasta indekss, tālrunis, uzņēmums). Neko nenosūta; navigācijas/valodas izvēlnes neaiztiek.
(function () {
  if (window.top !== window) return;
  var T = BZX.T({
    en: { title: 'Form filler', country: 'Country', fill: 'Fill the form', again: 'New person', clear: 'Clear fields', done: 'Filled {0} fields with test data (nothing was sent)', none: 'No fields to fill on this page', cleared: 'Cleared {0} fields', who: 'Test person', note: 'Fills only visible empty fields. Menus that switch language or open pages are left alone.', only: 'Overwrite filled fields' },
    lv: { title: 'Formu aizpildītājs', country: 'Valsts', fill: 'Aizpildīt formu', again: 'Cita persona', clear: 'Notīrīt laukus', done: 'Aizpildīti {0} lauki ar testa datiem (nekas netika nosūtīts)', none: 'Šajā lapā nav aizpildāmu lauku', cleared: 'Notīrīti {0} lauki', who: 'Testa persona', note: 'Aizpilda tikai redzamos tukšos laukus. Izvēlnes, kas pārslēdz valodu vai atver lapas, netiek aiztiktas.', only: 'Pārrakstīt aizpildītos laukus' },
    ru: { title: 'Заполнитель форм', country: 'Страна', fill: 'Заполнить форму', again: 'Другой человек', clear: 'Очистить поля', done: 'Заполнено полей: {0}, тестовыми данными (ничего не отправлено)', none: 'На этой странице нет полей для заполнения', cleared: 'Очищено полей: {0}', who: 'Тестовый человек', note: 'Заполняет только видимые пустые поля. Меню, меняющие язык или открывающие страницы, не трогает.', only: 'Перезаписывать заполненные поля' },
    uk: { title: 'Заповнювач форм', country: 'Країна', fill: 'Заповнити форму', again: 'Інша особа', clear: 'Очистити поля', done: 'Заповнено полів: {0}, тестовими даними (нічого не надіслано)', none: 'На цій сторінці немає полів для заповнення', cleared: 'Очищено полів: {0}', who: 'Тестова особа', note: 'Заповнює лише видимі порожні поля. Меню, що змінюють мову чи відкривають сторінки, не чіпає.', only: 'Перезаписувати заповнені поля' },
    de: { title: 'Formularfüller', country: 'Land', fill: 'Formular ausfüllen', again: 'Andere Person', clear: 'Felder leeren', done: '{0} Felder mit Testdaten gefüllt (nichts wurde gesendet)', none: 'Auf dieser Seite gibt es keine Felder zum Ausfüllen', cleared: '{0} Felder geleert', who: 'Testperson', note: 'Füllt nur sichtbare leere Felder. Menüs, die die Sprache wechseln oder Seiten öffnen, bleiben unberührt.', only: 'Ausgefüllte Felder überschreiben' }
  });
  // Valstu dati: vārdi (v – vīr., s – siev.), uzvārdi (vīr./siev. formas, ja atšķiras), pilsētas ar indeksu, ielas, tālruņa formāts (# – cipars)
  var C = {
    LV: { n: ['Latvija', 'Latvia'], m: 'Jānis Andris Mārtiņš Pēteris Kristaps Edgars Raivis Toms Roberts Artūrs Kārlis Dāvis Ēriks Gints Valdis', f: 'Anna Laura Elīna Katrīna Līga Ilze Agnese Marta Sanita Dace Ieva Zane Evita Kristīne Baiba',
      l: 'Bērziņš/Bērziņa Kalniņš/Kalniņa Ozols/Ozola Liepiņš/Liepiņa Krūmiņš/Krūmiņa Jansons/Jansone Vītols/Vītola Zariņš/Zariņa Kļaviņš/Kļaviņa Eglītis/Eglīte Pētersons/Pētersone Kārkliņš/Kārkliņa Siliņš/Siliņa Lapsa/Lapsa Grīnbergs/Grīnberga',
      c: 'Rīga:LV-10##|Liepāja:LV-34##|Daugavpils:LV-54##|Jelgava:LV-30##|Cēsis:LV-41##|Valmiera:LV-42##|Ventspils:LV-36##|Jūrmala:LV-20##|Ogre:LV-50##|Sigulda:LV-21##',
      s: 'Brīvības iela|Elizabetes iela|Lāčplēša iela|Tērbatas iela|Skolas iela|Dzirnavu iela|Krišjāņa Barona iela|Rīgas iela|Pils iela|Raiņa bulvāris|Ozolu iela|Meža iela',
      ph: '+371 2#######', co: 'SIA|AS|IK', cw: 'Saules Koks|Baltijas Risinājumi|Dzintara Serviss|Zaļā Pļava|Ziemeļu Tehnika|Rīgas Dizains', vat: 'LV4000#######', lang: 'lv' },
    LT: { n: ['Lietuva', 'Lithuania'], m: 'Jonas Tomas Lukas Mantas Paulius Darius Andrius Mindaugas Karolis Rokas', f: 'Ieva Rūta Greta Austėja Eglė Lina Agnė Gabija Kotryna Indrė',
      l: 'Kazlauskas/Kazlauskienė Jankauskas/Jankauskienė Petrauskas/Petrauskienė Stankevičius/Stankevičienė Vasiliauskas/Vasiliauskienė Žukauskas/Žukauskienė Butkus/Butkienė Paulauskas/Paulauskienė',
      c: 'Vilnius:LT-0####|Kaunas:LT-4####|Klaipėda:LT-9####|Šiauliai:LT-7####|Panevėžys:LT-3####', s: 'Gedimino pr.|Vilniaus g.|Laisvės al.|Pilies g.|Taikos pr.|Žalgirio g.|Savanorių pr.',
      ph: '+370 6#######', co: 'UAB|AB|MB', cw: 'Baltų Sprendimai|Gintaro Paslaugos|Šiaurės Technika|Vilniaus Dizainas', vat: 'LT1000########', lang: 'lt' },
    EE: { n: ['Eesti', 'Estonia'], m: 'Martin Rasmus Markus Karl Oliver Siim Tanel Kristjan Mihkel Andres', f: 'Mari Kadri Liis Triin Laura Sofia Kertu Maarja Anu Helen',
      l: 'Tamm Saar Sepp Mägi Kask Kukk Rebane Ilves Pärn Koppel Lepik Oja', c: 'Tallinn:1####|Tartu:5####|Pärnu:8####|Narva:2####|Viljandi:7####',
      s: 'Narva mnt|Pärnu mnt|Tartu mnt|Rüütli tn|Pikk tn|Lai tn|Kalda tee|Mere pst', ph: '+372 5### ####', co: 'OÜ|AS', cw: 'Põhja Lahendused|Merevaade|Tallinna Disain|Kuldne Kala', vat: 'EE10########', lang: 'et' },
    DE: { n: ['Deutschland', 'Germany'], m: 'Lukas Leon Finn Jonas Paul Felix Maximilian Elias Noah Ben Tim Jan', f: 'Emma Mia Hannah Lea Sophie Lena Marie Anna Laura Lina Clara Johanna',
      l: 'Müller Schmidt Schneider Fischer Weber Meyer Wagner Becker Schulz Hoffmann Koch Richter Wolf Neumann', c: 'Berlin:10###|München:80###|Hamburg:20###|Köln:50###|Frankfurt am Main:60###|Leipzig:04###|Dresden:01###|Stuttgart:70###',
      s: 'Hauptstraße|Schulstraße|Bahnhofstraße|Gartenstraße|Dorfstraße|Lindenstraße|Bergstraße|Kirchstraße|Waldweg', ph: '+49 151 ########', co: 'GmbH|AG|UG', cw: 'Nordlicht|Müller & Partner|Rheintal Technik|Sonnenhof|Alpen Digital', vat: 'DE#########', lang: 'de', after: 1 },
    PL: { n: ['Polska', 'Poland'], m: 'Jan Piotr Krzysztof Tomasz Paweł Michał Jakub Mateusz Kamil Marcin', f: 'Anna Maria Katarzyna Małgorzata Agnieszka Zofia Julia Natalia Aleksandra Ewa',
      l: 'Nowak/Nowak Kowalski/Kowalska Wiśniewski/Wiśniewska Wójcik/Wójcik Kowalczyk/Kowalczyk Kamiński/Kamińska Lewandowski/Lewandowska Zieliński/Zielińska',
      c: 'Warszawa:0#-###|Kraków:3#-###|Gdańsk:80-###|Wrocław:5#-###|Poznań:6#-###|Łódź:9#-###', s: 'ul. Marszałkowska|ul. Długa|ul. Polna|ul. Leśna|ul. Słoneczna|ul. Krótka|ul. Mickiewicza',
      ph: '+48 5## ### ###', co: 'Sp. z o.o.|S.A.', cw: 'Bursztyn|Polskie Rozwiązania|Wisła Serwis|Zielony Las', vat: 'PL##########', lang: 'pl', after: 1, coAfter: 1 },
    UA: { n: ['Україна', 'Ukraine'], m: 'Олександр Андрій Дмитро Максим Іван Тарас Богдан Сергій Микола Остап', f: 'Олена Оксана Наталія Ірина Марія Софія Анна Катерина Юлія Тетяна',
      l: 'Шевченко Коваленко Бондаренко Ткаченко Кравченко Олійник Мельник Шевчук Поліщук Бойко', c: 'Київ:0####|Львів:79###|Одеса:65###|Харків:61###|Дніпро:49###|Вінниця:21###',
      s: 'вул. Хрещатик|вул. Шевченка|просп. Свободи|вул. Франка|вул. Соборна|вул. Садова', ph: '+380 67 ### ## ##', co: 'ТОВ|ПП', cw: 'Сонячний Край|Карпати Сервіс|Дніпро Технології', vat: 'UA##########', lang: 'uk' },
    GB: { n: ['United Kingdom', 'United Kingdom'], m: 'Oliver George Harry Jack Charlie Thomas James William Oscar Henry', f: 'Olivia Amelia Isla Ava Emily Sophie Grace Lily Freya Ella',
      l: 'Smith Jones Taylor Brown Williams Wilson Johnson Davies Robinson Wright Thompson Evans', c: 'London:SW1A #AA|Manchester:M# #AB|Birmingham:B# #CD|Leeds:LS# #EF|Bristol:BS# #GH|Edinburgh:EH# #JK',
      s: 'High Street|Station Road|Church Lane|Victoria Road|Park Avenue|Mill Lane|King Street', ph: '+44 7### ######', co: 'Ltd|LLP', cw: 'Northwind|Thames Digital|Oak & Hill|Bright Spark', vat: 'GB#########', lang: 'en', after: 1, numFirst: 1 },
    US: { n: ['United States', 'United States'], m: 'James Michael Robert John David William Daniel Matthew Ethan Noah', f: 'Mary Jennifer Linda Emily Olivia Emma Ava Sophia Madison Abigail',
      l: 'Smith Johnson Williams Brown Jones Garcia Miller Davis Martinez Wilson Anderson Taylor', c: 'New York:100##|Los Angeles:900##|Chicago:606##|Houston:770##|Seattle:981##|Boston:021##|Denver:802##|Austin:787##',
      st: { 'New York': 'NY', 'Los Angeles': 'CA', Chicago: 'IL', Houston: 'TX', Seattle: 'WA', Boston: 'MA', Denver: 'CO', Austin: 'TX' },
      s: 'Main St|Oak Ave|Maple St|Park Ave|Pine St|Cedar Ln|Elm St|Washington Ave', ph: '+1 (###) 555-0###', co: 'Inc.|LLC', cw: 'Blue Ridge|Acme Testing|Pioneer Labs|Summit Digital', vat: '', lang: 'en', numFirst: 1, after: 1 },
    FR: { n: ['France', 'France'], m: 'Louis Gabriel Léo Raphaël Arthur Jules Hugo Lucas Adam Paul', f: 'Jade Louise Emma Alice Chloé Léa Manon Inès Camille Lina',
      l: 'Martin Bernard Dubois Thomas Robert Richard Petit Durand Leroy Moreau Simon Laurent', c: 'Paris:750##|Lyon:6900#|Marseille:130##|Toulouse:310##|Nice:060##|Bordeaux:330##',
      s: 'rue de la Paix|avenue Victor Hugo|rue des Lilas|boulevard Voltaire|rue du Moulin|place de la République', ph: '+33 6 ## ## ## ##', co: 'SARL|SAS', cw: 'Lumière|Atelier Durand|Provence Services', vat: 'FR###########', lang: 'fr', numFirst: 1, after: 1 },
    SE: { n: ['Sverige', 'Sweden'], m: 'William Liam Noah Hugo Lucas Oliver Elias Adam Axel Erik', f: 'Alice Maja Elsa Astrid Wilma Freja Ebba Saga Olivia Ella',
      l: 'Johansson Andersson Karlsson Nilsson Eriksson Larsson Olsson Persson Svensson Lindberg', c: 'Stockholm:11# ##|Göteborg:41# ##|Malmö:21# ##|Uppsala:75# ##|Lund:22# ##',
      s: 'Storgatan|Drottninggatan|Kungsgatan|Skolgatan|Parkvägen|Strandvägen', ph: '+46 70 ### ## ##', co: 'AB|HB', cw: 'Nordljus|Skärgård Teknik|Stockholm Design', vat: 'SE##########01', lang: 'sv', after: 1 }
  };
  var TXT = {
    lv: 'Labdien! Šis ir testa ziņojums formas pārbaudei. Lūdzu, neņemiet to vērā.', lt: 'Laba diena! Tai bandomoji žinutė formos patikrinimui.', et: 'Tere! See on testsõnum vormi kontrollimiseks.',
    de: 'Guten Tag! Dies ist eine Testnachricht zur Überprüfung des Formulars.', pl: 'Dzień dobry! To jest wiadomość testowa do sprawdzenia formularza.', uk: 'Добрий день! Це тестове повідомлення для перевірки форми.',
    en: 'Hello! This is a test message for checking the form. Please ignore it.', fr: 'Bonjour ! Ceci est un message de test pour vérifier le formulaire.', sv: 'Hej! Detta är ett testmeddelande för att kontrollera formuläret.'
  };
  function pick(a) { return a[Math.floor(Math.random() * a.length)]; }
  function digits(f) { return f.replace(/#/g, function () { return Math.floor(Math.random() * 10); }); }
  function ascii(s) { return s.normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/ł/g, 'l').replace(/ß/g, 'ss').toLowerCase().replace(/[^a-z]/g, ''); }
  var TR = { а: 'a', б: 'b', в: 'v', г: 'h', ґ: 'g', д: 'd', е: 'e', є: 'ie', ж: 'zh', з: 'z', и: 'y', і: 'i', ї: 'i', й: 'i', к: 'k', л: 'l', м: 'm', н: 'n', о: 'o', п: 'p', р: 'r', с: 's', т: 't', у: 'u', ф: 'f', х: 'kh', ц: 'ts', ч: 'ch', ш: 'sh', щ: 'shch', ь: '', ю: 'iu', я: 'ia' };
  function latin(s) { return s.toLowerCase().split('').map(function (c) { return TR[c] != null ? TR[c] : c; }).join(''); }
  function person(code) {
    var c = C[code], female = Math.random() < .5;
    var fn = pick((female ? c.f : c.m).split(' ')), lp = pick(c.l.split(' ')).split('/'), ln = female && lp[1] ? lp[1] : lp[0];
    var cp = pick(c.c.split('|')), city = cp.slice(0, cp.indexOf(':')), zip = digits(cp.slice(cp.indexOf(':') + 1));
    var no = 1 + Math.floor(Math.random() * 120), street = pick(c.s.split('|'));
    var y = 1960 + Math.floor(Math.random() * 45), mo = 1 + Math.floor(Math.random() * 12), d = 1 + Math.floor(Math.random() * 28);
    var cw = pick(c.cw.split('|')), cf = pick(c.co.split('|'));
    var user = ascii(latin(fn)) + '.' + ascii(latin(ln)) + Math.floor(10 + Math.random() * 89);
    return {
      code: code, female: female, first: fn, last: ln, full: fn + ' ' + ln, user: user, email: user + '@example.com',
      phone: digits(c.ph), street: street, no: String(no), address: c.numFirst ? no + ' ' + street : street + ' ' + no, address2: (c.lang === 'lv' ? 'dz. ' : c.lang === 'de' ? 'Wohnung ' : 'Apt ') + (1 + Math.floor(Math.random() * 60)),
      city: city, zip: zip, state: c.st ? c.st[city] : '', country: c.n[0], countryEn: c.n[1],
      company: c.coAfter || c.after ? cw + ' ' + cf : cf + ' "' + cw + '"', vat: c.vat ? digits(c.vat) : '', job: { lv: 'Projektu vadītājs', de: 'Projektleiter', en: 'Project manager' }[c.lang] || 'Project manager',
      birth: y + '-' + String(mo).padStart(2, '0') + '-' + String(d).padStart(2, '0'), age: String(2026 - y), text: TXT[c.lang] || TXT.en,
      password: 'Test-' + digits('####') + '-Aa!', site: 'https://example.com'
    };
  }
  var cur = null, p = null, ctry = null;
  try { chrome.storage.local.get('ctry', function (r) { ctry = r && r.ctry; }); } catch (e) { }
  function defCountry() { if (ctry && C[ctry]) return ctry; var m = { lv: 'LV', lt: 'LT', et: 'EE', de: 'DE', pl: 'PL', uk: 'UA', fr: 'FR', sv: 'SE' }; return m[BZX.lang] || 'LV'; }
  function hint(el) { return [el.name, el.id, el.placeholder, el.autocomplete, el.getAttribute('aria-label'), el.getAttribute('data-name'), (el.labels && el.labels[0] && el.labels[0].textContent) || ''].join(' ').toLowerCase(); }
  function value(el, P) {
    var t = (el.type || 'text').toLowerCase(), h = hint(el), ac = (el.autocomplete || '').toLowerCase();
    if (t === 'email' || /e-?mail|e-pasts|epasts|courriel/.test(h)) return P.email;
    if (t === 'password') return P.password;
    if (t === 'tel' || /phone|tel|tālr|mobil|puhelin|telefon/.test(h)) return P.phone;
    if (t === 'date') return /birth|dzim|geburt|dob|born/.test(h) ? P.birth : new Date(Date.now() + 864e6).toISOString().slice(0, 10);
    if (t === 'datetime-local') return new Date(Date.now() + 864e6).toISOString().slice(0, 16);
    if (t === 'time') return '14:30';
    if (t === 'month') return P.birth.slice(0, 7);
    if (t === 'number' || t === 'range') { if (/age|vecum|alter/.test(h)) return P.age; var mn = el.min !== '' ? +el.min : 1, mx = el.max !== '' ? +el.max : mn + 9; return String(Math.floor(mn + Math.random() * (mx - mn + 1))); }
    if (t === 'url' || /website|url|mājaslap|homepage|www/.test(h)) return P.site;
    if (t === 'color') return '#' + Math.floor(Math.random() * 16777215).toString(16).padStart(6, '0');
    if (/birth|dzim|geburt|dob|bday/.test(h)) return P.birth;
    if (/vat|pvn|tax|nodok|ust|nip/.test(h)) return P.vat;
    if (/company|organi[sz]|uzņēm|firma|business|employer/.test(h)) return P.company;
    if (/job|position|amats|title|role/.test(h) && !/subject/.test(h)) return P.job;
    if (/subject|temat|tēma|betreff/.test(h)) return { lv: 'Testa ziņa', de: 'Testnachricht' }[C[P.code].lang] || 'Test message';
    if (/zip|post|pasta|plz|indeks/.test(h) || ac === 'postal-code') return P.zip;
    if (/country|valsts|land|šalis|riik|kraj|країна/.test(h) || ac === 'country-name') return P.country;
    if (/state|region|province|novads|county|apgabal/.test(h)) return P.state || P.city;
    if (/city|pilsēt|town|stadt|ort\b|miest|linn|miasto|місто|ville/.test(h) || ac === 'address-level2') return P.city;
    if (/address-line2|address2|apt|dzīvok|wohnung/.test(h)) return P.address2;
    if (/house|mājas nr|hausnummer|nr\b/.test(h)) return P.no;
    if (/street|iela|straße|strasse|addr|adres|adresse|gatv|rue/.test(h) || /street-address|address-line1/.test(ac)) return P.address;
    if (/last|uzvārd|uzvard|surname|lname|family|nachname|nom\b/.test(h) || ac === 'family-name') return P.last;
    if (/first|vārds|vards|given|fname|vorname|prénom|prenom/.test(h) || ac === 'given-name') return P.first;
    if (/user|login|lietotāj|nick/.test(h) || ac === 'username') return P.user;
    if (/name|vārd|nimi|imię|ім'я|nom/.test(h)) return P.full;
    if (el.tagName === 'TEXTAREA' || /message|comment|ziņ|koment|nachricht|notes?|description/.test(h)) return P.text;
    return P.first + ' ' + Math.floor(100 + Math.random() * 900);
  }
  function set(el, v) {
    var proto = el.tagName === 'TEXTAREA' ? HTMLTextAreaElement.prototype : el.tagName === 'SELECT' ? HTMLSelectElement.prototype : HTMLInputElement.prototype;
    var d = Object.getOwnPropertyDescriptor(proto, 'value'); d && d.set ? d.set.call(el, v) : (el.value = v); // React u.c. ievēro tikai šādi
    el.dispatchEvent(new Event('input', { bubbles: true })); el.dispatchEvent(new Event('change', { bubbles: true }));
  }
  // Izvēlnes, kuras aiztikt nedrīkst: valoda/valūta, navigācija (vērtības ir saites), lapas galvene/izvēlne
  function navSelect(el) {
    var h = hint(el);
    if (/lang|valod|locale|currency|valūt|sort|kārto|order|per.?page|view|theme/.test(h)) return true;
    if (el.closest('nav, header, [role=navigation], [role=banner]') && !el.closest('form')) return true;
    if (el.onchange || el.getAttribute('onchange')) { if (!el.form) return true; }
    return Array.prototype.some.call(el.options, function (o) { return /^(https?:|\/|\?|#)/.test(o.value); });
  }
  function fields() {
    return Array.prototype.filter.call(document.querySelectorAll('input, textarea, select'), function (el) {
      if (el.disabled || el.readOnly || !el.getClientRects().length) return false;
      var t = (el.type || '').toLowerCase();
      if (/^(hidden|submit|button|reset|image|file|search)$/.test(t)) return false;
      if (el.closest('[data-bz-keep]')) return false;
      return true;
    });
  }
  // Drošība: aizpildīšanas laikā lapa nedrīkst aiziet prom (ja tomēr mēģina, pārlūks pajautā)
  function guard() { var g = function (e) { e.preventDefault(); e.returnValue = ''; }; addEventListener('beforeunload', g, true); setTimeout(function () { removeEventListener('beforeunload', g, true); }, 2500); }
  function fill(P, overwrite) {
    guard();
    var n = 0, radios = {};
    fields().forEach(function (el) {
      var t = (el.type || '').toLowerCase();
      if (el.tagName === 'SELECT') {
        if (navSelect(el) || (!overwrite && el.selectedIndex > 0)) return;
        var opts = Array.prototype.filter.call(el.options, function (o) { return !o.disabled && o.value && !/^(-|choose|select|izvēl)/i.test(o.textContent.trim()); });
        if (!opts.length) return;
        var h = hint(el), want = /country|valsts|land/.test(h) ? [P.code, P.country, P.countryEn] : /state|region/.test(h) && P.state ? [P.state] : null, o = null;
        if (want) o = opts.filter(function (x) { return want.some(function (w) { return w && (x.value.toUpperCase() === w.toUpperCase() || x.textContent.trim().toLowerCase() === w.toLowerCase()); }); })[0];
        set(el, (o || pick(opts)).value); n++; return;
      }
      if (t === 'checkbox') { if (!el.checked && (el.required || /agree|terms|piekrīt|noteikum|consent|accept/.test(hint(el)))) { el.checked = true; el.dispatchEvent(new Event('change', { bubbles: true })); } n++; return; }
      if (t === 'radio') { if (!radios[el.name]) { radios[el.name] = 1; var g = Array.prototype.slice.call(document.querySelectorAll('input[type=radio][name="' + CSS.escape(el.name) + '"]')); if (!g.some(function (r) { return r.checked; }) || overwrite) { var r = pick(g); r.checked = true; r.dispatchEvent(new Event('change', { bubbles: true })); } n++; } return; }
      if (!overwrite && el.value && el.value.length) return;
      set(el, value(el, P)); n++;
    });
    BZX.toast(n ? T('done').replace('{0}', n) : T('none'), 2600);
  }
  function clearAll() {
    var n = 0;
    fields().forEach(function (el) { var t = (el.type || '').toLowerCase(); if (el.tagName === 'SELECT' || t === 'checkbox' || t === 'radio' || t === 'color' || t === 'range') return; if (el.value) { set(el, ''); n++; } });
    BZX.toast(T('cleared').replace('{0}', n));
  }
  function open() {
    if (p) { p.close(); return; }
    p = BZX.panel(T('title'), function () { p = null; }, { w: '340px' });
    var b = p.body, code = defCountry();
    var row = BZX.el('div', 'row'); row.appendChild(BZX.el('span', 'm', T('country')));
    var sel = BZX.el('select'); sel.style.flex = '1';
    Object.keys(C).forEach(function (k) { var o = BZX.el('option', '', C[k].n[0] + (C[k].n[0] !== C[k].n[1] ? ' · ' + C[k].n[1] : '')); o.value = k; sel.appendChild(o); });
    sel.value = code; row.appendChild(sel); b.appendChild(row);
    var card = BZX.el('div'); card.style.cssText = 'background:#1c1c20;border:1px solid #36363e;border-radius:8px;padding:8px 10px;margin:8px 0;line-height:1.55;font-size:12.5px';
    b.appendChild(card);
    var ow = BZX.el('label', 'row m'); var cb = BZX.el('input'); cb.type = 'checkbox'; cb.style.width = 'auto'; ow.appendChild(cb); ow.appendChild(document.createTextNode(T('only'))); b.appendChild(ow);
    var btns = BZX.el('div', 'row'); btns.style.flexWrap = 'wrap';
    var bf = BZX.el('button', 'k a', T('fill')), ba = BZX.el('button', 'k', '↻ ' + T('again')), bc = BZX.el('button', 'k', T('clear'));
    [bf, ba, bc].forEach(function (x) { btns.appendChild(x); }); b.appendChild(btns);
    var nt = BZX.el('div', 'm', T('note')); nt.style.marginTop = '8px'; b.appendChild(nt);
    function draw() {
      card.textContent = '';
      [['', T('who')], ['b', cur.full], ['', cur.email], ['', cur.phone], ['', cur.address + ', ' + cur.zip + ' ' + cur.city + (cur.state ? ', ' + cur.state : '')], ['', cur.company], ['', cur.birth]].forEach(function (x, i) {
        var d = BZX.el(x[0] || 'div', i === 0 ? 'm' : '', x[1]); d.style.display = 'block'; card.appendChild(d);
      });
    }
    function newPerson() { cur = person(sel.value); draw(); }
    newPerson();
    sel.onchange = function () { try { chrome.storage.local.set({ ctry: sel.value }); } catch (e) { } ctry = sel.value; newPerson(); };
    ba.onclick = newPerson;
    bf.onclick = function () { fill(cur, cb.checked); };
    bc.onclick = clearAll;
  }
  BZX.onAction('form-filler', open);
})();
