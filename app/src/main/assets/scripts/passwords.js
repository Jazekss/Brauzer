// Paroļu pārvaldnieks: pamana pieteikšanos un aizpilda laukus. Ziņo tikai caur BzPw.
// Kopīgs Android (assets) un Windows versijai.
(function(){if(window.__bz)return;window.__bz=1;if(typeof BzPw==='undefined')return;
function vis(e){return e.offsetWidth>0||e.offsetHeight>0}
function userFor(p){var r=p.form||document;var ins=r.querySelectorAll('input');var u=null;for(var i=0;i<ins.length;i++){var e=ins[i];if(e===p)break;var t=(e.getAttribute('type')||'text').toLowerCase();if(e.hasAttribute('data-bz-pw'))continue;if((t==='text'||t==='email'||t==='tel')&&vis(e))u=e;}return u}
var last='';
// Reģistrācijas / paroles maiņas formās (vairāki paroles lauki) saglabā jauno paroli (pēdējie divi vienādie), nevis veco.
// Laukus, ko lapa pārslēgusi uz type=text ar "acs" pogu, arī ņem vērā.
function pwFields(){var l=[].slice.call(document.querySelectorAll('input[type=password]'));document.querySelectorAll('input[data-bz-pw]').forEach(function(e){if(l.indexOf(e)<0)l.push(e)});return l}
function grab(){var ps=pwFields().filter(function(p){return p.value});if(!ps.length)return;var p=ps[0];
var same=ps.filter(function(q){return q.form===p.form});
if(same.length>=2){var a=same[same.length-1],b=same[same.length-2];p=(a.value===b.value)?a:same[0]}
var pv=p.value;if(pv===location.hostname||pv===location.host||location.href.indexOf(pv)>=0&&/\./.test(pv))return; // nav parole (lauks aizpildīts ar adresi)
var u=userFor(same[0]);var uv=u?u.value.trim():'';var k=uv+'\n'+p.value;if(k===last)return;last=k;BzPw.postMessage(JSON.stringify({t:'save',u:uv,p:p.value}))}
document.addEventListener('submit',function(){grab()},true);
document.addEventListener('click',function(e){var b=e.target&&e.target.closest?e.target.closest('button,input[type=submit]'):null;if(!b)return;var ty=(b.getAttribute('type')||'submit').toLowerCase();if(ty==='submit')setTimeout(grab,0)},true);
document.addEventListener('keydown',function(e){if(e.key==='Enter'&&e.target&&(e.target.type==='password'||e.target.hasAttribute&&e.target.hasAttribute('data-bz-pw')))grab()},true);
window.addEventListener('pagehide',grab);
function set(el,v){var d=Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value');d.set.call(el,'');d.set.call(el,v);
try{el.dispatchEvent(new InputEvent('input',{bubbles:true,inputType:'insertText',data:v}))}catch(x){el.dispatchEvent(new Event('input',{bubbles:true}))}
el.dispatchEvent(new Event('change',{bubbles:true}))}
var filled=[];
function find(){var ps=pwFields();for(var i=0;i<ps.length;i++)if(vis(ps[i]))return ps[i];return ps[0]}
function poke(){for(var i=0;i<filled.length;i++){var f=filled[i];var el=f[0];if(!el.isConnected){var pf=find();el=f[2]?pf:(pf&&userFor(pf));if(!el)continue;f[0]=el}
if(el.value===''||el.value===f[1])set(el,f[1])}}
['pointerdown','touchstart','focusin'].forEach(function(n){document.addEventListener(n,function(){if(filled.length)poke()},true)});
document.addEventListener('keydown',function(e){if(e.key==='Enter'&&filled.length)poke()},true);
document.addEventListener('input',function(e){if(e.isTrusted)filled=filled.filter(function(f){return f[0]!==e.target})},true);
window.__bzFill=function(u,p){var pf=find();if(!pf)return;var uf=userFor(pf);filled=[];
if(uf&&u&&(!uf.value||uf.value===u)){set(uf,u);filled.push([uf,u,false])}
var bad=pf.value&&(pf.value===location.hostname||pf.value===location.host); // sistēmas aizpilde ielikusi adresi
if(!pf.value||pf.value===p||bad){set(pf,p);filled.push([pf,p,true])}
[300,1000,2500,5000].forEach(function(ms){setTimeout(poke,ms)})};
// Pieteikšanās izvēlni (Windows) rāda tikai, kad lietotājs uzklikšķina / ar Tab nonāk tukšā lietotāja vai paroles laukā
function isLogin(e){if(!e||e.tagName!=='INPUT')return false;var t=(e.getAttribute('type')||'text').toLowerCase();if(t==='password'||e.hasAttribute('data-bz-pw'))return true;if(t!=='text'&&t!=='email'&&t!=='tel')return false;var ac=(e.getAttribute('autocomplete')||'').toLowerCase();if(/username|email/.test(ac)||t==='email')return true;var ps=pwFields();for(var i=0;i<ps.length;i++)if(userFor(ps[i])===e)return true;return false}
var tabbed=false;function focusAsk(e){if(!e||e.value||!isLogin(e)||!pwFields().length)return;var r=e.getBoundingClientRect();BzPw.postMessage(JSON.stringify({t:'focus',x:r.left,y:r.top,w:r.width,h:r.height}))}
document.addEventListener('pointerdown',function(e){if(e.isTrusted&&e.button===0)focusAsk(e.target)},true);
document.addEventListener('keydown',function(e){if(e.key==='Tab')tabbed=true},true);
document.addEventListener('focusin',function(e){if(tabbed){tabbed=false;focusAsk(e.target)}},true);
var asked=false,mo=null;function check(){if(!asked&&document.querySelector('input[type=password]')){asked=true;if(mo)mo.disconnect();BzPw.postMessage(JSON.stringify({t:'need'}))}}
function go(){check();if(!asked){mo=new MutationObserver(check);mo.observe(document.documentElement||document,{childList:true,subtree:true})}}
if(document.readyState==='loading')document.addEventListener('DOMContentLoaded',go);else go();
})();
