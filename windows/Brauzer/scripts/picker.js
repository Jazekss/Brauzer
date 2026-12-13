// Elementu izvēlētājs (datora versija): pele iezīmē elementu (raustīta līnija), klikšķis to fiksē (vienlaidu), cits klikšķis – izvēlas citu, Esc – atcelt.
(function(){
if(window.__bzPick)window.__bzPick.stop();
var D=document,hl=null,cur=null,stack=[],locked=false;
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
// Elements zem peles. Neredzamus pilnekrāna slāņus (sīkdatņu loga fons, reklāmu "klikšķu ķērāji") izlaiž –
// tos var izvēlēties ar ▲ Lielāks no to satura.
function cover(e){var r=e.getBoundingClientRect();return r.width>=innerWidth*.9&&r.height>=innerHeight*.85}
function at(x,y){var l=D.elementsFromPoint(x,y);for(var i=0;i<l.length;i++){var e=l[i];if(!ok(e))continue;if(cover(e)&&i<l.length-1)continue;return e}return null}
function show(e){cur=e;var r=e.getBoundingClientRect();hl.style.left=r.left+'px';hl.style.top=r.top+'px';hl.style.width=r.width+'px';hl.style.height=r.height+'px';hl.style.outlineStyle=locked?'solid':'dashed';var s=sel(e);post({t:'pick',sel:s,n:cnt(s),locked:locked})}
function ok(e){return e&&e!==D.body&&e!==D.documentElement&&e!==hl}
// Notikumus klausās pašā logā (capture) – tā tie pienāk arī tad, ja lapā atvērts modāls logs (<dialog>, sīkdatņu paziņojums),
// kas atrodas virs visa pārējā. Lapai klikšķi netiek nodoti.
function move(ev){if(locked)return;var e=at(ev.clientX,ev.clientY);if(ok(e)){stack=[];show(e)}}
function down(ev){if(ev.button!==0)return;ev.preventDefault();ev.stopImmediatePropagation();var e=at(ev.clientX,ev.clientY);if(ok(e)){stack=[];locked=true;show(e)}}
function block(ev){ev.preventDefault();ev.stopImmediatePropagation()}
function wheel(ev){if(!locked)return;ev.preventDefault();ev.stopImmediatePropagation();if(ev.deltaY<0)window.__bzPick.up();else window.__bzPick.down()}
function scroll(){if(cur&&hl)show(cur)}
function key(ev){if(ev.key==='Escape'){ev.preventDefault();post({t:'pickx'});window.__bzPick&&window.__bzPick.stop()}}
var EV=['pointerdown','mousedown','pointerup','mouseup','click','dblclick','auxclick','contextmenu'],st=null;
window.__bzPick={
 start:function(){
  hl=D.createElement('div');hl.style.cssText='position:fixed;z-index:2147483647;pointer-events:none;background:rgba(239,68,68,.22);outline:2px dashed #ef4444;outline-offset:-1px;border-radius:3px;left:-9px;top:-9px;width:0;height:0;margin:0;padding:0;border:0;transition:left .06s,top .06s,width .06s,height .06s;overflow:visible';
  D.documentElement.appendChild(hl);
  // virsējais slānis (top layer) – virs modāliem logiem
  try{hl.popover='manual';hl.showPopover()}catch(x){}
  st=D.createElement('style');st.textContent='*{cursor:crosshair!important}';D.documentElement.appendChild(st);
  addEventListener('mousemove',move,true);addEventListener('pointerdown',down,true);
  EV.forEach(function(n){if(n!=='pointerdown')addEventListener(n,block,true)});
  addEventListener('wheel',wheel,{capture:true,passive:false});addEventListener('scroll',scroll,true);
  addEventListener('keydown',key,true)},
 up:function(){if(cur&&ok(cur.parentElement)){stack.push(cur);locked=true;show(cur.parentElement)}},
 down:function(){if(stack.length)show(stack.pop())},
 done:function(){if(!cur){this.stop();return ''}var r={sel:sel(cur),big:big(cur)};var l=D.querySelectorAll(r.sel);for(var i=0;i<l.length;i++)l[i].style.setProperty('display','none','important');
  if(r.big)[D.documentElement,D.body].forEach(function(e){e.style.setProperty('overflow','auto','important')});this.stop();return JSON.stringify(r)},
 stop:function(){removeEventListener('mousemove',move,true);removeEventListener('pointerdown',down,true);
  EV.forEach(function(n){if(n!=='pointerdown')removeEventListener(n,block,true)});
  removeEventListener('wheel',wheel,{capture:true});removeEventListener('scroll',scroll,true);removeEventListener('keydown',key,true);
  if(hl)hl.remove();if(st)st.remove();hl=st=null;cur=null;window.__bzPick=null}
};
window.__bzPick.start();
})();
