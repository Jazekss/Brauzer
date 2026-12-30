// Paroļu pārvaldnieks: pamana pieteikšanos un aizpilda laukus. Ziņo tikai caur BzPw.
// Kopīgs Android (assets) un Windows versijai.
(function(){if(window.__bz)return;window.__bz=1;if(typeof BzPw==='undefined')return;
function vis(e){return e.offsetWidth>0||e.offsetHeight>0}
function textIn(e){var t=(e.getAttribute('type')||'text').toLowerCase();return !e.hasAttribute('data-bz-pw')&&(t==='text'||t==='email'||t==='tel')}
function uish(e){return e.type==='email'||/user|login|mail|nick|account|phone|lietot|niks/i.test((e.name||'')+' '+(e.id||'')+' '+(e.getAttribute('autocomplete')||''))}
// Lietotāja lauks šai parolei. any – der arī paslēpts lauks ar vērtību (pieteikšanās lodziņš jau aizvērts)
function userFor(p,any){var ins=(p.form||document).querySelectorAll('input'),named=null,plain=null,hid=null,next=null,past=false;
for(var i=0;i<ins.length;i++){var e=ins[i];if(e===p){past=true;if(!p.form)break;continue}if(!textIn(e))continue;var n=uish(e);
if(past){if(!next&&n&&(vis(e)||any&&e.value))next=e}else if(vis(e)){if(n)named=e;else plain=e}else if(e.value&&n)hid=e}
return named||plain||(any?hid:null)||next}
var last='',lastP='',typedU='',sentU='';
// Pieteikšanās divos soļos: lietotājs ievadīts lapā, kur paroles lauka vēl nav – paziņo, lai to zinātu pie paroles
function tell(){if(typedU&&typedU!==sentU){sentU=typedU;BzPw.postMessage(JSON.stringify({t:'user',u:typedU}))}}
// Reģistrācijas / paroles maiņas formās (vairāki paroles lauki) saglabā jauno paroli (pēdējie divi vienādie), nevis veco.
// Laukus, ko lapa pārslēgusi uz type=text ar "acs" pogu, arī ņem vērā.
function pwFields(){var l=[].slice.call(document.querySelectorAll('input[type=password]'));document.querySelectorAll('input[data-bz-pw]').forEach(function(e){if(l.indexOf(e)<0)l.push(e)});return l}
// Vai «parole» ir vietnes adrese (sistēmas aizpilde to mēdz ielikt paroles laukā): gribu.lv lapā www.gribu.lv
function addr(v){v=(v||'').toLowerCase().replace(/^https?:\/\//,'').replace(/[\/:].*$/,'').replace(/^www\./,'');var h=location.hostname.toLowerCase().replace(/^www\./,'');return v.indexOf('.')>0&&(v===h||h.slice(-v.length-1)==='.'+v)}
var lastPw=null; // paroles lauks, kurā lietotājs pēdējo reizi rakstīja
function hint(q){return (q.name||'')+' '+(q.id||'')+' '+(q.getAttribute('autocomplete')||'')+' '+(q.placeholder||'')}
// No vienas formas laukiem – parole, ko saglabāt: apstiprinātā jaunā, citādi jaunā, citādi pirmā
function pick(l){if(l.length<2)return l[0];var a=l[l.length-1],b=l[l.length-2];if(a.value===b.value)return a;
var n=l.filter(function(q){return /new|jaun|нов|neue?s/i.test(hint(q))&&!/confirm|repeat|again|atk[aā]rt|повтор/i.test(hint(q))});return n[0]||l[0]}
// form – nosūtītā forma: ja lapā ir vairākas (reģistrācija un pieteikšanās), ņem paroli no īstās
function grab(form){var ps=pwFields().filter(function(p){return p.value});if(!ps.length){tell();return}
var of=function(f){return ps.filter(function(q){return q.form===f})},same;
if(form){same=of(form);if(!same.length)return}else same=of(lastPw&&lastPw.value&&ps.indexOf(lastPw)>=0?lastPw.form:ps[0].form);
var v=same.filter(vis);if(v.length)same=v;var p=pick(same);
var pv=p.value;if(addr(pv)||location.href.indexOf(pv)>=0&&/\./.test(pv))return; // nav parole (lauks aizpildīts ar adresi)
var u=userFor(same[0],true);var uv=u?u.value.trim():'';if(!uv&&pv===lastP)return;if(!uv)uv=typedU;lastP=pv;var k=uv+'\n'+p.value;if(k===last)return;last=k;BzPw.postMessage(JSON.stringify({t:'save',u:uv,p:p.value}))}
document.addEventListener('submit',function(e){grab(e.target)},true);
// Poga var būt arī type=button vai <a>/<div role=button> (lapas bez parastas formas) – tad skatās pēc uzraksta
var GO=/log.?in|log.?on|sign.?in|sign.?up|piesl[eē]g|pierakst|pieteik|ien[aā]kt|autoriz|ielogo|re[gģ]istr|continue|turpin|submit|save|saglab|change|main[iī]t|войти|вход|регистр|увійти|вхід|реєстр|anmeld|einlogg|zaloguj|zarejestr|logi sisse|prisijung|logga in|logg inn/i;
document.addEventListener('click',function(e){var b=e.target&&e.target.closest?e.target.closest('button,input[type=submit],input[type=button],[role=button],a'):null;if(!b)return;
var ty=(b.getAttribute('type')||(b.tagName==='BUTTON'?'submit':'')).toLowerCase();if(ty==='submit'&&b.form){var f=b.form;setTimeout(function(){grab(f)},0);return}
if(!pwFields().some(function(p){return p.value}))return;var t=((b.innerText||b.value||'')+' '+(b.id||'')+' '+(b.getAttribute('aria-label')||'')).slice(0,120);
if(ty==='submit'||GO.test(t)&&!/show|hide|r[aā]d[iī]t|sl[eē]pt|forgot|aizmirs/i.test(t)){var c=b.closest('form');if(c&&!pwFields().some(function(p){return p.form===c}))return;grab(c)}},true);
document.addEventListener('keydown',function(e){if(e.key==='Enter'&&e.target&&(e.target.type==='password'||e.target.hasAttribute&&e.target.hasAttribute('data-bz-pw')))grab(e.target.form)},true);
window.addEventListener('pagehide',function(){grab()});
function set(el,v){var d=Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value');d.set.call(el,'');d.set.call(el,v);
try{el.dispatchEvent(new InputEvent('input',{bubbles:true,inputType:'insertText',data:v}))}catch(x){el.dispatchEvent(new Event('input',{bubbles:true}))}
el.dispatchEvent(new Event('change',{bubbles:true}))}
var filled=[];
function find(){var ps=pwFields();for(var i=0;i<ps.length;i++)if(vis(ps[i]))return ps[i];return ps[0]}
// ev – lietotāja klikšķis/fokuss: laukā, kur vērtība jau ir, to neraksta no jauna (citādi pazūd iezīmējums un labais klikšķis nevar kopēt)
function poke(ev){var fld=ev&&ev.target&&ev.target.tagName==='INPUT'||ev&&ev.button>0;for(var i=0;i<filled.length;i++){var f=filled[i];var el=f[0];if(!el.isConnected){var pf=find();el=f[2]?pf:(pf&&userFor(pf));if(!el)continue;f[0]=el}
if(el.value===''||el.value===f[1]&&!fld&&el!==document.activeElement)set(el,f[1])}}
['pointerdown','touchstart','focusin'].forEach(function(n){document.addEventListener(n,function(e){if(filled.length)poke(e)},true)});
document.addEventListener('keydown',function(e){if(e.key==='Enter'&&filled.length)poke()},true);
// Vietnes adrese paroles laukā, kas parādījusies vienā reizē (nevis rakstīta) – izņem; ja ir mūsu parole, ieliek to
var lens=new WeakMap();
function unaddr(el){if(!el.value||!addr(el.value))return;set(el,'');lens.set(el,0);if(filled.length)poke()}
document.addEventListener('input',function(e){var t=e.target;if(!t||t.tagName!=='INPUT'||!(t.type==='password'||t.hasAttribute('data-bz-pw')))return;var was=lens.get(t)||0;lens.set(t,t.value.length);if(e.isTrusted){lastPw=t}if(t.value.length-was>3&&addr(t.value))setTimeout(function(){unaddr(t)},0)},true);
document.addEventListener('input',function(e){var t=e.target;if(t&&t.tagName==='INPUT'&&textIn(t)&&uish(t))typedU=t.value.trim();if(e.isTrusted)filled=filled.filter(function(f){return f[0]!==e.target})},true);
// force – lietotājs pats izvēlējies kontu. Citādi, ja laukā jau ir cits lietotājs, neaiztiek (parole būtu no cita konta).
window.__bzFill=function(u,p,force){var pf=find();if(!pf)return;var uf=userFor(pf);var have=uf?uf.value.trim():'';
if(!force&&u&&have&&have.toLowerCase()!==u.toLowerCase()){BzPw.postMessage(JSON.stringify({t:'other',u:have}));return}
filled=[];if(uf&&u&&(force||!have||uf.value===u)){set(uf,u);filled.push([uf,u,false])}
if(addr(p))return;var bad=addr(pf.value); // sistēmas aizpilde ielikusi adresi
if(force||!pf.value||pf.value===p||bad){set(pf,p);filled.push([pf,p,true])}
[300,1000,2500,5000].forEach(function(ms){setTimeout(poke,ms)})};
// Pieteikšanās izvēlni (Windows) rāda tikai, kad lietotājs uzklikšķina / ar Tab nonāk tukšā lietotāja vai paroles laukā
function isLogin(e){if(!e||e.tagName!=='INPUT')return false;var t=(e.getAttribute('type')||'text').toLowerCase();if(t==='password'||e.hasAttribute('data-bz-pw'))return true;if(t!=='text'&&t!=='email'&&t!=='tel')return false;var ac=(e.getAttribute('autocomplete')||'').toLowerCase();if(/username|email/.test(ac)||t==='email')return true;var ps=pwFields();for(var i=0;i<ps.length;i++)if(userFor(ps[i])===e)return true;return false}
var tabbed=false;function focusAsk(e){if(!e||e.value||!isLogin(e)||!pwFields().length)return;var r=e.getBoundingClientRect();BzPw.postMessage(JSON.stringify({t:'focus',x:r.left,y:r.top,w:r.width,h:r.height}))}
document.addEventListener('pointerdown',function(e){if(e.isTrusted&&e.button===0)focusAsk(e.target)},true);
document.addEventListener('keydown',function(e){if(e.key==='Tab')tabbed=true},true);
document.addEventListener('focusin',function(e){if(tabbed){tabbed=false;focusAsk(e.target)}},true);
var asked=false,mo=null;function check(){if(!asked&&document.querySelector('input[type=password]')){asked=true;if(mo)mo.disconnect();BzPw.postMessage(JSON.stringify({t:'need'}))}}
function go(){[400,1500,3500].forEach(function(ms){setTimeout(function(){pwFields().forEach(function(el){if(el!==document.activeElement||!lens.get(el))unaddr(el)})},ms)});check();if(!asked){mo=new MutationObserver(check);mo.observe(document.documentElement||document,{childList:true,subtree:true})}}
if(document.readyState==='loading')document.addEventListener('DOMContentLoaded',go);else go();
})();
