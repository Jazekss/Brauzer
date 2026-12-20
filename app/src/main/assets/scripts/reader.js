// Raksta atrašana lasīšanas režīmam – kopīgs Android (Reader.kt) un Windows (Reader.cs) versijai.
// Atgriež JSON: {ok, title, site, by, lang, html (tikai droši tagi), paras (teksti runai), words}
(function(){
var D=document;
function txt(e){return (e.innerText||e.textContent||'').replace(/\s+/g,' ').trim()}
function cls(e){return (String(e.className&&e.className.baseVal!==undefined?e.className.baseVal:e.className)+' '+e.id).toLowerCase()}
// sīkdatņu / piekrišanas / abonēšanas logi – nekad nav raksts
var CMP=/consent|cookie|gdpr|cmp-|cmp_|qc-cmp|didomi|onetrust|usercentrics|sp_message|fc-consent|privacy-?(banner|notice|modal)|newsletter-?(modal|popup)/;
function junkBox(e){for(var n=e;n&&n!==D.body;n=n.parentElement){if(n.getAttribute&&(n.getAttribute('role')==='dialog'||n.getAttribute('aria-modal')==='true'))return true;if(CMP.test(cls(n)))return true;
 var cs=getComputedStyle(n);if(cs.position==='fixed'&&n.offsetHeight>100)return true}return false}
var map=new Map();
function score(p,t){var s=1+Math.min(t.length/100,3)+(t.split(',').length-1)*0.3;
 var par=p.parentElement;if(!par)return;map.set(par,(map.get(par)||0)+s);var gp=par.parentElement;if(gp)map.set(gp,(map.get(gp)||0)+s/2)}
D.querySelectorAll('p, pre, blockquote').forEach(function(p){var t=txt(p);if(t.length<40||junkBox(p))return;score(p,t)});
// lapas bez <p>: teksta bloki (div/span/section), kuros nav citu bloku
if(map.size<3)D.querySelectorAll('div, section, span').forEach(function(e){if(e.children.length>6)return;if(e.querySelector('div,p,section,ul,ol,table,article'))return;var t=txt(e);if(t.length<80||junkBox(e))return;score(e,t)});
var best=null,bs=0;
map.forEach(function(v,k){var c=cls(k);
 if(/comment|footer|sidebar|related|promo|share|widget|teaser/.test(c))v*=0.3;
 if(/article|content|story|post|entry|text|body|main/.test(c))v*=1.25;
 if(k.tagName==='ARTICLE'||k.getAttribute('itemprop')==='articleBody')v*=1.4;
 if(v>bs){bs=v;best=k}});
function esc(s){return s.replace(/[&<>"]/g,function(c){return{'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;'}[c]})}
var KEEP=/^(P|H1|H2|H3|H4|H5|H6|UL|OL|LI|BLOCKQUOTE|PRE|FIGURE|FIGCAPTION|B|STRONG|EM|I|TABLE|THEAD|TBODY|TR|TD|TH|CODE|SUP|SUB)$/;
var SKIP=/^(SCRIPT|STYLE|NOSCRIPT|IFRAME|FORM|BUTTON|NAV|ASIDE|FOOTER|SVG|INPUT|SELECT|TEXTAREA|VIDEO|AUDIO|CANVAS|OBJECT|EMBED|HEADER|DIALOG)$/;
var JUNK=/share|social|related|comment|advert|promo|newsletter|banner|subscribe|cookie|consent|paywall|teaser|recommend/;
function walk(n){
 if(n.nodeType===3)return esc(n.nodeValue);
 if(n.nodeType!==1)return '';
 var tg=n.tagName;if(SKIP.test(tg))return '';
 var cs=getComputedStyle(n);if(cs.display==='none'||cs.visibility==='hidden')return '';
 if(n.getAttribute('role')==='dialog'||n.getAttribute('aria-modal')==='true')return '';
 var c=cls(n);if(tg!=='P'&&JUNK.test(c))return '';
 if(tg==='IMG'){var src=n.currentSrc||n.src||n.getAttribute('data-src')||'';if(!/^https?:/.test(src)||(n.naturalWidth||n.width)<140)return '';return '<img src="'+esc(src)+'">'}
 if(tg==='BR')return '<br>';
 var inner='';for(var k=n.firstChild;k;k=k.nextSibling)inner+=walk(k);
 if(tg==='A'){var h=n.href;return /^https?:/.test(h||'')&&inner.trim()?'<a href="'+esc(h)+'">'+inner+'</a>':inner}
 if(KEEP.test(tg)){var tl=tg.toLowerCase();if(!inner.replace(/<[^>]+>/g,'').trim()&&inner.indexOf('<img')<0)return '';return '<'+tl+'>'+inner+'</'+tl+'>'}
 if(/block|flex|grid|table|list-item/.test(cs.display))return inner.trim()?'<div>'+inner+'</div>':'';
 return inner}
var meta=function(s){var m=D.querySelector(s);return m?(m.content||'').trim():''};
var title=meta('meta[property="og:title"]')||(D.querySelector('h1')?txt(D.querySelector('h1')):'')||D.title;
function build(root){
 var html=walk(root);
 // Ievads (lead) bieži ir ārpus raksta teksta bloka – pievieno, ja tas ir pirms tā
 var lead=null;D.querySelectorAll('[class*="lead" i],[class*="intro" i],[class*="summary" i],[class*="perex" i],[class*="excerpt" i],[class*="standfirst" i]').forEach(function(e){
  if(lead||root.contains(e)||e.contains(root))return;var t=txt(e);if(t.length<60||t.length>1500)return;
  if(!(e.compareDocumentPosition(root)&Node.DOCUMENT_POSITION_FOLLOWING))return;if(e.closest('nav,header,footer,aside,a')||junkBox(e))return;lead=e});
 if(lead)html='<p><b>'+esc(txt(lead))+'</b></p>'+html;
 var tmp=D.createElement('div');tmp.innerHTML=html;
 var h1=tmp.querySelector('h1');if(h1&&txt(h1)===title)h1.remove();
 var paras=[],i=0;
 tmp.querySelectorAll('h1,h2,h3,h4,h5,h6,p,li,blockquote,pre,figcaption,td,div').forEach(function(e){
  if(e.querySelector('h1,h2,h3,h4,h5,h6,p,li,blockquote,pre,figcaption,td,div'))return;
  var t=(e.textContent||'').replace(/\s+/g,' ').trim();if(t.length<2)return;e.setAttribute('id','r'+i);paras.push(t);i++});
 return {tmp:tmp,paras:paras,words:paras.join(' ').split(' ').length}}
var r=best?build(best):null;
// neizdevās – raksta bloks pēc ierastajiem nosaukumiem
if(!r||r.words<80){var alt=D.querySelector('[itemprop="articleBody"],article [class*="article-body" i],[class*="article-body" i],[class*="article__body" i],[class*="story-body" i],[class*="post-content" i],[class*="entry-content" i],article,main,[role="main"]');
 if(alt&&alt!==best){var r2=build(alt);if(!r||r2.words>r.words)r=r2}}
if(!r||r.words<60)return JSON.stringify({ok:false});
var site=meta('meta[property="og:site_name"]')||location.hostname.replace(/^www\./,'');
var by=meta('meta[name="author"]');
var hero=meta('meta[property="og:image"]');
if(hero&&!r.tmp.querySelector('img'))r.tmp.insertAdjacentHTML('afterbegin','<img src="'+esc(hero)+'">');
// valoda runai: lapas norāde var būt nepareiza (piem. tulkošanas skripti) – pārbauda pēc burtiem
var text=r.paras.join(' ').slice(0,4000),lang=(D.documentElement.lang||meta('meta[property="og:locale"]')||'').slice(0,5).replace('_','-');
function cnt(re){var m=text.match(re);return m?m.length:0}
var n=Math.max(1,text.length);
if(cnt(/[āēīūķļņģ]/gi)/n>0.01)lang='lv';else if(cnt(/[ąęėįųš]/gi)/n>0.01&&cnt(/[ā]/gi)===0)lang='lt';else if(cnt(/[õ]/gi)/n>0.003)lang='et';
else if(cnt(/[а-яё]/gi)/n>0.3)lang=cnt(/[іїєґ]/gi)/n>0.005?'uk':'ru';
return JSON.stringify({ok:true,title:title,site:site,by:by,lang:lang,html:r.tmp.innerHTML,paras:[title].concat(r.paras),words:r.words});
})()
