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
// Vai lapai pašai jau ir poga «rādīt paroli» pie šī lauka – tad mūsu nerāda (citādi būtu divas)
var OWN=/show|hide|toggle|reveal|visib|(^|[^a-z])eye|eye([^a-z]|$)|peek|unmask|r[aā]d[iī]t|sl[eē]pt|показ|скры|anzeig|poka[zż]/i,NOT=/clear|close|remove|not[iī]r|dz[eē]st|forgot|aizmirs/i;
function own(el,r){var c=el.parentElement;for(var n=0;n<4&&c&&c!==document.body;n++,c=c.parentElement){
var cr=c.getBoundingClientRect();if(cr.height>r.height*2.6+40)break;
if(c.querySelectorAll('input:not([type=hidden]):not([type=checkbox])').length>1)break;
var l=c.querySelectorAll('button,[role=button],a,span,i,svg,img,div,label');if(l.length>60)break;
for(var i=0;i<l.length;i++){var e=l[i];if(e.contains(el))continue;var q=e.getBoundingClientRect(),x=q.left+q.width/2,y=q.top+q.height/2;
if(q.width<8||q.width>110||q.height<8||q.height>70||x<r.left+r.width*.6||x>r.right+70||y<r.top-4||y>r.bottom+4)continue;
var cs=getComputedStyle(e);if(cs.visibility==='hidden'||cs.pointerEvents==='none'&&e.tagName!=='svg'&&e.tagName!=='I')continue;
var s=[e.getAttribute('class'),e.id,e.getAttribute('aria-label'),e.getAttribute('title'),e.getAttribute('src'),e.getAttribute('data-testid'),(e.textContent||'').trim().slice(0,30)].join(' ');
if(NOT.test(s))continue;if(OWN.test(s))return true;
if(cs.cursor==='pointer'&&/^(BUTTON|A|SPAN|I|DIV|LABEL)$/.test(e.tagName)&&!(e.textContent||'').trim()&&(e.tagName==='I'||e.querySelector('svg,img,i')||cs.backgroundImage!=='none'))return true}}
return false}
function place(it){var el=it.el;if(!el.isConnected){it.host.remove();return false}
var r=el.getBoundingClientRect();var ok=r.width>40&&r.height>14&&r.bottom>0&&r.top<innerHeight&&getComputedStyle(el).visibility!=='hidden';
if(ok){var tp=document.elementsFromPoint(Math.min(r.right-17,innerWidth-1),r.top+r.height/2).filter(function(x){return x.nodeName!=='BZ-EYE'})[0];ok=!tp||tp===el||el.contains(tp)||tp.contains(el)} // aizsegts (izvēlne pāri) – nerāda
if(ok&&!it.shown&&(el.type!=='password'||own(el,r)))ok=false;
if(!ok){it.host.style.display='none';return true}
it.host.style.display='block';it.host.style.left=(r.right-34)+'px';it.host.style.top=(r.top+r.height/2-16)+'px';return true}
function scan(){var ps=document.querySelectorAll('input[type=password]');
for(var i=0;i<ps.length;i++){var el=ps[i];if(el.__bzEye)continue;el.__bzEye=1;make(el)}
items=items.filter(place)}
var pend=false;function soon(){if(pend)return;pend=true;requestAnimationFrame(function(){pend=false;scan()})}
// Edge / WebView2 iebūvētā acs
function css(){var s=document.createElement('style');s.textContent='input::-ms-reveal{display:none!important}';(document.head||document.documentElement).appendChild(s)}
function go(){css();scan();new MutationObserver(function(ms){for(var i=0;i<ms.length;i++){var t=ms[i].target;if(t&&t.nodeName!=='BZ-EYE'&&!(ms[i].type==='childList'&&ms[i].addedNodes.length===1&&ms[i].addedNodes[0].nodeName==='BZ-EYE')){soon();return}}}).observe(document.documentElement,{childList:true,subtree:true,attributes:true,attributeFilter:['type','style','class','hidden']});
addEventListener('scroll',soon,true);addEventListener('resize',soon);document.addEventListener('focusin',soon,true);document.addEventListener('input',soon,true);
setInterval(function(){if(items.length)scan()},800)}
if(document.readyState==='loading')document.addEventListener('DOMContentLoaded',go);else go();
})();
