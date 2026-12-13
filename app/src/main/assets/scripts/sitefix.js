// Vietņu labojumi (kopīgs Android un Windows versijai): konkrētām vietnēm – bez liekas gaidīšanas, kompaktāk telefonā.
(function(){if(window.__bzFix||window.top!==window)return;window.__bzFix=1;
var h=location.hostname.replace(/^www\./,'');
// Stili: lapa ielādes laikā var tos izmest (document.write u.c.) – ieliek atkārtoti, kad DOM gatavs un pēc ielādes
var CSS=[];function put(){CSS.forEach(function(o){if(o.el.isConnected)return;(document.head||document.documentElement).appendChild(o.el)})}
function css(t){var s=document.createElement('style');s.setAttribute('data-bz-fix','');s.textContent=t;CSS.push({el:s});put()}
document.addEventListener('DOMContentLoaded',put);addEventListener('load',put);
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
    // (lapas teksts ielādes brīdī var būt vēl "neredzams" – tāpēc arī textContent; atkārto arī pēc ielādes, bet ne vairāk kā reizi 20 s)
    function pickFull(){
      var all=((document.body&&(document.body.innerText+' '+document.body.textContent))||'');
      var full=[].slice.call(document.querySelectorAll('a,button,input[type=button],input[type=submit]')).filter(function(e){return /piln\S*\s+versij/i.test(e.innerText||e.value||e.textContent||'')})[0];
      if(!full||!/mobil/i.test(all))return false;
      try{var t=+sessionStorage.getItem('bzFull')||0;if(Date.now()-t<20000)return true;sessionStorage.setItem('bzFull',Date.now())}catch(x){}
      full.click();return true}
    if(pickFull())return;
    addEventListener('load',function(){pickFull()});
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
        // "Pagriez tālruni" paziņojums nav vajadzīgs
        '#askToRotate{display:none!important}'+
        // Sānu izvēlne: šaurā "IZVĒLNE" josla aizņem platumu – paslēpta; atveras ar ☰ pāri lapai
        'td.main_left_col{display:none!important}'+
        'html.bz-lm td.main_left_col{display:block!important;position:fixed!important;left:0;top:0;bottom:0;width:80vw!important;max-width:300px;overflow-y:auto;z-index:2147483000;box-shadow:0 0 24px rgba(0,0,0,.5)}'+
        'html.bz-lm #mlcd{display:block!important;width:auto!important;height:auto!important}'+
        'html.bz-lm #mlcd_switch{display:none!important}'+
        'html.bz-lm #mlcd div,html.bz-lm #mlcd table{width:auto!important;max-width:100%!important}'+
        // Izvēlnes saites: ikonas ir viens attēls (sprite) – augstumu nemaina, atstarpes ar margin; katra saite savā rindā
        'html.bz-lm #mlcd .lm a{display:block!important;margin:7px 0!important;font-size:14px!important}'+
        'html.bz-lm #mlcd .lm b{display:block;margin-top:10px}'+
        'html.bz-lm #mlcd .c2{display:grid!important;grid-template-columns:1fr 1fr;padding:4px 0}'+
        'html.bz-lm #mlcd .c2 a{justify-self:center;margin:4px 0!important}'+
        '#mlcd a.bz-hide-sm,html.bz-lm #mlcd .lm a.bz-hide-sm{display:none!important}'+
        '#bz-lm-shade{display:none}html.bz-lm #bz-lm-shade{display:block;position:fixed;inset:0;background:rgba(0,0,0,.45);z-index:2147482999}'+
        '#bz-lm-bar{display:flex;align-items:center;padding:6px 8px;background:#2b2b2b}'+
        '.bz-lm-btn{all:unset;box-sizing:border-box;cursor:pointer;font:600 15px/1 sans-serif;color:#fff;padding:7px 12px;border-radius:8px;background:rgba(255,255,255,.14)}'+
        '.header_toolbar .bz-lm-btn{padding:4px 10px;font-size:18px;float:right}'+
        // Augšējā izvēlne (Iepazīšanās, Filmas…): nedaudz augstāka, pogas šaurākas, ☰ pirmā
        '#top_general_menu td{padding:0!important}#top_general_menu td>a{display:block;padding:10px 3px!important;font-size:11.5px!important;white-space:nowrap}'+
        '#top_general_menu td.bz-lm-cell{width:46px!important;background:#2b2b2b!important;text-align:center}'+
        '#top_general_menu .bz-lm-btn{padding:6px 10px;font-size:17px;margin:3px 0}'+
        '.topm a{font-size:13px!important}'+
        // Logo savā rindā (oho.lv to nobīda, un "tikšanās vieta" uzslīd virs izvēlnes)
        'a.top_logo{height:auto!important;display:block!important;text-align:center}'+
        'a.top_logo img{position:static!important;left:auto!important;top:auto!important;height:38px!important;width:auto!important;margin:4px auto!important;display:inline-block!important}'+
        '#top_general_menu td:empty{display:none!important}'+
        // Rīkjosla (Pastkaste, profils…) – viena kompakta rinda, ko var pabīdīt; vēstuļu skaitītājs paliek
        '#tbl_toolbar tr:not(.header_toolbar){display:flex!important;flex-wrap:nowrap;overflow-x:auto;scrollbar-width:none;-webkit-overflow-scrolling:touch}'+
        '#tbl_toolbar tr:not(.header_toolbar)>td{flex:1 0 auto;display:block!important;width:auto!important;min-width:62px;height:auto!important;padding:5px 3px!important;font-size:10.5px!important;line-height:1.15!important;vertical-align:top;white-space:normal}'+
        '#tbl_toolbar tr:not(.header_toolbar)>td a{padding:0!important}'+
        '#tbl_toolbar tr:not(.header_toolbar) img{width:20px!important;height:20px!important}'+
        '#tbl_toolbar tr:not(.header_toolbar)>td a{display:block!important;text-align:center}'+
        '#tbl_toolbar td.bz-mail{flex-grow:2!important}'+
        '#tbl_toolbar td.bz-stack{display:flex!important;flex-direction:column;justify-content:stretch;padding:0!important;height:auto!important;align-self:stretch}'+
        '#tbl_toolbar td.bz-stack a{height:auto!important;min-height:0!important;padding:6px 2px!important;flex:1;display:flex!important;align-items:center;justify-content:center}'+
        '#tbl_toolbar td.bz-stack a+a{border-top:1px solid rgba(0,0,0,.12)}'+
        '#tbl_toolbar #msgs_counter{font-size:10px!important;width:3.2em!important;padding:0!important;text-align:center}');
    ready(function(){
      var lc=document.querySelector('td.main_left_col'),de=document.documentElement;
      if(lc)lc.setAttribute('data-bz-keep','');
      function tg(on){de.classList.toggle('bz-lm',on);if(lc){lc.classList.toggle('expanded',on);lc.style.removeProperty('display')}}
      function burger(){var b=document.createElement('button');b.className='bz-lm-btn';b.type='button';b.setAttribute('aria-label','Menu');
        b.textContent='\u2630';b.addEventListener('click',function(e){e.preventDefault();tg(!de.classList.contains('bz-lm'))});return b}
      if(lc&&!document.querySelector('.bz-lm-btn')){
        var sh=document.createElement('div');sh.id='bz-lm-shade';sh.setAttribute('data-bz-keep','');sh.addEventListener('click',function(){tg(false)});document.body.appendChild(sh);
        // ☰ vieta: šaurā ekrānā – augšējā rindā "iziet" vietā; platākā – pirms "Iepazīšanās"; citādi – josla lapas augšā
        var row=[].slice.call(document.querySelectorAll('.header_toolbar .row')).filter(function(r){return r.offsetWidth>0})[0];
        var out=row&&row.querySelector('a[href*="logout"]');
        var gm=document.querySelector('#top_general_menu tr');
        if(out){var col=out.parentNode;col.textContent='';col.appendChild(burger())}
        else if(gm&&gm.offsetWidth>0){var cell=document.createElement('td');cell.className='bz-lm-cell';cell.appendChild(burger());gm.insertBefore(cell,gm.firstChild)}
        else{var bar=document.createElement('div');bar.id='bz-lm-bar';var b=burger();
          b.textContent='\u2630 '+(de.lang==='ru'?'Меню':'Izvēlne');bar.appendChild(b);
          var ht=document.getElementById('header_table');(ht&&ht.parentNode?ht.parentNode:document.body).insertBefore(bar,ht||document.body.firstChild)}
      }
      if(lc)[].slice.call(lc.querySelectorAll('a')).forEach(function(a){if(/mobilaj. t.lrun/i.test(a.textContent))a.classList.add('bz-hide-sm')});
      // "Iziet" augšā dublē sānu izvēlnes pogu – augšā paslēpj (sānu izvēlnē paliek)
      [].slice.call(document.querySelectorAll('a')).forEach(function(a){
        if(lc&&lc.contains(a))return;
        var t=(a.innerText||a.title||'').trim();
        if(/^iziet$/i.test(t)||/logout|cmd=exit|iziet/i.test(a.getAttribute('href')||'')&&t.length<12)a.style.setProperty('display','none','important');
      });
      // Rīkjosla: bez eXtra servisiem un statistikas (bez VIP nav pieejami); Foto albumi + vērtēšana vienā pogā viens virs otra, bez ikonām
      function tbCell(q){var a=document.querySelector('#tbl_toolbar a[href*="'+q+'"]');return a&&a.closest('td')}
      [tbCell('cmd=sms_payment'),tbCell('cmd=stats_extended')].forEach(function(td){if(td)td.style.setProperty('display','none','important')});
      var mail=tbCell('cmd=msgs');if(mail)mail.classList.add('bz-mail');
      var alb=tbCell('cmd=albums&'),rate=tbCell('cmd=ratebild&');
      if(alb&&rate&&alb!==rate&&!alb.classList.contains('bz-stack')){
        var a1=alb.querySelector('a'),a2=rate.querySelector('a');
        [a1,a2].forEach(function(a){[].slice.call(a.querySelectorAll('img,br')).forEach(function(x){x.remove()})});
        a1.textContent='Foto albumi';a2.textContent='Foto vērtēšana';
        alb.appendChild(a2);alb.classList.add('bz-stack');rate.style.setProperty('display','none','important')}
      [].slice.call(document.querySelectorAll('#tbl_toolbar td')).forEach(function(td){
        var as=td.querySelectorAll('a');if(as.length&&[].every.call(as,function(x){return x.style.display==='none'}))td.style.setProperty('display','none','important')});
    });
  }
}
})();
