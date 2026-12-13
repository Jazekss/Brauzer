// Paslēpto elementu labošana lapā: paslēptie elementi uz brīdi redzami, apvilkti; klikšķis atzīmē (zaļš = rādīt atkal),
// "Rādīt atzīmētos" nosūta noteikumus dzēšanai. Pārlūks pēc tam lapu pārlādē.
(function(){if(window.__bzEdit)return;var D=document;
function post(o){try{window.chrome.webview.postMessage(JSON.stringify(o))}catch(e){}}
window.__bzEdit={start:function(rules,T){
 var sts=[].slice.call(D.querySelectorAll('style[data-bz-hide]'));sts.forEach(function(s){s.disabled=true});
 var box=D.createElement('div');box.setAttribute('popover','manual');
 box.style.cssText='position:fixed;inset:0;width:100vw;height:100vh;max-width:none;max-height:none;margin:0;padding:0;border:0;background:transparent;pointer-events:none;overflow:visible';
 D.documentElement.appendChild(box);try{box.showPopover()}catch(e){box.style.zIndex='2147483647'}
 var marks=[],sel={},n=0;
 rules.forEach(function(r,ri){var els=[];try{els=[].slice.call(D.querySelectorAll(r.s))}catch(e){}
  els.forEach(function(el){var m=D.createElement('div');
   m.style.cssText='position:fixed;box-sizing:border-box;border:2px dashed #e53935;background:rgba(229,57,53,.12);border-radius:3px;pointer-events:auto;cursor:pointer';
   var lb=D.createElement('div');lb.textContent=r.s;
   lb.style.cssText='position:absolute;left:-2px;top:-19px;font:11px Consolas,monospace;background:#e53935;color:#fff;padding:1px 5px;border-radius:3px;white-space:nowrap;max-width:320px;overflow:hidden;text-overflow:ellipsis';
   m.appendChild(lb);
   m.addEventListener('click',function(e){e.preventDefault();e.stopPropagation();sel[ri]=!sel[ri];paint()},true);
   box.appendChild(m);marks.push({el:el,m:m,ri:ri})})});
 var bar=D.createElement('div');
 bar.style.cssText='position:fixed;left:50%;bottom:20px;transform:translateX(-50%);pointer-events:auto;background:#202124;color:#fff;font:13px "Segoe UI",sans-serif;padding:10px 12px 10px 16px;border-radius:12px;box-shadow:0 6px 24px rgba(0,0,0,.45);display:flex;gap:10px;align-items:center;white-space:nowrap';
 var info=D.createElement('span'),ok=D.createElement('button'),no=D.createElement('button');
 [ok,no].forEach(function(b){b.type='button';b.style.cssText='all:unset;cursor:pointer;padding:6px 14px;border-radius:8px;font:600 13px "Segoe UI",sans-serif'});
 ok.style.background='#22c55e';ok.style.color='#06210f';no.style.background='rgba(255,255,255,.14)';no.textContent=T.close;
 bar.appendChild(info);bar.appendChild(ok);bar.appendChild(no);box.appendChild(bar);
 function count(){var c=0;for(var k in sel)if(sel[k])c++;return c}
 function paint(){marks.forEach(function(k){var on=!!sel[k.ri];k.m.style.borderColor=on?'#22c55e':'#e53935';k.m.style.borderStyle=on?'solid':'dashed';
   k.m.style.background=on?'rgba(34,197,94,.2)':'rgba(229,57,53,.12)';k.m.firstChild.style.background=on?'#16a34a':'#e53935'});
  var c=count();info.textContent=marks.length?T.info.replace('{0}',rules.length):T.none;ok.textContent=T.show.replace('{0}',c);ok.style.opacity=c?'1':'.45';ok.style.pointerEvents=c?'auto':'none'}
 function place(){marks.forEach(function(k){var r=k.el.getBoundingClientRect();if(r.width<2&&r.height<2){k.m.style.display='none';return}
   k.m.style.display='block';k.m.style.left=r.left+'px';k.m.style.top=r.top+'px';k.m.style.width=r.width+'px';k.m.style.height=r.height+'px'})}
 function end(){clearInterval(iv);removeEventListener('scroll',place,true);removeEventListener('resize',place);box.remove();sts.forEach(function(s){s.disabled=false});window.__bzEdit=null}
 ok.addEventListener('click',function(){var out=[];rules.forEach(function(r,i){if(sel[i])out.push(r)});end();post({t:'unhide',rules:out})});
 no.addEventListener('click',function(){end();post({t:'unhidex'})});
 addEventListener('scroll',place,true);addEventListener('resize',place);var iv=setInterval(place,500);
 place();paint();
 var first=marks.filter(function(k){return k.m.style.display!=='none'})[0];if(first)first.el.scrollIntoView({block:'center'});
}};
})();
