package dev.jk.brauzer

/**
 * Lapās ievadāmie skripti. Saziņa ar pārlūku notiek tikai caur WebMessageListener objektiem
 * (BzC – saturs/bloķēšana, BzPw – paroles), kuriem pārlūks pārbauda izcelsmi un rāmi.
 */
object Scripts {
    /** window.brauzer jkdizains.lv lapām (tāpat kā Windows versijā, bet paplašinājumu uzstādīšanas Android vēl nav) */
    fun siteBridge(version: String) = "(function(){if(window.top!==window)return;var h=location.hostname;if(h!=='jkdizains.lv'&&h!=='www.jkdizains.lv')return;" +
        "var cb={},n=0;function ask(o){return new Promise(function(res){var id=++n;cb[id]=res;o.cb=id;try{BzStore.postMessage(JSON.stringify(o))}catch(e){res({ok:false,error:String(e)})}})}" +
        "window.brauzer={name:'Brauzer',version:" + org.json.JSONObject.quote(version) + ",platform:'android',canInstall:typeof BzStore!=='undefined'," +
        "installed:function(){return ask({t:'extlist'})}," +
        "install:function(x){return ask({t:'extinstall',id:x.id,url:x.url,sha256:x.sha256})}," +
        "_done:function(id,r){if(cb[id]){cb[id](r);delete cb[id]}}};" +
        "var f=function(){document.documentElement.setAttribute('data-brauzer','android');dispatchEvent(new Event('brauzer-ready'))};" +
        "if(document.readyState==='loading')document.addEventListener('DOMContentLoaded',f);else f()})();"


    /**
     * Ievadās katras lapas (un iframe) pašā sākumā.
     *  - 'i'  -> pārlūks atbild ar 'c'+CSS (specifiskie + sarežģītie selektori), 's' (sākt skenēt), 'o' (aizvērt pārklājošos logus)
     *  - 't'+klases/ID -> pārlūks atbild ar 'c'+CSS tikai tiem, kas tiešām ir lapā
     *  - 'k'  -> paziņojums, ka aizvērts uznirstošais logs
     *  - 'p'+json -> elementu iezīmētāja stāvoklis
     */
    const val CORE = """(function(){
if(window.__bzc)return;window.__bzc=1;
if(typeof BzC==='undefined')return;
var D=document;
function addCss(t){if(!t)return;var s=D.createElement('style');s.setAttribute('data-bz','');s.textContent=t;(D.head||D.documentElement||D).appendChild(s)}
var seen=new Set(),queue=[],timer=0;
function tok(el){var id=el.id;if(id&&typeof id==='string'){var k='#'+id;if(!seen.has(k)){seen.add(k);queue.push(k)}}var cl=el.classList;if(cl)for(var i=0;i<cl.length;i++){var c='.'+cl[i];if(!seen.has(c)){seen.add(c);queue.push(c)}}}
function scan(root){if(root.nodeType!==1)return;tok(root);var l=root.querySelectorAll('[id],[class]');for(var i=0;i<l.length;i++)tok(l[i]);if(!timer&&queue.length)timer=setTimeout(flush,30)}
function flush(){timer=0;if(queue.length){BzC.postMessage('t'+queue.join(' '));queue=[]}}
function startScan(){if(D.documentElement)scan(D.documentElement);
 new MutationObserver(function(ms){for(var i=0;i<ms.length;i++){var a=ms[i].addedNodes;for(var j=0;j<a.length;j++)if(a[j].nodeType===1)scan(a[j])}}).observe(D,{childList:true,subtree:true})}
var lastTouch=0;
addEventListener('touchstart',function(){lastTouch=Date.now()},true);
addEventListener('keydown',function(){lastTouch=Date.now()},true);
function fixedRoot(el){var f=null;while(el&&el!==D.body&&el!==D.documentElement){if(getComputedStyle(el).position==='fixed')f=el;el=el.parentElement}return f}
// Piekrišanas (sīkdatņu, privātuma) logu nepaslēpj: tas jāapstiprina, citādi lapa var nestrādāt
function consent(f){var t=(f.innerText||'').slice(0,6000);if(/cookie|s[iī]kdat|s[iī]kfail|gdpr|куки/i.test(t))return true;
 if(/privātum|privacy|konfidenc|konfident|datenschutz|prywatno|privatum|конфиденц|конфіденц|personvern|integritet/i.test(t)&&!f.querySelector('input[type=email]')&&/accept|agree|consent|piekr[iī]t|apstiprin|pieņem|принять|соглас|погодж|прийня|akzept|zustimm|akcept|sutinku|nõus|godta|godkänn/i.test(t))return true;
 return !!f.querySelector('iframe[id^="sp_message"],iframe[src*="consent"],iframe[src*="privacy"],iframe[title*="consent" i],iframe[title*="cookie" i],[id*="onetrust"],[id*="didomi"],[id*="usercentrics"],[id^="cmp"]')}
function killOverlays(){
 if(Date.now()-lastTouch<2500||!D.body)return;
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
 if(hit){[D.documentElement,D.body].forEach(function(e){e.style.setProperty('overflow','auto','important');if(getComputedStyle(e).position==='fixed')e.style.setProperty('position','static','important')});BzC.postMessage('k')}
}
function armOverlay(){var t0=Date.now(),kt=0;[700,1500,3000,6000,10000].forEach(function(ms){setTimeout(killOverlays,ms)});
 var obs=new MutationObserver(function(){if(Date.now()-t0>25000){obs.disconnect();return}if(!kt)kt=setTimeout(function(){kt=0;killOverlays()},700)});
 obs.observe(D,{childList:true,subtree:true})}
BzC.onmessage=function(ev){var d=ev.data;if(typeof d!=='string'||!d)return;var k=d.charAt(0);
 if(k==='c')addCss(d.slice(1));else if(k==='s')startScan();else if(k==='o')armOverlay()};
BzC.postMessage('i');
})();"""

    /** Elementu iezīmētājs: lapa "sasalst", pieskāriens iezīmē elementu, burbulī redzams selektors. */
    const val PICKER = """(function(){
if(window.__bzPick)window.__bzPick.stop();
var D=document,ov=null,hl=null,cur=null,stack=[];
function esc(s){return CSS.escape(s)}
function part(e){var t=e.tagName.toLowerCase();
 if(e.id&&/^[A-Za-z][\w-]{1,48}$/.test(e.id)&&!/\d{4,}/.test(e.id))return '#'+esc(e.id);
 var cl=[];for(var i=0;i<e.classList.length&&cl.length<2;i++){var c=e.classList[i];if(/^[A-Za-z_-][\w-]{1,48}$/.test(c)&&!/\d{3,}/.test(c))cl.push('.'+esc(c))}
 return t+cl.join('')}
function cnt(s){try{return D.querySelectorAll(s).length}catch(x){return 0}}
function sel(e){var parts=[],n=e,s='';
 while(n&&n.nodeType===1&&n!==D.body&&n!==D.documentElement&&parts.length<6){var p=part(n);parts.unshift(p);s=parts.join(' > ');if(cnt(s)===1)return s;if(p.charAt(0)==='#')break;n=n.parentElement}
 if(cnt(s)>1){var i=1,x=e;while((x=x.previousElementSibling))if(x.tagName===e.tagName)i++;parts[parts.length-1]+=':nth-of-type('+i+')';s=parts.join(' > ')}
 return s}
function big(e){var r=e.getBoundingClientRect(),f=e;while(f&&f!==D.body){if(getComputedStyle(f).position==='fixed')return r.width*r.height>innerWidth*innerHeight*0.4;f=f.parentElement}return false}
function at(x,y){ov.style.display='none';hl.style.display='none';var e=D.elementFromPoint(x,y);ov.style.display='block';hl.style.display='block';return e}
function show(e){cur=e;var r=e.getBoundingClientRect();hl.style.left=r.left+'px';hl.style.top=r.top+'px';hl.style.width=r.width+'px';hl.style.height=r.height+'px';var s=sel(e);BzC.postMessage('p'+JSON.stringify({sel:s,n:cnt(s)}))}
function touch(ev){ev.preventDefault();ev.stopPropagation();var t=(ev.touches&&ev.touches[0])||ev;var e=at(t.clientX,t.clientY);if(e&&e!==D.body&&e!==D.documentElement){stack=[];show(e)}}
function block(ev){ev.preventDefault();ev.stopPropagation()}
window.__bzPick={
 start:function(fx,fy){
  ov=D.createElement('div');ov.style.cssText='position:fixed;left:0;top:0;right:0;bottom:0;z-index:2147483647;background:rgba(0,0,0,.08);touch-action:none;display:block';
  hl=D.createElement('div');hl.style.cssText='position:fixed;z-index:2147483646;pointer-events:none;background:rgba(239,68,68,.28);outline:2px solid #ef4444;border-radius:3px;display:block;left:-9px;top:-9px;width:0;height:0';
  D.documentElement.appendChild(hl);D.documentElement.appendChild(ov);
  ov.addEventListener('touchstart',touch,{passive:false});ov.addEventListener('touchmove',touch,{passive:false});
  ov.addEventListener('mousedown',touch,true);ov.addEventListener('click',block,true);
  if(fx>=0){var e=at(fx*innerWidth,fy*innerHeight);if(e&&e!==D.body&&e!==D.documentElement)show(e)}},
 up:function(){if(cur&&cur.parentElement&&cur.parentElement!==D.body&&cur.parentElement!==D.documentElement){stack.push(cur);show(cur.parentElement)}},
 down:function(){if(stack.length)show(stack.pop())},
 done:function(){if(!cur){this.stop();return ''}var r={sel:sel(cur),big:big(cur)};var l=D.querySelectorAll(r.sel);for(var i=0;i<l.length;i++)l[i].style.setProperty('display','none','important');
  if(r.big)[D.documentElement,D.body].forEach(function(e){e.style.setProperty('overflow','auto','important')});this.stop();return JSON.stringify(r)},
 peek:function(){if(!cur)return '';var s=sel(cur),t=[];D.querySelectorAll(s).forEach(function(e){t.push((e.innerText||'').replace(/\s+/g,' ').trim())});this.stop();return JSON.stringify({sel:s,text:t.join(' | ').slice(0,3000)})},
 stop:function(){if(ov)ov.remove();if(hl)hl.remove();ov=hl=null;cur=null;window.__bzPick=null}
};
})();"""

    /** Paroļu pārvaldnieks (assets/scripts/passwords.js, kopīgs ar Windows versiju). Ielādē App.onCreate. */
    @Volatile var PASSWORDS: String = ""

    /** Acs poga paroles laukiem (assets/scripts/pweye.js, kopīgs ar Windows versiju). */
    @Volatile var PWEYE: String = ""
    @Volatile var CASTBTN: String = ""

    /** Vietņu labojumi (assets/scripts/sitefix.js, kopīgs ar Windows versiju). */
    @Volatile var SITEFIX: String = ""

    /** Video reklāmu izlaišana (assets/scripts/adskip.js, kopīgs ar Windows versiju). */
    @Volatile var ADSKIP: String = ""

    /** Reklāmu SDK aizstājēji (assets/scripts/surrogates) – bloķēta SDK vietā, lai atskaņotājs negaida bezgalīgi. */
    @Volatile var SURROGATES: Map<String, ByteArray> = emptyMap()

    const val DESKTOP = "(function(){var m=document.querySelector('meta[name=viewport]');if(m)m.setAttribute('content','width=1100');})()"
}
