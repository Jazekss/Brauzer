// Raksta atrašana lasīšanas režīmam – tas pats algoritms, kas Android versijā (Reader.kt ReaderJs.EXTRACT)
(function(){
var D=document;
function txt(e){return (e.innerText||e.textContent||'').replace(/\s+/g,' ').trim()}
var map=new Map();
D.querySelectorAll('p, pre, blockquote').forEach(function(p){var t=txt(p);if(t.length<40)return;var s=1+Math.min(t.length/100,3)+(t.split(',').length-1)*0.3;
 var par=p.parentElement;if(!par)return;map.set(par,(map.get(par)||0)+s);var gp=par.parentElement;if(gp)map.set(gp,(map.get(gp)||0)+s/2)});
var best=null,bs=0;
map.forEach(function(v,k){var c=(String(k.className)+' '+k.id).toLowerCase();
 if(/comment|footer|sidebar|related|promo|share|widget|teaser/.test(c))v*=0.3;
 if(/article|content|story|post|entry|text|body|main/.test(c))v*=1.25;
 if(k.tagName==='ARTICLE'||k.getAttribute('itemprop')==='articleBody')v*=1.4;
 if(v>bs){bs=v;best=k}});
if(!best)return JSON.stringify({ok:false});
function esc(s){return s.replace(/[&<>"]/g,function(c){return{'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;'}[c]})}
var KEEP=/^(P|H1|H2|H3|H4|H5|H6|UL|OL|LI|BLOCKQUOTE|PRE|FIGURE|FIGCAPTION|B|STRONG|EM|I|TABLE|THEAD|TBODY|TR|TD|TH|CODE|SUP|SUB)$/;
var SKIP=/^(SCRIPT|STYLE|NOSCRIPT|IFRAME|FORM|BUTTON|NAV|ASIDE|FOOTER|SVG|INPUT|SELECT|TEXTAREA|VIDEO|AUDIO|CANVAS|OBJECT|EMBED|HEADER)$/;
var JUNK=/share|social|related|comment|advert|promo|newsletter|banner|subscribe|cookie|paywall|teaser|recommend/;
function walk(n){
 if(n.nodeType===3)return esc(n.nodeValue);
 if(n.nodeType!==1)return '';
 var tg=n.tagName;if(SKIP.test(tg))return '';
 var cs=getComputedStyle(n);if(cs.display==='none'||cs.visibility==='hidden')return '';
 var c=(String(n.className)+' '+n.id).toLowerCase();if(tg!=='P'&&JUNK.test(c))return '';
 if(tg==='IMG'){var src=n.currentSrc||n.src||n.getAttribute('data-src')||'';if(!/^https?:/.test(src)||(n.naturalWidth||n.width)<140)return '';return '<img src="'+esc(src)+'">'}
 if(tg==='BR')return '<br>';
 var inner='';for(var k=n.firstChild;k;k=k.nextSibling)inner+=walk(k);
 if(tg==='A'){var h=n.href;return /^https?:/.test(h||'')&&inner.trim()?'<a href="'+esc(h)+'">'+inner+'</a>':inner}
 if(KEEP.test(tg)){var tl=tg.toLowerCase();if(!inner.replace(/<[^>]+>/g,'').trim()&&inner.indexOf('<img')<0)return '';return '<'+tl+'>'+inner+'</'+tl+'>'}
 if(/block|flex|grid|table|list-item/.test(cs.display))return inner.trim()?'<div>'+inner+'</div>':'';
 return inner}
var html=walk(best);
// Ievads (lead) bieži ir ārpus raksta teksta bloka – pievieno, ja tas ir pirms tā
var lead=null;D.querySelectorAll('[class*="lead" i],[class*="intro" i],[class*="summary" i],[class*="perex" i],[class*="excerpt" i],[class*="standfirst" i]').forEach(function(e){
 if(lead||best.contains(e)||e.contains(best))return;var t=txt(e);if(t.length<60||t.length>1500)return;
 if(!(e.compareDocumentPosition(best)&Node.DOCUMENT_POSITION_FOLLOWING))return;if(e.closest('nav,header,footer,aside,a'))return;lead=e});
if(lead)html='<p><b>'+esc(txt(lead))+'</b></p>'+html;
var meta=function(s){var m=D.querySelector(s);return m?(m.content||'').trim():''};
var title=meta('meta[property="og:title"]')||(D.querySelector('h1')?txt(D.querySelector('h1')):'')||D.title;
var site=meta('meta[property="og:site_name"]')||location.hostname.replace(/^www\./,'');
var by=meta('meta[name="author"]');
var hero=meta('meta[property="og:image"]');
var tmp=D.createElement('div');tmp.innerHTML=html;
var h1=tmp.querySelector('h1');if(h1&&txt(h1)===title)h1.remove();
var paras=[],i=0;
tmp.querySelectorAll('h1,h2,h3,h4,h5,h6,p,li,blockquote,pre,figcaption,td,div').forEach(function(e){
 if(e.querySelector('h1,h2,h3,h4,h5,h6,p,li,blockquote,pre,figcaption,td,div'))return;
 var t=(e.textContent||'').replace(/\s+/g,' ').trim();if(t.length<2)return;e.setAttribute('id','r'+i);paras.push(t);i++});
var words=paras.join(' ').split(' ').length;
if(words<120)return JSON.stringify({ok:false});
if(hero&&!tmp.querySelector('img'))tmp.insertAdjacentHTML('afterbegin','<img src="'+esc(hero)+'">');
return JSON.stringify({ok:true,title:title,site:site,by:by,lang:(D.documentElement.lang||'').slice(0,5),html:tmp.innerHTML,paras:[title].concat(paras),words:words});
})()
