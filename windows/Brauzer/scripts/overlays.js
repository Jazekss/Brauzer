// Uznirstošo logu aizvērējs (Windows). Loģika kā Android Scripts.kt CORE killOverlays:
// paslēpj lielu fiksētu logu, kas pārklāj lapu, ja tas parādās pats (ne pēc lietotāja klikšķa).
// Vecuma apstiprinājumus (18+) un video atskaņotājus neaiztiek.
(function(){
if(window.top!==window||window.__bzo)return;window.__bzo=1;
var D=document,lastInput=0;
['mousedown','keydown','touchstart'].forEach(function(n){addEventListener(n,function(){lastInput=Date.now()},true)});
function fixedRoot(el){var f=null;while(el&&el!==D.body&&el!==D.documentElement){if(getComputedStyle(el).position==='fixed')f=el;el=el.parentElement}return f}
// Piekrišanas (sīkdatņu, privātuma) logu nepaslēpj: tas jāapstiprina, citādi lapa var nestrādāt
function consent(f){var t=(f.innerText||'').slice(0,6000);if(/cookie|s[iī]kdat|s[iī]kfail|gdpr|куки/i.test(t))return true;
 if(/privātum|privacy|konfidenc|konfident|datenschutz|prywatno|privatum|конфиденц|конфіденц|personvern|integritet/i.test(t)&&!f.querySelector('input[type=email]')&&/accept|agree|consent|piekr[iī]t|apstiprin|pieņem|принять|соглас|погодж|прийня|akzept|zustimm|akcept|sutinku|nõus|godta|godkänn/i.test(t))return true;
 return !!f.querySelector('iframe[id^="sp_message"],iframe[src*="consent"],iframe[src*="privacy"],iframe[title*="consent" i],iframe[title*="cookie" i],[id*="onetrust"],[id*="didomi"],[id*="usercentrics"],[id^="cmp"]')}
function kill(){
 if(Date.now()-lastInput<2500||!D.body)return;
 var W=innerWidth,H=innerHeight,hit=false;
 for(var p=0;p<4;p++){
  var els=D.elementsFromPoint(W/2,H/2),found=null,i;
  for(i=0;i<els.length;i++){var el=els[i];if(el===D.body||el===D.documentElement)break;var f=fixedRoot(el);if(f){found=f;break}}
  if(!found||found.closest('[data-bz-keep]'))break; // pārlūka paša (sitefix) izvēlnes neaiztiek
  var r=found.getBoundingClientRect();
  if(r.width*r.height<W*H*0.45||found.querySelector('video'))break;
  if(/18\s*\+|\b18\s*(gad|year|лет)|pilngad|vecum[sa]|verify your age|are you over|adults? only|совершеннолет/i.test((found.innerText||'').slice(0,4000)))break;
  if(consent(found))break;
  var under=false;for(i=0;i<els.length;i++){var e=els[i];if(!found.contains(e)&&e!==D.body&&e!==D.documentElement){under=true;break}}
  if(!under)break;
  found.style.setProperty('display','none','important');hit=true}
 if(hit){[D.documentElement,D.body].forEach(function(e){e.style.setProperty('overflow','auto','important');if(getComputedStyle(e).position==='fixed')e.style.setProperty('position','static','important')});
  try{window.chrome.webview.postMessage(JSON.stringify({t:'overlay'}))}catch(e){}}
}
function arm(){var t0=Date.now(),kt=0;[700,1500,3000,6000,10000].forEach(function(ms){setTimeout(kill,ms)});
 var obs=new MutationObserver(function(){if(Date.now()-t0>25000){obs.disconnect();return}if(!kt)kt=setTimeout(function(){kt=0;kill()},700)});
 obs.observe(D,{childList:true,subtree:true})}
if(D.readyState==='loading')D.addEventListener('DOMContentLoaded',arm);else arm();
})();
