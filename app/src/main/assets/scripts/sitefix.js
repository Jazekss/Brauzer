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
        'a{word-break:break-word}');
  }
}
})();
