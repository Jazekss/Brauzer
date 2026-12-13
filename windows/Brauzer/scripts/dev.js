// Brauzer izstrādātāja rīki – lapas puse. Tiek ielikts TIKAI, kad cilnei atver izstrādātāja rīkus.
// Visas funkcijas atgriež JSON-draudzīgus datus; notikumi uz pārlūku: postMessage({t:'dev', ev, data}).
(function(){if(window.__bzDev)return;var D=document,W=window;
function post(ev,data){try{W.chrome.webview.postMessage(JSON.stringify({t:'dev',ev:ev,data:data}))}catch(e){}}
var ROOT=null;function root(){if(ROOT&&ROOT.isConnected)return ROOT;ROOT=D.createElement('bz-dev');ROOT.setAttribute('popover','manual');
 ROOT.style.cssText='all:initial;position:fixed;inset:0;width:100vw;height:100vh;max-width:none;max-height:none;margin:0;padding:0;border:0;background:transparent;pointer-events:none;overflow:visible;z-index:2147483647';
 D.documentElement.appendChild(ROOT);try{ROOT.showPopover()}catch(e){}return ROOT}
function box(css){var b=D.createElement('div');b.style.cssText='position:fixed;pointer-events:none;box-sizing:border-box;'+css;root().appendChild(b);return b}

// ---------- Krāsas ----------
function parse(c){var m=/rgba?\(([\d.]+)[, ]+([\d.]+)[, ]+([\d.]+)(?:[,/ ]+([\d.]+%?))?\)/.exec(c||'');if(!m)return null;var a=m[4]==null?1:(m[4].slice(-1)==='%'?parseFloat(m[4])/100:+m[4]);return{r:+m[1],g:+m[2],b:+m[3],a:a}}
function hex2(n){return('0'+Math.round(n).toString(16)).slice(-2)}
function fmt(o){if(!o)return null;var r=o.r/255,g=o.g/255,b=o.b/255,mx=Math.max(r,g,b),mn=Math.min(r,g,b),l=(mx+mn)/2,s=0,h=0,d=mx-mn;
 if(d){s=l>.5?d/(2-mx-mn):d/(mx+mn);h=mx===r?(g-b)/d+(g<b?6:0):mx===g?(b-r)/d+2:(r-g)/d+4;h*=60}
 function lin(c){return c<=.04045?c/12.92:Math.pow((c+.055)/1.055,2.4)}var R=lin(r),G=lin(g),B=lin(b);
 var L=Math.cbrt(.4122214708*R+.5363325363*G+.0514459929*B),M=Math.cbrt(.2119034982*R+.6806995451*G+.1073969566*B),S=Math.cbrt(.0883024619*R+.2817188376*G+.6299787005*B);
 var ol=.2104542553*L+.793617785*M-.0040720468*S,oa=1.9779984951*L-2.428592205*M+.4505937099*S,ob=.0259040371*L+.7827717662*M-.808675766*S,oc=Math.sqrt(oa*oa+ob*ob),oh=(Math.atan2(ob,oa)*180/Math.PI+360)%360;
 var a=o.a<1;return{hex:'#'+hex2(o.r)+hex2(o.g)+hex2(o.b)+(a?hex2(o.a*255):''),rgb:a?'rgba('+o.r+', '+o.g+', '+o.b+', '+(+o.a.toFixed(2))+')':'rgb('+o.r+', '+o.g+', '+o.b+')',
  hsl:'hsl('+Math.round(h)+', '+Math.round(s*100)+'%, '+Math.round(l*100)+'%'+(a?', '+(+o.a.toFixed(2)):'')+')',oklch:'oklch('+(ol*100).toFixed(1)+'% '+oc.toFixed(3)+' '+oh.toFixed(1)+(a?' / '+(+o.a.toFixed(2)):'')+')',a:o.a}}
function colors(){var map={},els=D.querySelectorAll('body *'),n=Math.min(els.length,6000);
 function add(c,k){var o=parse(c);if(!o||o.a===0)return;var f=fmt(o);var e=map[f.hex]||(map[f.hex]={c:f,n:0,k:{}});e.n++;e.k[k]=1}
 for(var i=0;i<n;i++){var s=getComputedStyle(els[i]);add(s.color,'text');add(s.backgroundColor,'bg');if(parseFloat(s.borderTopWidth))add(s.borderTopColor,'border')}
 add(getComputedStyle(D.body).backgroundColor,'bg');
 return Object.keys(map).map(function(k){var e=map[k];return{c:e.c,n:e.n,k:Object.keys(e.k)}}).sort(function(a,b){return b.n-a.n}).slice(0,60)}
async function eyedrop(){if(!W.EyeDropper)return{err:'EyeDropper'};try{var r=await new EyeDropper().open();var h=r.sRGBHex;var o=h.startsWith('#')?{r:parseInt(h.substr(1,2),16),g:parseInt(h.substr(3,2),16),b:parseInt(h.substr(5,2),16),a:1}:parse(h);return fmt(o)}catch(e){return{err:'cancel'}}}

// ---------- Elementu izvēle ----------
function sel(el){if(el.id&&/^[A-Za-z][\w-]*$/.test(el.id)&&D.querySelectorAll('#'+el.id).length===1)return'#'+el.id;var p=[];
 while(el&&el.nodeType===1&&el!==D.documentElement){var s=el.nodeName.toLowerCase();if(el.id&&/^[A-Za-z][\w-]*$/.test(el.id)){p.unshift('#'+el.id);break}
  var cl=[].filter.call(el.classList,function(c){return/^[A-Za-z_][\w-]*$/.test(c)&&!/^(bz-|is-|has-)/.test(c)}).slice(0,2);if(cl.length)s+='.'+cl.join('.');
  var par=el.parentElement;if(par){var same=[].filter.call(par.children,function(x){return x.nodeName===el.nodeName});if(same.length>1)s+=':nth-of-type('+(same.indexOf(el)+1)+')'}
  p.unshift(s);if(D.querySelectorAll(p.join(' > ')).length===1)break;el=par}return p.join(' > ')}
function xpath(el){var p=[];for(;el&&el.nodeType===1;el=el.parentNode){var i=1;for(var s=el.previousElementSibling;s;s=s.previousElementSibling)if(s.nodeName===el.nodeName)i++;p.unshift(el.nodeName.toLowerCase()+'['+i+']')}return'/'+p.join('/')}
var KEYS=['display','position','top','right','bottom','left','z-index','width','height','min-width','max-width','min-height','max-height','margin','padding','box-sizing',
 'flex-direction','flex-wrap','justify-content','align-items','align-content','gap','flex','grid-template-columns','grid-template-rows','grid-column','grid-row',
 'font-family','font-size','font-weight','font-style','line-height','letter-spacing','text-align','text-transform','text-decoration','white-space','color',
 'background-color','background-image','background-size','background-position','background-repeat','border','border-radius','box-shadow','opacity','overflow','transform','transition','cursor','outline'];
function cssOf(el){var s=getComputedStyle(el),ref=D.createElement(el.nodeName);ref.style.cssText='all:revert';root().appendChild(ref);var r=getComputedStyle(ref),out=[];
 KEYS.forEach(function(k){var v=s.getPropertyValue(k);if(!v)return;if(v===r.getPropertyValue(k)&&!/^(display|width|height|font-size|color|font-family)$/.test(k))return;
  if(k==='border'&&!parseFloat(s.borderTopWidth))return;out.push('  '+k+': '+v+';')});ref.remove();return sel(el)+' {\n'+out.join('\n')+'\n}'}
function rulesOf(el){var out=[];[].forEach.call(D.styleSheets,function(sh){var rs;try{rs=sh.cssRules}catch(e){return}walk(rs)});
 function walk(rs){[].forEach.call(rs,function(r){if(r.selectorText){try{if(el.matches(r.selectorText))out.push(r.cssText)}catch(e){}}else if(r.cssRules&&r.media){var o=out.length;walk(r.cssRules);if(out.length>o){var inner=out.splice(o);out.push('@media '+r.media.mediaText+' {\n  '+inner.join('\n  ')+'\n}')}}})}
 return out}
function snippet(el){var all=[el].concat([].slice.call(el.querySelectorAll('*'),0,150)),seen={},css=[];
 all.forEach(function(e){rulesOf(e).forEach(function(r){if(!seen[r]){seen[r]=1;css.push(r)}})});
 return'<style>\n'+css.join('\n')+'\n</style>\n'+el.outerHTML}
function info(el){var r=el.getBoundingClientRect(),s=getComputedStyle(el);
 return{tag:el.nodeName.toLowerCase(),id:el.id,cls:[].join.call(el.classList,' '),sel:sel(el),xpath:xpath(el),w:Math.round(r.width*10)/10,h:Math.round(r.height*10)/10,x:Math.round(r.left+scrollX),y:Math.round(r.top+scrollY),
  margin:s.margin,padding:s.padding,border:s.borderWidth,display:s.display,position:s.position,font:s.fontWeight+' '+s.fontSize+'/'+s.lineHeight+' '+s.fontFamily,
  color:fmt(parse(s.color)),bg:fmt(parse(s.backgroundColor)),radius:s.borderRadius,z:s.zIndex,text:(el.innerText||'').trim().slice(0,200),
  html:el.outerHTML.length,children:el.children.length,
  contrast:contrast(s.color,bgOf(el)),attrs:[].slice.call(el.attributes,0,20).map(function(a){return a.name+'="'+a.value.slice(0,120)+'"'})}}
function bgOf(el){for(;el&&el.nodeType===1;el=el.parentElement){var c=parse(getComputedStyle(el).backgroundColor);if(c&&c.a>0)return c}return{r:255,g:255,b:255,a:1}}
function contrast(fg,bg){var a=parse(fg);if(!a)return null;function L(c){function f(v){v/=255;return v<=.03928?v/12.92:Math.pow((v+.055)/1.055,2.4)}return .2126*f(c.r)+.7152*f(c.g)+.0722*f(c.b)}
 var x=L(a),y=L(bg),r=(Math.max(x,y)+.05)/(Math.min(x,y)+.05);return Math.round(r*100)/100}
var cur=null,picking=false,hov=null,boxes={};
function paint(el){if(!boxes.m){boxes.m=box('background:rgba(246,178,107,.35)');boxes.p=box('background:rgba(147,196,125,.35)');boxes.c=box('background:rgba(111,168,220,.35)');
  boxes.t=box('font:11px Consolas,monospace;background:#202124;color:#fff;padding:3px 7px;border-radius:4px;white-space:nowrap')}
 if(!el){['m','p','c','t'].forEach(function(k){boxes[k].style.display='none'});return}
 var r=el.getBoundingClientRect(),s=getComputedStyle(el);function px(v){return parseFloat(v)||0}
 var mt=px(s.marginTop),mr=px(s.marginRight),mb=px(s.marginBottom),ml=px(s.marginLeft),pt=px(s.paddingTop)+px(s.borderTopWidth),pr=px(s.paddingRight)+px(s.borderRightWidth),pb=px(s.paddingBottom)+px(s.borderBottomWidth),pl=px(s.paddingLeft)+px(s.borderLeftWidth);
 function at(b,x,y,w,h){b.style.display='block';b.style.left=x+'px';b.style.top=y+'px';b.style.width=Math.max(0,w)+'px';b.style.height=Math.max(0,h)+'px'}
 at(boxes.m,r.left-ml,r.top-mt,r.width+ml+mr,r.height+mt+mb);at(boxes.p,r.left,r.top,r.width,r.height);at(boxes.c,r.left+pl,r.top+pt,r.width-pl-pr,r.height-pt-pb);
 boxes.t.style.display='block';boxes.t.textContent=sel(el).split(' > ').pop()+'  '+Math.round(r.width)+'×'+Math.round(r.height);
 var ty=r.top-24<0?r.bottom+4:r.top-24;boxes.t.style.left=Math.max(2,Math.min(r.left,innerWidth-260))+'px';boxes.t.style.top=ty+'px';boxes.t.style.height='auto';boxes.t.style.width='auto'}
function under(e){var l=D.elementsFromPoint(e.clientX,e.clientY);for(var i=0;i<l.length;i++)if(l[i].nodeName!=='BZ-DEV'&&!(ROOT&&ROOT.contains(l[i])))return l[i];return null}
function mv(e){if(!picking)return;var el=under(e);if(el&&el!==hov){hov=el;paint(el)}}
function dn(e){if(!picking)return;e.preventDefault();e.stopPropagation();e.stopImmediatePropagation();var el=under(e)||hov;picking=false;D.documentElement.style.cursor='';if(el){setCur(el)}}
function blk(e){if(picking){e.preventDefault();e.stopPropagation();e.stopImmediatePropagation()}}
function key(e){if(picking&&e.key==='Escape'){picking=false;paint(cur);post('pickx')}}
addEventListener('pointermove',mv,true);addEventListener('pointerdown',dn,true);['click','mousedown','mouseup','pointerup','contextmenu'].forEach(function(t){addEventListener(t,blk,true)});addEventListener('keydown',key,true);
addEventListener('scroll',function(){if(cur&&!picking)paint(cur)},true);addEventListener('resize',function(){if(cur)paint(cur)});
function setCur(el){cur=el;W.$bz=el;paint(el);post('pick',info(el))}

// ---------- Pārklājumi ----------
var ST={};function style(id,css){if(ST[id]){ST[id].remove();delete ST[id];return false}var s=D.createElement('style');s.textContent=css;(D.head||D.documentElement).appendChild(s);ST[id]=s;return true}
var gridEl=null;
function grid(){if(gridEl){gridEl.remove();gridEl=null;return false}gridEl=box('inset:0;width:100vw;height:100vh;background-image:linear-gradient(rgba(255,0,80,.13) 1px,transparent 1px),linear-gradient(90deg,rgba(255,0,80,.13) 1px,transparent 1px),linear-gradient(rgba(255,0,80,.28) 1px,transparent 1px),linear-gradient(90deg,rgba(255,0,80,.28) 1px,transparent 1px);background-size:8px 8px,8px 8px,64px 64px,64px 64px');return true}
var cssOff=null;
function toggleCss(){if(cssOff){cssOff.forEach(function(x){x.s.disabled=x.d});cssOff=null;return false}cssOff=[].map.call(D.styleSheets,function(s){var d=s.disabled;s.disabled=true;return{s:s,d:d}});return true}

// ---------- Saraksti ----------
function fonts(){var m={},els=D.querySelectorAll('body *'),n=Math.min(els.length,6000);
 for(var i=0;i<n;i++){var e=els[i];if(!e.childNodes.length||![].some.call(e.childNodes,function(c){return c.nodeType===3&&c.textContent.trim()}))continue;var s=getComputedStyle(e);
  var k=s.fontFamily.split(',')[0].replace(/["']/g,'').trim();var o=m[k]||(m[k]={family:s.fontFamily,n:0,sizes:{},weights:{},sample:''});o.n++;o.sizes[s.fontSize]=1;o.weights[s.fontWeight]=1;if(!o.sample)o.sample=e.textContent.trim().slice(0,40)}
 var loaded=[];try{D.fonts.forEach(function(f){if(f.status==='loaded')loaded.push(f.family.replace(/["']/g,'')+' '+f.weight+' '+f.style)})}catch(e){}
 return{used:Object.keys(m).map(function(k){var o=m[k];return{name:k,family:o.family,n:o.n,sizes:Object.keys(o.sizes).sort(function(a,b){return parseFloat(a)-parseFloat(b)}),weights:Object.keys(o.weights).sort(),sample:o.sample}}).sort(function(a,b){return b.n-a.n}),loaded:loaded}}
function images(){var res={};performance.getEntriesByType('resource').forEach(function(r){res[r.name]=r.transferSize||r.encodedBodySize||0});
 return[].slice.call(D.images,0,300).map(function(i){var r=i.getBoundingClientRect(),dpr=devicePixelRatio||1,src=i.currentSrc||i.src;
  return{src:src,w:Math.round(r.width),h:Math.round(r.height),nw:i.naturalWidth,nh:i.naturalHeight,alt:i.hasAttribute('alt')?i.alt:null,lazy:i.loading,bytes:res[src]||0,
   big:i.naturalWidth>r.width*dpr*1.6&&r.width>0&&i.naturalWidth>200,visible:r.width>0&&r.height>0}})}
function meta(){function m(n){var e=D.querySelector('meta[name="'+n+'"],meta[property="'+n+'"]');return e?e.content:null}
 var h=[].slice.call(D.querySelectorAll('h1,h2,h3,h4,h5,h6'),0,200).map(function(e){return{l:+e.nodeName[1],t:e.textContent.trim().replace(/\s+/g,' ').slice(0,120)}});
 var og=[].slice.call(D.querySelectorAll('meta[property^="og:"],meta[name^="twitter:"]')).map(function(e){return(e.getAttribute('property')||e.name)+' = '+e.content});
 var can=D.querySelector('link[rel=canonical]'),ic=D.querySelector('link[rel~=icon]');
 return{title:D.title,desc:m('description'),robots:m('robots'),viewport:m('viewport'),lang:D.documentElement.lang,charset:D.characterSet,canonical:can&&can.href,icon:ic&&ic.href,
  og:og,headings:h,links:D.links.length,noAlt:[].filter.call(D.images,function(i){return!i.hasAttribute('alt')}).length,
  jsonld:[].map.call(D.querySelectorAll('script[type="application/ld+json"]'),function(s){return s.textContent.trim().slice(0,400)})}}
function perf(){var nav=performance.getEntriesByType('navigation')[0]||{},res=performance.getEntriesByType('resource'),by={},tot=0;
 res.forEach(function(r){var k=r.initiatorType||'other';var b=r.transferSize||0;by[k]=by[k]||{n:0,b:0};by[k].n++;by[k].b+=b;tot+=b});tot+=nav.transferSize||0;
 var lcp=0;try{var l=performance.getEntriesByType('largest-contentful-paint');if(l.length)lcp=l[l.length-1].startTime}catch(e){}
 var fcp=0;performance.getEntriesByType('paint').forEach(function(p){if(p.name==='first-contentful-paint')fcp=p.startTime});
 var slow=res.slice().sort(function(a,b){return b.duration-a.duration}).slice(0,8).map(function(r){return{u:r.name,ms:Math.round(r.duration),b:r.transferSize||0}});
 return{ttfb:Math.round(nav.responseStart||0),dcl:Math.round(nav.domContentLoadedEventEnd||0),load:Math.round(nav.loadEventEnd||0),fcp:Math.round(fcp),lcp:Math.round(lcp),
  requests:res.length+1,bytes:tot,by:by,dom:D.getElementsByTagName('*').length,slow:slow,mem:performance.memory?Math.round(performance.memory.usedJSHeapSize/1048576):null}}
function storage(){function ls(st){var o=[];try{for(var i=0;i<st.length;i++){var k=st.key(i);o.push({k:k,v:(st.getItem(k)||'').slice(0,200),n:(st.getItem(k)||'').length})}}catch(e){}return o}
 return{local:ls(localStorage),session:ls(sessionStorage),cookies:D.cookie?D.cookie.split(/;\s*/).map(function(c){var i=c.indexOf('=');return{k:c.slice(0,i),v:c.slice(i+1).slice(0,200)}}):[]}}

W.__bzDev={
 pick:function(){picking=true;D.documentElement.style.cursor='crosshair';return true},
 stopPick:function(){picking=false;D.documentElement.style.cursor='';paint(cur);return true},
 parent:function(){if(cur&&cur.parentElement&&cur.parentElement!==D.documentElement)setCur(cur.parentElement);return true},
 child:function(){if(cur&&cur.firstElementChild)setCur(cur.firstElementChild);return true},
 next:function(){if(cur&&cur.nextElementSibling)setCur(cur.nextElementSibling);return true},
 prev:function(){if(cur&&cur.previousElementSibling)setCur(cur.previousElementSibling);return true},
 select:function(s){var e=D.querySelector(s);if(e){e.scrollIntoView({block:'center'});setCur(e)}return!!e},
 copy:function(k){if(!cur)return null;switch(k){case'html':return cur.outerHTML;case'sel':return sel(cur);case'xpath':return xpath(cur);case'css':return cssOf(cur);
  case'rules':return rulesOf(cur).join('\n');case'snippet':return snippet(cur);case'text':return cur.innerText;case'js':return'document.querySelector('+JSON.stringify(sel(cur))+')'}return null},
 hide:function(){if(cur){cur.style.setProperty('display','none','important');paint(null)}return true},
 colors:colors,eyedrop:eyedrop,fonts:fonts,images:images,meta:meta,perf:perf,storage:storage,
 outline:function(){return style('outline','*{outline:1px solid rgba(255,0,120,.45)!important;outline-offset:-1px!important}')},
 grid:grid,css:toggleCss,
 edit:function(){D.designMode=D.designMode==='on'?'off':'on';return D.designMode==='on'},
 clearStorage:function(){try{localStorage.clear();sessionStorage.clear()}catch(e){}return true},
 end:function(){picking=false;D.documentElement.style.cursor='';Object.keys(ST).forEach(function(k){ST[k].remove()});ST={};if(cssOff)toggleCss();if(D.designMode==='on')D.designMode='off';
  if(ROOT)ROOT.remove();ROOT=null;boxes={};gridEl=null;cur=null;
  removeEventListener('pointermove',mv,true);removeEventListener('pointerdown',dn,true);['click','mousedown','mouseup','pointerup','contextmenu'].forEach(function(t){removeEventListener(t,blk,true)});removeEventListener('keydown',key,true);
  delete W.__bzDev;delete W.$bz;return true}
};
})();
