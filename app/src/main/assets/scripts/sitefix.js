// Vietņu labojumi (kopīgs Android un Windows versijai): konkrētām vietnēm – bez liekas gaidīšanas, kompaktāk telefonā.
(function(){if(window.__bzFix||window.top!==window)return;window.__bzFix=1;
var h=location.hostname.replace(/^www\./,'');
function css(t){var s=document.createElement('style');s.setAttribute('data-bz-fix','');s.textContent=t;(document.head||document.documentElement).appendChild(s)}
function ready(f){if(document.readyState==='loading')document.addEventListener('DOMContentLoaded',f);else f()}
var phone=/Android|Mobile/i.test(navigator.userAgent)&&Math.min(screen.width,screen.height)<=820;

if(/(^|\.)oho\.lv$/.test(h)){
  // Reklāmas par maksas pakalpojumu "Nepatīk reklāmas?" un reklāmu vietas
  css('#funclist_ad_table,#left_col_ad_1,.gaWrapper,[id^="div-gpt-ad"],ins.adsbygoogle{display:none!important}');
  ready(function(){
    var tx=((document.body&&document.body.innerText)||'').slice(0,4000);
    // Starplapa "Pāradresācija uz sākumlapu notiks N sekunžu laikā (tikmēr var aplūkot reklāmu)" – uzreiz tālāk
    if(/Pāradresācija uz .{0,40}notiks/i.test(tx)){
      var m=document.querySelector('meta[http-equiv="refresh" i]');
      var u=m&&/url\s*=\s*['"]?([^'";]+)/i.exec(m.getAttribute('content')||'');
      location.replace(u?u[1]:'/');return;
    }
    // Pēc pieslēgšanās: izvēle "maksas mobilā versija" vai "pilnā versija" – uzreiz pilnā
    var full=[].slice.call(document.querySelectorAll('a,button,input[type=button],input[type=submit]')).filter(function(e){return /piln(o|ā|a)\s+versij/i.test(e.innerText||e.value||'')})[0];
    if(full&&/mobil/i.test(tx)){full.click();return}
    // Īsa starplapa ar meta refresh un sekunžu skaitītāju – uzreiz tālāk
    var mr=document.querySelector('meta[http-equiv="refresh" i]');
    if(mr&&tx.length<2500&&/sekund/i.test(tx)){var mu=/url\s*=\s*['"]?([^'";]+)/i.exec(mr.getAttribute('content')||'');location.replace(mu?mu[1]:'/');return}
    // Gaidīšanas lapa ar pogu "Turpināt", kas parādās pēc ~10 s – nospiež, tiklīdz poga ir
    if(/gaid|sekund|reklām/i.test(tx)){
      var n=0;(function look(){
        var b=[].slice.call(document.querySelectorAll('a,button,input[type=button],input[type=submit]')).filter(function(e){return /^\s*turpināt/i.test(e.innerText||e.value||'')})[0];
        if(b){b.click();return}
        if(++n<40)setTimeout(look,400)})();
    }
  });
  if(phone){
    // Telefonā: lapa platumā pēc ekrāna (vietnes pašas mazā ekrāna stili ieslēdzas), bez horizontālas ritināšanas
    ready(function(){
      var v=document.querySelector('meta[name=viewport]');
      if(!v){v=document.createElement('meta');v.name='viewport';(document.head||document.documentElement).appendChild(v)}
      v.setAttribute('content','width=device-width, initial-scale=1');
    });
    css('html,body{max-width:100vw!important;overflow-x:hidden!important;-webkit-text-size-adjust:100%}'+
        '#header_table,#mch,#div_toolbar table{width:100%!important;max-width:100%!important}'+
        'img{max-width:100%;height:auto}'+
        'table.ftable,.level2_table{width:100%!important}'+
        'td.light_bg{width:auto!important}'+
        '.level2_table>tbody>tr>td{display:block;width:auto!important}'+
        '.main_right_col{width:auto!important;border-left:0!important}'+
        'input,select,textarea,button{font-size:16px!important}'+
        'a{word-break:break-word}'+
        // Sānu izvēlne – aiz pogas "☰" (atveras pāri lapai), augšējā izvēlne kompaktāka
        'td.main_left_col{display:none!important}'+
        'html.bz-lm td.main_left_col{display:block!important;position:fixed!important;left:0;top:0;bottom:0;width:82vw!important;max-width:320px;overflow-y:auto;z-index:2147483000;box-shadow:0 0 24px rgba(0,0,0,.5)}'+
        'html.bz-lm #mlcd{width:auto!important}'+
        '#bz-lm-bar{display:flex;align-items:center;gap:8px;padding:6px 8px;background:#2b2b2b}'+
        '#bz-lm-btn{all:unset;font:600 15px sans-serif;color:#fff;padding:6px 12px;border-radius:8px;background:rgba(255,255,255,.12)}'+
        '#bz-lm-shade{display:none}html.bz-lm #bz-lm-shade{display:block;position:fixed;inset:0;background:rgba(0,0,0,.4);z-index:2147482999}'+
        '#top_general_menu td,#top_general_menu a,.topm a{font-size:13px!important;padding:2px 4px!important}'+
        '#header_table img{max-height:32px;width:auto}'+
        // Rīkjosla (Pastkaste, profils…) – mazākas pogas; vēstuļu skaitītājs paliek
        '#tbl_toolbar td{height:auto!important;padding:3px 1px!important;font-size:10.5px!important;line-height:1.15!important;vertical-align:top}'+
        '#tbl_toolbar img{width:20px!important;height:20px!important}'+
        '#tbl_toolbar #msgs_counter{font-size:10px!important;width:3.2em!important;padding:0!important}');
    ready(function(){
      var lc=document.querySelector('td.main_left_col');
      if(lc&&!document.getElementById('bz-lm-bar')){
        var bar=document.createElement('div');bar.id='bz-lm-bar';
        var b=document.createElement('button');b.id='bz-lm-btn';b.type='button';b.textContent='\u2630 '+(document.documentElement.lang==='ru'?'Меню':'Izvēlne');
        var sh=document.createElement('div');sh.id='bz-lm-shade';
        function tg(on){document.documentElement.classList.toggle('bz-lm',on)}
        b.addEventListener('click',function(){tg(!document.documentElement.classList.contains('bz-lm'))});
        sh.addEventListener('click',function(){tg(false)});
        bar.appendChild(b);var ht=document.getElementById('header_table');
        (ht&&ht.parentNode?ht.parentNode:document.body).insertBefore(bar,ht||document.body.firstChild);
        document.body.appendChild(sh);
      }
      // "Iziet" augšējā izvēlnē dublē sānu izvēlnes pogu – augšā paslēpj (sānu izvēlnē paliek)
      [].slice.call(document.querySelectorAll('a')).forEach(function(a){
        if(lc&&lc.contains(a))return;
        var t=(a.innerText||a.title||'').trim();
        if(/^iziet$/i.test(t)||/logout|cmd=exit|iziet/i.test(a.getAttribute('href')||'')&&t.length<12)a.style.display='none';
      });
      [].slice.call(document.querySelectorAll('#tbl_toolbar td')).forEach(function(td){
        var as=td.querySelectorAll('a');if(as.length&&[].every.call(as,function(x){return x.style.display==='none'}))td.style.display='none'});
    });
  }
}
})();
