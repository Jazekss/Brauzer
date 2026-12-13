package dev.jk.brauzer

/**
 * Lapās ievadāmie skripti. Saziņa ar pārlūku notiek tikai caur WebMessageListener objektiem
 * (BzC – saturs/bloķēšana, BzPw – paroles), kuriem pārlūks pārbauda izcelsmi un rāmi.
 */
object Scripts {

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
function killOverlays(){
 if(Date.now()-lastTouch<2500||!D.body)return;
 var W=innerWidth,H=innerHeight,hit=false;
 for(var p=0;p<4;p++){
  var els=D.elementsFromPoint(W/2,H/2),found=null,i;
  for(i=0;i<els.length;i++){var el=els[i];if(el===D.body||el===D.documentElement)break;var f=fixedRoot(el);if(f){found=f;break}}
  if(!found)break;
  var r=found.getBoundingClientRect();
  if(r.width*r.height<W*H*0.45||found.querySelector('video'))break;
  if(/18\s*\+|\b18\s*(gad|year|лет)|pilngad|vecum[sa]|verify your age|are you over|adults? only|совершеннолет/i.test((found.innerText||'').slice(0,4000)))break;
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

    /** Paroļu pārvaldnieks: pamana pieteikšanos un aizpilda laukus. Ziņo tikai caur BzPw. */
    const val PASSWORDS = """(function(){if(window.__bz)return;window.__bz=1;if(typeof BzPw==='undefined')return;
function vis(e){return e.offsetWidth>0||e.offsetHeight>0}
function userFor(p){var r=p.form||document;var ins=r.querySelectorAll('input');var u=null;for(var i=0;i<ins.length;i++){var e=ins[i];if(e===p)break;var t=(e.getAttribute('type')||'text').toLowerCase();if((t==='text'||t==='email'||t==='tel')&&vis(e))u=e;}return u}
var last='';
function grab(){var ps=document.querySelectorAll('input[type=password]');for(var i=0;i<ps.length;i++){var p=ps[i];if(!p.value)continue;var u=userFor(p);var uv=u?u.value:'';var k=uv+'\n'+p.value;if(k===last)return;last=k;BzPw.postMessage(JSON.stringify({t:'save',u:uv,p:p.value}));return}}
document.addEventListener('submit',function(){grab()},true);
document.addEventListener('click',function(e){var b=e.target&&e.target.closest?e.target.closest('button,input[type=submit]'):null;if(!b)return;var ty=(b.getAttribute('type')||'submit').toLowerCase();if(ty==='submit')setTimeout(grab,0)},true);
document.addEventListener('keydown',function(e){if(e.key==='Enter'&&e.target&&e.target.type==='password')grab()},true);
window.addEventListener('pagehide',grab);
function set(el,v){var d=Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value');d.set.call(el,'');d.set.call(el,v);
try{el.dispatchEvent(new InputEvent('input',{bubbles:true,inputType:'insertText',data:v}))}catch(x){el.dispatchEvent(new Event('input',{bubbles:true}))}
el.dispatchEvent(new Event('change',{bubbles:true}))}
var filled=[];
function find(){var ps=document.querySelectorAll('input[type=password]');for(var i=0;i<ps.length;i++)if(vis(ps[i]))return ps[i];return ps[0]}
function poke(){for(var i=0;i<filled.length;i++){var f=filled[i];var el=f[0];if(!el.isConnected){var pf=find();el=f[2]?pf:(pf&&userFor(pf));if(!el)continue;f[0]=el}
if(el.value===''||el.value===f[1])set(el,f[1])}}
['pointerdown','touchstart','focusin'].forEach(function(n){document.addEventListener(n,function(){if(filled.length)poke()},true)});
document.addEventListener('keydown',function(e){if(e.key==='Enter'&&filled.length)poke()},true);
document.addEventListener('input',function(e){if(e.isTrusted)filled=filled.filter(function(f){return f[0]!==e.target})},true);
window.__bzFill=function(u,p){var pf=find();if(!pf)return;var uf=userFor(pf);filled=[];
if(uf&&u&&(!uf.value||uf.value===u)){set(uf,u);filled.push([uf,u,false])}
if(!pf.value||pf.value===p){set(pf,p);filled.push([pf,p,true])}
[300,1000,2500,5000].forEach(function(ms){setTimeout(poke,ms)})};
var asked=false,mo=null;function check(){if(!asked&&document.querySelector('input[type=password]')){asked=true;if(mo)mo.disconnect();BzPw.postMessage(JSON.stringify({t:'need'}))}}
function go(){check();if(!asked){mo=new MutationObserver(check);mo.observe(document.documentElement||document,{childList:true,subtree:true})}}
if(document.readyState==='loading')document.addEventListener('DOMContentLoaded',go);else go();
})();"""

    const val DESKTOP = "(function(){var m=document.querySelector('meta[name=viewport]');if(m)m.setAttribute('content','width=1100');})()"
}
