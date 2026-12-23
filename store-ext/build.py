"""Būvē Brauzer veikala paplašinājumus: dist/<id>/ (nepakots), dist/<id>-<ver>.zip un dist/extensions.json mājaslapai.
Lietošana:  python store-ext/build.py [id …]   (Windows; ikonām vajag PowerShell + WPF)"""
import json, os, shutil, subprocess, zipfile, hashlib
ROOT = os.path.dirname(os.path.abspath(__file__))
DIST = os.path.join(ROOT, 'dist')
LANGS = ['en', 'lv', 'ru', 'uk', 'de']
EXTS = [
  dict(id='json-viewer', version='1.1.1', glyph='E943', color='#2E8B57', run_at='document_end', action=True, js=['fmt.js'],
       name=dict(en='JSON & Code Formatter', lv='JSON un koda formatētājs', ru='JSON и форматирование кода', uk='JSON і форматування коду', de='JSON- & Code-Formatierer'),
       desc=dict(en='Paste JSON, CSS, JavaScript or HTML and get it neatly formatted (or minified) with one-click copy. Raw JSON pages become a collapsible tree.',
                 lv='Ielīmē JSON, CSS, JavaScript vai HTML un saņem glīti formatētu (vai saspiestu) kodu ar kopēšanu vienā klikšķī. JSON lapas kļūst par sakļaujamu koku.',
                 ru='Вставьте JSON, CSS, JavaScript или HTML – получите аккуратно отформатированный (или сжатый) код с копированием в один щелчок. JSON-страницы становятся деревом.',
                 uk='Вставте JSON, CSS, JavaScript або HTML – отримайте охайно відформатований (або стиснений) код із копіюванням в один клік. JSON-сторінки стають деревом.',
                 de='JSON, CSS, JavaScript oder HTML einfügen und sauber formatiert (oder minimiert) mit Ein-Klick-Kopieren erhalten. Rohe JSON-Seiten werden zum Baum.')),
  dict(id='color-picker', version='1.1.1', glyph='E790', color='#D9468F', run_at='document_idle', action=True,
       name=dict(en='Color Picker', lv='Krāsu pipete', ru='Пипетка цвета', uk='Піпетка кольору', de='Farbpipette'),
       desc=dict(en='Pick any color on the screen, copy HEX/RGB/HSL and see the page palette.',
                 lv='Paņem jebkuru krāsu ekrānā, nokopē HEX/RGB/HSL un parāda lapas krāsu paleti.',
                 ru='Берёт любой цвет на экране, копирует HEX/RGB/HSL и показывает палитру страницы.',
                 uk='Бере будь-який колір на екрані, копіює HEX/RGB/HSL і показує палітру сторінки.',
                 de='Nimmt jede Farbe auf dem Bildschirm auf, kopiert HEX/RGB/HSL und zeigt die Seitenpalette.')),
  dict(id='font-inspector', version='1.0.2', glyph='E8D2', color='#6B5BD6', run_at='document_idle', action=True,
       name=dict(en='Font Inspector', lv='Fontu noteicējs', ru='Определитель шрифтов', uk='Визначник шрифтів', de='Schrift-Inspektor'),
       desc=dict(en='Hover over text to see the font, size, weight, line height and color; click to copy the CSS.',
                 lv='Uzbrauc uz teksta un redzi fontu, izmēru, biezumu, rindas augstumu un krāsu; klikšķis nokopē CSS.',
                 ru='Наведите на текст – шрифт, размер, насыщенность, высота строки и цвет; щелчок копирует CSS.',
                 uk='Наведіть на текст – шрифт, розмір, товщина, висота рядка й колір; клацання копіює CSS.',
                 de='Über Text fahren zeigt Schrift, Größe, Stärke, Zeilenhöhe und Farbe; Klick kopiert das CSS.')),
  dict(id='page-storage', version='1.2.0', glyph='E8B7', color='#C9802C', run_at='document_idle', action=True,
       name=dict(en='Page Storage', lv='Lapas krātuve', ru='Хранилище страницы', uk='Сховище сторінки', de='Seitenspeicher'),
       desc=dict(en='View, edit, add and delete the page\'s cookies, localStorage and sessionStorage; export as JSON.',
                 lv='Apskati, labo, pievieno un dzēs lapas sīkdatnes, localStorage un sessionStorage; eksports JSON.',
                 ru='Просмотр, правка, добавление и удаление cookies, localStorage и sessionStorage страницы; экспорт в JSON.',
                 uk='Перегляд, редагування, додавання й видалення cookies, localStorage і sessionStorage сторінки; експорт у JSON.',
                 de='Cookies, localStorage und sessionStorage der Seite ansehen, bearbeiten, hinzufügen und löschen; JSON-Export.')),
  dict(id='form-filler', version='1.1.1', glyph='E70F', color='#1A8CFF', run_at='document_idle', action=True,
       name=dict(en='Form Filler', lv='Formu aizpildītājs', ru='Заполнитель форм', uk='Заповнювач форм', de='Formularfüller'),
       desc=dict(en='Fills visible form fields with realistic test data for the country you choose (10 countries: names, address, postcode, phone, company). Sends nothing.',
                 lv='Aizpilda redzamos formas laukus ar ticamiem testa datiem izvēlētajai valstij (10 valstis: vārds, adrese, indekss, tālrunis, uzņēmums). Neko nenosūta.',
                 ru='Заполняет видимые поля формы правдоподобными тестовыми данными выбранной страны (10 стран: имя, адрес, индекс, телефон, компания). Ничего не отправляет.',
                 uk='Заповнює видимі поля форми правдоподібними тестовими даними обраної країни (10 країн: ім’я, адреса, індекс, телефон, компанія). Нічого не надсилає.',
                 de='Füllt sichtbare Formularfelder mit realistischen Testdaten für das gewählte Land (10 Länder: Name, Adresse, PLZ, Telefon, Firma). Sendet nichts.')),
  dict(id='page-designer', version='1.1.0', glyph='E771', color='#0FA3A3', run_at='document_start', action=True, js=['json-viewer/fmt.js'],
       name=dict(en='Page Designer', lv='Lapas dizainers', ru='Дизайнер страниц', uk='Дизайнер сторінок', de='Seitendesigner'),
       desc=dict(en='Your own CSS and JavaScript for any site, applied automatically. Design mode: click an element and change colours, spacing, fonts and radius; recolour the whole page palette at once; copy, save or download the changes as CSS.',
                 lv='Savs CSS un JavaScript jebkurai vietnei – piemērojas automātiski. Dizaina režīms: klikšķini uz elementa un maini krāsas, atstarpes, fontus, noapaļojumu; pārkrāso visas lapas paleti uzreiz; izmaiņas nokopē, saglabā vai lejupielādē kā CSS.',
                 ru='Собственные CSS и JavaScript для любого сайта – применяются автоматически. Режим дизайна: щёлкните элемент и меняйте цвета, отступы, шрифты, скругления; перекрашивайте всю палитру страницы сразу; копируйте, сохраняйте или скачивайте изменения как CSS.',
                 uk='Власні CSS і JavaScript для будь-якого сайту – застосовуються автоматично. Режим дизайну: клацніть елемент і змінюйте кольори, відступи, шрифти, заокруглення; перефарбовуйте всю палітру сторінки одразу; копіюйте, зберігайте або завантажуйте зміни як CSS.',
                 de='Eigenes CSS und JavaScript für jede Website, automatisch angewendet. Designmodus: Element anklicken und Farben, Abstände, Schriften und Radien ändern; die ganze Seitenpalette auf einmal umfärben; Änderungen als CSS kopieren, speichern oder herunterladen.')),
  # Brauzer modulis (C#): pirms tam store-ext/converter/build.ps1
  dict(id='converter', version='1.0.0', glyph='E8AB', color='#14B8A6', module='converter/out/Brauzer.Converter.dll', min='0.2.35',
       name=dict(en='Converter', lv='Konvertētājs', ru='Конвертер', uk='Конвертер', de='Konverter'),
       desc=dict(en='Right-click an image, video or audio on a page → “Convert…”. Images to JPG, PNG, WebP, ICO, GIF, BMP, TIFF, PDF; video and audio to MP4, MP3, M4A, WAV, FLAC with quality and trimming. Everything happens on your computer.',
                 lv='Labais klikšķis uz attēla, video vai audio lapā → «Konvertēt…». Attēlus uz JPG, PNG, WebP, ICO, GIF, BMP, TIFF, PDF; video un audio uz MP4, MP3, M4A, WAV, FLAC ar kvalitātes izvēli un izgriešanu. Viss notiek tavā datorā.',
                 ru='Правый клик по изображению, видео или аудио на странице → «Конвертировать…». Изображения в JPG, PNG, WebP, ICO, GIF, BMP, TIFF, PDF; видео и аудио в MP4, MP3, M4A, WAV, FLAC с выбором качества и обрезкой. Всё происходит на вашем компьютере.',
                 uk='Правий клік на зображенні, відео чи аудіо на сторінці → «Конвертувати…». Зображення в JPG, PNG, WebP, ICO, GIF, BMP, TIFF, PDF; відео та аудіо в MP4, MP3, M4A, WAV, FLAC з вибором якості та обрізанням. Усе відбувається на вашому комп’ютері.',
                 de='Rechtsklick auf Bild, Video oder Audio auf einer Seite → „Konvertieren…“. Bilder in JPG, PNG, WebP, ICO, GIF, BMP, TIFF, PDF; Video und Audio in MP4, MP3, M4A, WAV, FLAC mit Qualitätswahl und Zuschnitt. Alles geschieht auf deinem Computer.')),
]

def build(e):
    d = os.path.join(DIST, e['id'])
    shutil.rmtree(d, ignore_errors=True); os.makedirs(d)
    mod = e.get('module')
    if mod: shutil.copy(os.path.join(ROOT, mod), d)
    for f in () if mod else ('common.js', 'background.js'): shutil.copy(os.path.join(ROOT, '_common', f), d)
    # js: faila nosaukums paplašinājuma mapē vai ceļš no store-ext (kopīga bibliotēka, piem. json-viewer/fmt.js)
    for f in [] if mod else e.get('js', []) + ['main.js']: shutil.copy(os.path.join(ROOT, f) if '/' in f else os.path.join(ROOT, e['id'], f), d)
    for l in LANGS:
        os.makedirs(os.path.join(d, '_locales', l))
        json.dump({'name': {'message': e['name'][l]}, 'desc': {'message': e['desc'][l]}},
                  open(os.path.join(d, '_locales', l, 'messages.json'), 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    subprocess.run(['powershell.exe', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', os.path.join(ROOT, 'icon.ps1'), e['glyph'], e['color'], d], check=True)
    icons = {str(s): f'icon{s}.png' for s in (16, 32, 48, 128)}
    m = {'manifest_version': 3, 'name': '__MSG_name__', 'description': '__MSG_desc__', 'version': e['version'], 'default_locale': 'en',
         'author': 'JKdizains', 'homepage_url': 'https://jkdizains.lv/apps/brauzer/extensions', 'icons': icons,
         'action': {'default_title': '__MSG_name__', 'default_icon': icons},
         'background': {'service_worker': 'background.js'},
         'permissions': ['storage'],
         'content_scripts': [] if mod else [{'matches': ['<all_urls>'], 'js': ['common.js'] + [os.path.basename(f) for f in e.get('js', [])] + ['main.js'], 'run_at': e.get('run_at', 'document_idle')}],
         # Brauzer: pogas klikšķis nosūta lapai {bzExtAction: id} (fona skripts tur nav vajadzīgs)
         'brauzer_action': e['id'], 'brauzer_glyph': chr(int(e['glyph'], 16))}
    if mod: # tikai Brauzer (Windows); lapās neko nedara
        for k in ('background', 'permissions', 'content_scripts'): m.pop(k)
        m['brauzer_min'] = e['min']
    json.dump(m, open(os.path.join(d, 'manifest.json'), 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    z = os.path.join(DIST, f"{e['id']}-{e['version']}.zip")
    with zipfile.ZipFile(z, 'w', zipfile.ZIP_DEFLATED) as zf:
        for r, _, fs in os.walk(d):
            for f in sorted(fs):
                p = os.path.join(r, f); zf.write(p, os.path.relpath(p, d).replace('\\', '/'))
    data = open(z, 'rb').read()
    return {'id': e['id'], 'version': e['version'], 'name': e['name'], 'desc': e['desc'], 'color': e['color'],
            'file': os.path.basename(z), 'size': len(data), 'sha256': hashlib.sha256(data).hexdigest()}

if __name__ == '__main__':
    os.makedirs(DIST, exist_ok=True)
    import sys
    j = os.path.join(DIST, 'extensions.json'); old = json.load(open(j, encoding='utf-8')) if os.path.exists(j) else []
    out = [build(e) for e in EXTS if len(sys.argv) < 2 or e['id'] in sys.argv[1:]]
    out = [o for o in old if o['id'] not in [x['id'] for x in out]] + out if len(sys.argv) > 1 else out
    json.dump(out, open(os.path.join(DIST, 'extensions.json'), 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    for o in out: print(o['file'], o['size'], o['sha256'][:12])
