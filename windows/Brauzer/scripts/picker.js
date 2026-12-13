// Elementu izvēlētājs (datora versija): pele iezīmē elementu, klikšķis to fiksē, Esc – atcelt.
(function(){
if(window.__bzPick)window.__bzPick.stop();
var D=document,ov=null,hl=null,cur=null,stack=[],locked=false;
function post(o){try{window.chrome.webview.postMessage(JSON.stringify(o))}catch(x){}}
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
function show(e){cur=e;var r=e.getBoundingClientRect();hl.style.left=r.left+'px';hl.style.top=r.top+'px';hl.style.width=r.width+'px';hl.style.height=r.height+'px';var s=sel(e);post({t:'pick',sel:s,n:cnt(s),locked:locked})}
function ok(e){return e&&e!==D.body&&e!==D.documentElement}
function move(ev){if(locked)return;var e=at(ev.clientX,ev.clientY);if(ok(e)){stack=[];show(e)}}
function down(ev){ev.preventDefault();ev.stopPropagation();var e=at(ev.clientX,ev.clientY);if(ok(e)){stack=[];locked=true;show(e)}}
function block(ev){ev.preventDefault();ev.stopPropagation()}
function key(ev){if(ev.key==='Escape'){ev.preventDefault();post({t:'pickx'});window.__bzPick&&window.__bzPick.stop()}}
window.__bzPick={
 start:function(){
  ov=D.createElement('div');ov.style.cssText='position:fixed;left:0;top:0;right:0;bottom:0;z-index:2147483647;background:rgba(0,0,0,.06);cursor:crosshair;display:block';
  hl=D.createElement('div');hl.style.cssText='position:fixed;z-index:2147483646;pointer-events:none;background:rgba(239,68,68,.25);outline:2px solid #ef4444;border-radius:3px;display:block;left:-9px;top:-9px;width:0;height:0;transition:all .08s';
  D.documentElement.appendChild(hl);D.documentElement.appendChild(ov);
  ov.addEventListener('mousemove',move,true);ov.addEventListener('mousedown',down,true);ov.addEventListener('click',block,true);
  ov.addEventListener('wheel',function(ev){if(!locked)return;ev.preventDefault();if(ev.deltaY<0)window.__bzPick.up();else window.__bzPick.down()},{passive:false});
  D.addEventListener('keydown',key,true)},
 up:function(){if(cur&&ok(cur.parentElement)){stack.push(cur);locked=true;show(cur.parentElement)}},
 down:function(){if(stack.length)show(stack.pop())},
 done:function(){if(!cur){this.stop();return ''}var r={sel:sel(cur),big:big(cur)};var l=D.querySelectorAll(r.sel);for(var i=0;i<l.length;i++)l[i].style.setProperty('display','none','important');
  if(r.big)[D.documentElement,D.body].forEach(function(e){e.style.setProperty('overflow','auto','important')});this.stop();return JSON.stringify(r)},
 stop:function(){if(ov)ov.remove();if(hl)hl.remove();D.removeEventListener('keydown',key,true);ov=hl=null;cur=null;window.__bzPick=null}
};
window.__bzPick.start();
})();
