// Brauzer: video reklāmas – bez skaņas, uzreiz uz beigām, "Izlaist" tiek nospiests pats. Galvenais video netiek aiztikts.
(function(){if(window.__bzAdSkip||!/^https?:/.test(location.href))return;window.__bzAdSkip=1;
var AD=/(^|[\s_-])(ad|ads|advert|preroll|pre-roll|midroll|vast|vpaid|ima-ad|adunit|commercial)([\s_-]|$)|ad-?(showing|playing|container|player|video|slot|overlay)|fluid_(ad|nonLinear)|jw-flag-ads|vjs-ad-(playing|loading)|fp-ad|ima-ad-container|videoAdUi|kt_?ad|rmp-ad|preroll/i;
var SKIP=/^\s*(skip|skip ad|skip ads|izlaist|izlaist reklāmu|пропустить|überspringen|passer|saltar|pomiń|praleisti|jäta vahele|hoppa över|hopp over|close ad)(?![a-zа-яāčēģīķļņšūž])/i;
var PLAYER=/(^|[\s_-])(video|player|jw|vjs|fluid|plyr|kt_player|fp-|html5)/i;
function cls(e){var c=e.className;return(typeof c==='string'?c:(c&&c.baseVal)||'')+' '+(e.id||'')}
function isAdVideo(v){if(v.closest('[data-bz-ad]'))return true;var e=v,n=0;
 while(e&&e!==document.body&&n<6){var c=cls(e);if(AD.test(c)&&!/(^|\s)(head|load|read|pad|shadow|grad|add)/i.test(c))return true;e=e.parentElement;n++}
 // atskaņotājs ar reklāmas karogu (video.js, JW, Fluid, KVS u.c.)
 var p=v.closest('[class*=player],[class*=video],[id*=player]');if(p&&/ad-?(playing|showing|mode|active)|ads-?(playing|active)|jw-flag-ads|vjs-ad-playing|is-ad|playing-ad/i.test(cls(p)))return true;
 var src=v.currentSrc||v.src||'';return/\/(vast|ads?|preroll|creative)s?\/|doubleclick|googlesyndication|imasdk|adserver|exoclick|trafficjunky|juicyads|tsyndicate|magsrv|adxpremium|\/\/(ads?\d*|adserver|vast)\./i.test(src)}
// YouTube: tas pats <video> rāda gan reklāmu, gan īsto video; reklāma ir tikai tad, ja atskaņotājam ir klase ad-showing
// (ad-created u.c. paliek arī pēc reklāmas – tāpēc vispārīgā pārbaude te nederētu un pārtītu īsto video uz beigām).
var YT=/(^|\.)youtube(-nocookie)?\.com$/.test(location.hostname);
// YouTube neņem vērā skripta click() uz "Izlaist" – pārlūks nospiež pogu ar īstu klikšķi (tikai galvenajā rāmī)
function post(o){try{var s=JSON.stringify(o);if(window.chrome&&window.chrome.webview)window.chrome.webview.postMessage(s);else if(window.BzExt)window.BzExt.postMessage(s)}catch(e){}}
var lastTap=0;
function tapSkip(b){if(window.top!==window||Date.now()-lastTap<1200)return;var r=b.getBoundingClientRect();
 if(r.width<8||r.height<8||r.bottom<0||r.top>innerHeight)return;var cs=getComputedStyle(b);if(cs.visibility==='hidden'||cs.display==='none'||+cs.opacity<0.1)return;
 lastTap=Date.now();post({t:'adtap',x:Math.round(r.left+r.width/2),y:Math.round(r.top+r.height/2)})}
function ytTick(){
 var p=document.querySelector('#movie_player,.html5-video-player');var v=p&&p.querySelector('video');if(!v)return;
 var ad=/(^|\s)(ad-showing|ad-interrupting)(\s|$)/.test(p.className);
 if(ad){if(!v.dataset.bzAd){v.dataset.bzAd=1;v.dataset.bzMuted=v.muted?1:0;v.dataset.bzRate=v.playbackRate}
  v.muted=true;try{v.playbackRate=16}catch(e){}
  if(isFinite(v.duration)&&v.duration>0&&v.currentTime<v.duration-0.3){try{v.currentTime=v.duration-0.1}catch(e){}}
  if(v.paused&&v.readyState>1){var q=v.play();q&&q.catch&&q.catch(function(){})}
  document.querySelectorAll('.ytp-skip-ad-button,.ytp-ad-skip-button,.ytp-ad-skip-button-modern,.ytp-ad-skip-button-slot button,.ytm-skip-ad-button,[class*=skip-ad] button,button[class*=skip-ad]').forEach(function(b){try{b.click()}catch(e){}tapSkip(b)});
  document.querySelectorAll('.ytp-ad-overlay-close-button').forEach(function(b){try{b.click()}catch(e){}});
 }else if(v.dataset.bzAd){delete v.dataset.bzAd;v.muted=v.dataset.bzMuted==='1';try{v.playbackRate=parseFloat(v.dataset.bzRate)||1}catch(e){}}
}
// Reklāmas ir īsas: garāku video (īsto saturu) nekad nepārtin, pat ja atskaņotājam pēc reklāmas paliek "ad" klase
// vai tas pats <video> pēc reklāmas rāda īsto video (KVS u.c.) – citādi pēc "Izlaist" video uzreiz "beidzas".
var MAXAD=180;
function restore(v){if(!v.dataset.bzAd)return;delete v.dataset.bzAd;v.muted=v.dataset.bzMuted==='1';
 if(v.dataset.bzVol)v.volume=parseFloat(v.dataset.bzVol);try{v.playbackRate=parseFloat(v.dataset.bzRate)||1}catch(e){}}
function tick(){
 if(YT){ytTick();return}
 document.querySelectorAll('video').forEach(function(v){
  var src=v.currentSrc||v.src||'';
  if(v.dataset.bzAd&&v.dataset.bzSrc!==src)restore(v); // cits avots – reklāma beigusies
  var long=isFinite(v.duration)&&v.duration>MAXAD;
  if(long||!isAdVideo(v)){restore(v);return}
  if(!v.dataset.bzAd){v.dataset.bzAd=1;v.dataset.bzSrc=src;v.dataset.bzMuted=v.muted?1:0;v.dataset.bzVol=v.volume;v.dataset.bzRate=v.playbackRate}
  v.muted=true;v.volume=0;try{v.playbackRate=16}catch(e){}
  if(isFinite(v.duration)&&v.duration>0&&v.currentTime<v.duration-0.3){try{v.currentTime=v.duration-0.1}catch(e){}}
  if(v.paused&&v.readyState>1){var p=v.play();p&&p.catch&&p.catch(function(){})}});
 var bs=document.querySelectorAll('[class*=skip i],[id*=skip i],[aria-label*=skip i],[class*=Skip],button,[role=button],div[class*=close i]');
 for(var i=0;i<bs.length&&i<400;i++){var b=bs[i];if(b.dataset.bzSk)continue;var t=(b.innerText||b.getAttribute('aria-label')||'').trim();if(!t||t.length>30||!SKIP.test(t))continue;
  if(!b.closest('[class*=ad i],[id*=ad i],[class*=vast i],[class*=preroll i],[class*=player i],[class*=video i]'))continue;
  var r=b.getBoundingClientRect();if(r.width<4||r.height<4)continue;if(/\d/.test(t)&&!/skip|izlaist/i.test(t.replace(/\d+/g,'')))continue;
  b.dataset.bzSk=1;try{b.click()}catch(e){}}}
setInterval(tick,400);document.addEventListener('play',tick,true);document.addEventListener('loadedmetadata',tick,true);
})();
