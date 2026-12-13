// Paroļu pārvaldnieks: pamana pieteikšanos un aizpilda laukus. Ziņo tikai caur BzPw.
// Kopīgs Android (assets) un Windows versijai.
(function(){if(window.__bz)return;window.__bz=1;if(typeof BzPw==='undefined')return;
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
})();
