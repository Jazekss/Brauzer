// YouTube lejupielādes poga (Windows, iebūvētais paplašinājums "ytdl"): blakus Like/Dislike, YouTube pašas
// "Lejupielādēt" (Premium) pogas vietā. Klikšķis → pārlūka izvēlne (kvalitāte, MP3, serviss).
// Pārlūks pēc video atvēršanas pārbauda, vai lejupielāde iespējama, un tad pogu uz brīdi iekrāso un pulsē (__bzYt.ok).
(function(){
if(window.top!==window||window.__bzYt||!/(^|\.)youtube\.com$/.test(location.hostname))return;
var D=document,LBL=window.__bzYtLabel||'Download',btn=null,lastId='',state={};
function vid(){var m=location.href.match(/[?&]v=([\w-]{11})/)||location.pathname.match(/^\/(?:shorts|live)\/([\w-]{11})/);return m?m[1]:''}
function send(o){try{window.chrome.webview.postMessage(JSON.stringify(o))}catch(e){}}
var css=D.createElement('style');
css.textContent='#bz-ytdl{display:inline-flex;align-items:center;gap:6px;height:36px;padding:0 16px 0 12px;margin:0 8px;border:0;border-radius:18px;'+
 'font:500 14px/36px Roboto,Arial,sans-serif;cursor:pointer;color:#0f0f0f;background:rgba(0,0,0,.05);white-space:nowrap;flex:none}'+
 '#bz-ytdl:hover{background:rgba(0,0,0,.1)}'+
 'html[dark] #bz-ytdl{color:#f1f1f1;background:rgba(255,255,255,.1)}html[dark] #bz-ytdl:hover{background:rgba(255,255,255,.2)}'+
 '#bz-ytdl svg{width:22px;height:22px;fill:currentColor}'+
 '#bz-ytdl.bz-ok,html[dark] #bz-ytdl.bz-ok{background:#1A8CFF;color:#fff}#bz-ytdl.bz-ok:hover,html[dark] #bz-ytdl.bz-ok:hover{background:#0F7AE5}'+
 '#bz-ytdl.bz-pulse{animation:bzYtP 1.1s ease-in-out 4}'+
 '@keyframes bzYtP{0%,100%{box-shadow:0 0 0 0 rgba(26,140,255,.7)}60%{box-shadow:0 0 0 9px rgba(26,140,255,0)}}'+
 'ytd-download-button-renderer,ytd-watch-metadata ytd-menu-renderer yt-button-view-model:has(button[aria-label*="ownload" i]){display:none!important}';
function make(){
 var b=D.createElement('button');b.id='bz-ytdl';b.type='button';b.setAttribute('data-bz-keep','1');
 // YouTube prasa TrustedHTML – innerHTML neder, veido ar DOM
 var NS='http://www.w3.org/2000/svg',svg=D.createElementNS(NS,'svg'),path=D.createElementNS(NS,'path'),sp=D.createElement('span');
 svg.setAttribute('viewBox','0 0 24 24');path.setAttribute('d','M17 18v1H6v-1h11zm-.5-6.6-.7-.7-3.3 3.3V4h-1v10l-3.3-3.3-.7.7 4.5 4.5 4.5-4.5z');
 svg.appendChild(path);sp.textContent=LBL;b.appendChild(svg);b.appendChild(sp);
 b.addEventListener('click',function(e){e.preventDefault();e.stopPropagation();var r=b.getBoundingClientRect();
  send({t:'ytdl',id:vid(),x:r.left,y:r.bottom,w:r.width})},true);
 return b}
function place(){
 if(!/\/watch|\/shorts\/|\/live\//.test(location.pathname)){if(btn)btn.remove();return}
 var bar=D.querySelector('ytd-watch-metadata #top-level-buttons-computed')||D.querySelector('#top-level-buttons-computed');
 if(!bar)return;
 if(!css.parentNode)(D.head||D.documentElement).appendChild(css);
 if(!btn)btn=make();
 var like=bar.querySelector('segmented-like-dislike-button-view-model,ytd-segmented-like-dislike-button-renderer');
 var after=like?like:bar.firstElementChild;
 if(btn.parentNode!==bar||btn.previousElementSibling!==after){if(after&&after.parentNode===bar)after.after(btn);else bar.prepend(btn)}
 var id=vid();
 if(id&&id!==lastId){lastId=id;btn.classList.remove('bz-ok','bz-pulse');if(state[id])mark(id,state[id]);else send({t:'ytready',id:id})}
}
function mark(id,ok){state[id]=ok;if(!btn||id!==vid())return;btn.classList.toggle('bz-ok',ok===1);
 if(ok===1){btn.classList.remove('bz-pulse');void btn.offsetWidth;btn.classList.add('bz-pulse')}}
window.__bzYt={ok:function(id,ok){mark(id,ok?1:2)}};
var t=0;new MutationObserver(function(){if(!t)t=setTimeout(function(){t=0;place()},400)}).observe(D,{childList:true,subtree:true});
addEventListener('yt-navigate-finish',function(){setTimeout(place,300)});
})();
