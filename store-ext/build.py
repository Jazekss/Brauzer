"""Būvē Brauzer veikala paplašinājumus: dist/<id>/ (nepakots), dist/<id>-<ver>.zip un dist/extensions.json mājaslapai.
Lietošana:  python store-ext/build.py   (Windows; ikonām vajag PowerShell + WPF)"""
import json, os, shutil, subprocess, zipfile, hashlib
ROOT = os.path.dirname(os.path.abspath(__file__))
DIST = os.path.join(ROOT, 'dist')
LANGS = ['en', 'lv', 'ru', 'uk', 'de']
EXTS = [
  dict(id='json-viewer', version='1.0.0', glyph='E943', color='#2E8B57', run_at='document_end', action=True,
       name=dict(en='JSON Viewer', lv='JSON skatītājs', ru='Просмотр JSON', uk='Переглядач JSON', de='JSON-Betrachter'),
       desc=dict(en='Shows raw JSON as a collapsible, colored tree with search and copy.',
                 lv='Neapstrādātu JSON parāda kā sakļaujamu, krāsainu koku ar meklēšanu un kopēšanu.',
                 ru='Показывает сырой JSON как сворачиваемое цветное дерево с поиском и копированием.',
                 uk='Показує сирий JSON як згортуване кольорове дерево з пошуком і копіюванням.',
                 de='Zeigt rohes JSON als einklappbaren, farbigen Baum mit Suche und Kopieren.')),
  dict(id='color-picker', version='1.0.0', glyph='E790', color='#D9468F', run_at='document_idle', action=True,
       name=dict(en='Color Picker', lv='Krāsu pipete', ru='Пипетка цвета', uk='Піпетка кольору', de='Farbpipette'),
       desc=dict(en='Pick any color on the screen, copy HEX/RGB/HSL and see the page palette.',
                 lv='Paņem jebkuru krāsu ekrānā, nokopē HEX/RGB/HSL un parāda lapas krāsu paleti.',
                 ru='Берёт любой цвет на экране, копирует HEX/RGB/HSL и показывает палитру страницы.',
                 uk='Бере будь-який колір на екрані, копіює HEX/RGB/HSL і показує палітру сторінки.',
                 de='Nimmt jede Farbe auf dem Bildschirm auf, kopiert HEX/RGB/HSL und zeigt die Seitenpalette.')),
  dict(id='font-inspector', version='1.0.0', glyph='E8D2', color='#6B5BD6', run_at='document_idle', action=True,
       name=dict(en='Font Inspector', lv='Fontu noteicējs', ru='Определитель шрифтов', uk='Визначник шрифтів', de='Schrift-Inspektor'),
       desc=dict(en='Hover over text to see the font, size, weight, line height and color; click to copy the CSS.',
                 lv='Uzbrauc uz teksta un redzi fontu, izmēru, biezumu, rindas augstumu un krāsu; klikšķis nokopē CSS.',
                 ru='Наведите на текст – шрифт, размер, насыщенность, высота строки и цвет; щелчок копирует CSS.',
                 uk='Наведіть на текст – шрифт, розмір, товщина, висота рядка й колір; клацання копіює CSS.',
                 de='Über Text fahren zeigt Schrift, Größe, Stärke, Zeilenhöhe und Farbe; Klick kopiert das CSS.')),
  dict(id='page-storage', version='1.0.0', glyph='E8B7', color='#C9802C', run_at='document_idle', action=True,
       name=dict(en='Page Storage', lv='Lapas krātuve', ru='Хранилище страницы', uk='Сховище сторінки', de='Seitenspeicher'),
       desc=dict(en='View, edit, add and delete the page\'s cookies, localStorage and sessionStorage; export as JSON.',
                 lv='Apskati, labo, pievieno un dzēs lapas sīkdatnes, localStorage un sessionStorage; eksports JSON.',
                 ru='Просмотр, правка, добавление и удаление cookies, localStorage и sessionStorage страницы; экспорт в JSON.',
                 uk='Перегляд, редагування, додавання й видалення cookies, localStorage і sessionStorage сторінки; експорт у JSON.',
                 de='Cookies, localStorage und sessionStorage der Seite ansehen, bearbeiten, hinzufügen und löschen; JSON-Export.')),
  dict(id='form-filler', version='1.0.0', glyph='E70F', color='#1A8CFF', run_at='document_idle', action=True,
       name=dict(en='Form Filler', lv='Formu aizpildītājs', ru='Заполнитель форм', uk='Заповнювач форм', de='Formularfüller'),
       desc=dict(en='Fills every visible form field with realistic test data in one click. Sends nothing.',
                 lv='Ar vienu klikšķi aizpilda visus redzamos formas laukus ar ticamiem testa datiem. Neko nenosūta.',
                 ru='Одним щелчком заполняет все видимые поля формы правдоподобными тестовыми данными. Ничего не отправляет.',
                 uk='Одним клацанням заповнює всі видимі поля форми правдоподібними тестовими даними. Нічого не надсилає.',
                 de='Füllt mit einem Klick alle sichtbaren Formularfelder mit realistischen Testdaten. Sendet nichts.')),
]

def build(e):
    d = os.path.join(DIST, e['id'])
    shutil.rmtree(d, ignore_errors=True); os.makedirs(d)
    for f in ('common.js', 'background.js'): shutil.copy(os.path.join(ROOT, '_common', f), d)
    shutil.copy(os.path.join(ROOT, e['id'], 'main.js'), d)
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
         'content_scripts': [{'matches': ['<all_urls>'], 'js': ['common.js', 'main.js'], 'run_at': e['run_at']}],
         # Brauzer: pogas klikšķis nosūta lapai {bzExtAction: id} (fona skripts tur nav vajadzīgs)
         'brauzer_action': e['id'], 'brauzer_glyph': chr(int(e['glyph'], 16))}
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
    out = [build(e) for e in EXTS]
    json.dump(out, open(os.path.join(DIST, 'extensions.json'), 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    for o in out: print(o['file'], o['size'], o['sha256'][:12])
