# Saliek cilni (mūsu veikala elementi + paraugs) un skatītāju: gatava/cilne.html un paraugs.html
import base64,glob,json,os,re,zipfile
d=os.path.dirname(os.path.abspath(__file__)); SH='F:/WebProjects/000__ME__/jkweb3/_materials/shop/augsupielade-1.7.0/data/shop-files/'
IDS=['sledzis','slidosa-izvele','turi-lai-apstiprinatu','atskaite','atspidums']
M={}
for f in glob.glob(SH+'*/module.json'):
    m=json.load(open(f,encoding='utf-8')); M[m['id']]=m
z=zipfile.ZipFile(glob.glob(SH+'*/spelu-automats-*.zip')[0]); css=z.read('spelu-automats/elements.css').decode(); js=z.read('spelu-automats/elements.js').decode()
css=css[:css.index('/* Slot machine */')]; js=js[:js.index('MI.def(')] # tikai kopīgais pamats
css+='\n'.join(M[i]['css'] for i in IDS); js+='\n'.join(M[i]['js'] for i in IDS)
a="var tick = function () {\n      var left"; assert js.count(a)==1; js=js.replace(a,"var tick = function () {\n      if (!el.isConnected) return; // bloks noņemts\n      var left")
css=re.sub(r'\s*\n\s*','\n',re.sub(r'/\*.*?\*/','',css,flags=re.S)).strip(); js=re.sub(r'\n\s*','\n',re.sub(r'(?m)^\s*/\*.*?\*/\s*$','',js,flags=re.S)).strip()
c=open(d+'/cilne.html',encoding='utf-8').read(); s=open(d+'/skats.html',encoding='utf-8').read()
c=c.replace('/*%%MICSS%%*/','/* JKdizains elements - https://jkdizains.lv */\n'+css).replace('/*%%MIJS%%*/','/* JKdizains elements - https://jkdizains.lv */\n'+js); print('cilne',len(c.encode()),'B, no tā elementi',len((css+js).encode()))
c=c.replace('/*%%ICONS%%*/{}',open(d+'/ikonas.json',encoding='utf-8-sig').read().strip())
os.makedirs(d+'/gatava',exist_ok=True); open(d+'/gatava/cilne.html','w',encoding='utf-8',newline='\n').write(c)
open(d+'/paraugs.html','w',encoding='utf-8',newline='\n').write(s.replace('%%CILNE%%',base64.b64encode(c.encode()).decode()))
