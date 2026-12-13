// Paroles laukam pievieno "acs" pogu: parāda/paslēpj ievadīto paroli. Kopīgs Android un Windows versijai.
(function(){if(window.__bzEye)return;window.__bzEye=1;
var items=[];
var SHOW='<svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M1 12s4-7 11-7 11 7 11 7-4 7-11 7S1 12 1 12z"/><circle cx="12" cy="12" r="3"/></svg>';
var HIDE='<svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M17.9 17.9A10 10 0 0 1 12 19c-7 0-11-7-11-7a18 18 0 0 1 5.1-5.9M9.9 4.2A9 9 0 0 1 12 4c7 0 11 7 11 7a18 18 0 0 1-2.2 3.2M14.1 14.1a3 3 0 1 1-4.2-4.2"/><path d="M1 1l22 22"/></svg>';
function make(el){var host=document.createElement('bz-eye');var sr=host.attachShadow?host.attachShadow({mode:'closed'}):host;
host.style.cssText='position:fixed;z-index:2147483646;display:none;width:0;height:0;';
var b=document.createElement('button');b.type='button';b.setAttribute('aria-label','Show password');
b.style.cssText='all:initial;position:absolute;left:0;top:0;width:32px;height:32px;display:flex;align-items:center;justify-content:center;cursor:pointer;border-radius:16px;color:#777;background:transparent;';
b.innerHTML=SHOW;sr.appendChild(b);
var it={el:el,host:host,b:b,shown:false};
function toggle(e){e.preventDefault();e.stopPropagation();it.shown=!it.shown;var s=el.selectionStart,en=el.selectionEnd;
el.setAttribute('data-bz-pw','1');el.type=it.shown?'text':'password';b.innerHTML=it.shown?HIDE:SHOW;b.style.color=it.shown?'#3b82f6':'#777';
try{el.focus({preventScroll:true});if(s!=null)el.setSelectionRange(s,en)}catch(x){}}
b.addEventListener('pointerdown',function(e){e.preventDefault();e.stopPropagation()},true);
b.addEventListener('mousedown',function(e){e.preventDefault();e.stopPropagation()},true);
b.addEventListener('click',toggle,true);
(document.body||document.documentElement).appendChild(host);items.push(it);return it}
function place(it){var el=it.el;if(!el.isConnected){it.host.remove();return false}
var r=el.getBoundingClientRect();var ok=r.width>40&&r.height>14&&r.bottom>0&&r.top<innerHeight&&getComputedStyle(el).visibility!=='hidden';
if(ok){var tp=document.elementsFromPoint(Math.min(r.right-17,innerWidth-1),r.top+r.height/2).filter(function(x){return x.nodeName!=='BZ-EYE'})[0];ok=!tp||tp===el||el.contains(tp)||tp.contains(el)} // aizsegts (izvēlne pāri) – nerāda
if(!ok){it.host.style.display='none';return true}
it.host.style.display='block';it.host.style.left=(r.right-34)+'px';it.host.style.top=(r.top+r.height/2-16)+'px';return true}
function scan(){var ps=document.querySelectorAll('input[type=password]');
for(var i=0;i<ps.length;i++){var el=ps[i];if(el.__bzEye)continue;el.__bzEye=1;make(el)}
items=items.filter(place)}
var pend=false;function soon(){if(pend)return;pend=true;requestAnimationFrame(function(){pend=false;scan()})}
function go(){scan();new MutationObserver(function(ms){for(var i=0;i<ms.length;i++){var t=ms[i].target;if(t&&t.nodeName!=='BZ-EYE'&&!(ms[i].type==='childList'&&ms[i].addedNodes.length===1&&ms[i].addedNodes[0].nodeName==='BZ-EYE')){soon();return}}}).observe(document.documentElement,{childList:true,subtree:true,attributes:true,attributeFilter:['type','style','class','hidden']});
addEventListener('scroll',soon,true);addEventListener('resize',soon);document.addEventListener('focusin',soon,true);document.addEventListener('input',soon,true);
setInterval(function(){if(items.length)scan()},800)}
if(document.readyState==='loading')document.addEventListener('DOMContentLoaded',go);else go();
})();
