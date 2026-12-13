// Sīkdatņu paziņojumu noraidīšana. Vecuma pārbaudes (18+) logus izlaiž – tur "Atteikties" nozīmē neieiet vietnē.
var AGE = /18\s*\+|\b18\s*(gad|year|лет)|pilngad|vecum[sa]|age verification|verify your age|are you over|adults? only|возраст|совершеннолет/i;
var COOKIE = /cookie|sīkdat|sikdat|sīkfail|sikfail|privātum|privacy|gdpr|consent|piekrišan|куки|cookies|файлы/i;
var REJECT = /^(noraidīt( visu| visas| visus)?( sīkfailus| sīkdatnes)?|nepiekrītu|noraidīt nebūtiskās|tikai (nepieciešamās|obligātās|būtiskās)( sīkdatnes)?|atteikties no visām|reject( all)?( cookies)?|decline( all)?|deny( all)?|refuse( all)?|only (necessary|essential)( cookies)?|use necessary cookies only|necessary only|continue without accepting|отклонить( все)?|только необходимые)$/i;
// Zināmās piekrišanas platformas (OneTrust, Cookiebot, Didomi, Quantcast, CookieYes, Complianz, Osano, Klaro, iubenda, consentmanager...)
var KNOWN = ['#onetrust-reject-all-handler', '#CybotCookiebotDialogBodyButtonDecline', '#didomi-notice-disagree-button',
  '.qc-cmp2-summary-buttons button[mode="secondary"]', '.cky-btn-reject', '.cmplz-deny', '.osano-cm-denyAll',
  '.cm-btn-decline', '.klaro .cm-btn-danger', '.iubenda-cs-reject-btn', '#cmpbntnotxt', '.cc-deny', '.cookie-notice-reject',
  '[data-cookiefirst-action="reject"]', '#tarteaucitronAllDenied2', '.fc-cta-do-not-consent', '[data-testid="uc-deny-all-button"]'];
var done = false, t0 = Date.now();

function visible(el) { var r = el.getBoundingClientRect(); return r.width > 0 && r.height > 0 && getComputedStyle(el).visibility !== 'hidden'; }
// Paziņojuma teksts ap pogu (pāri ēnu DOM robežām) – līdz fiksētam/dialoga konteineram
function ctxText(el) {
  var t = '', c = el, n = 0;
  while (c && n++ < 16) {
    var p = c.parentElement;
    if (!p) {
      var r = c.getRootNode && c.getRootNode();
      if (r && r.host) { t += ' ' + [].map.call(r.children, function (x) { return x.innerText || ''; }).join(' '); c = r.host; continue; }
      break;
    }
    c = p;
    if (p === document.body) break;
    var cs = getComputedStyle(p);
    if (cs.position === 'fixed' || cs.position === 'sticky' || p.getAttribute('role') === 'dialog' || p.tagName === 'DIALOG') break;
  }
  return (t + ' ' + (c && c !== document.body ? c.innerText || '' : '')).slice(0, 6000);
}
function ok(btn) {
  var t = ctxText(btn);
  return !AGE.test(t) && !AGE.test(document.title);
}
// Pogas teksts – arī ja tas nāk caur <slot> no ārējā elementa (pielāgotās pogas ēnu DOM)
function label(b) {
  var t = (b.innerText || b.value || '').replace(/\s+/g, ' ').trim();
  if (!t) { var h = b.getRootNode && b.getRootNode().host; if (h) t = (h.innerText || h.textContent || '').replace(/\s+/g, ' ').trim(); }
  return t;
}
function click(btn) {
  done = true;
  var inner = btn.shadowRoot && btn.shadowRoot.querySelector('button');
  (inner || btn).click(); brauzer.send('cookie', { host: location.hostname }); }

// Google Funding Choices (piem. oho.lv): ja nav pogas "Nepiekrītu", atver "Pārvaldības iespējas" un apstiprina izvēles
// (visi nolūki izslēgti). Lēmums saglabājas, tāpēc logs vairs neparādās katrā pārlādē. Logs var būt jau paslēpts – tas netraucē.
function fundingChoices(root) {
  var fc = root.querySelector && root.querySelector('.fc-consent-root');
  if (!fc || !fc.querySelector('.fc-cta-manage-options, .fc-cta-do-not-consent')) return false;
  done = true;
  var no = fc.querySelector('.fc-cta-do-not-consent');
  if (no) { no.click(); brauzer.send('cookie', { host: location.hostname }); return true; }
  fc.querySelector('.fc-cta-manage-options').click();
  var n = 0;
  (function confirm() {
    var c = fc.querySelector('.fc-confirm-choices');
    if (c) { c.click(); brauzer.send('cookie', { host: location.hostname }); return; }
    if (++n < 24) setTimeout(confirm, 250);
  })();
  return true;
}

function tryReject(root) {
  if (done) return;
  if (fundingChoices(root)) return;
  for (var i = 0; i < KNOWN.length; i++) {
    var k = root.querySelector(KNOWN[i]);
    if (k && visible(k) && ok(k)) return click(k);
  }
  var cands = [].slice.call(root.querySelectorAll('button, a[role="button"], [role="button"], input[type="button"], input[type="submit"], *'))
    .filter(function (e) { return /BUTTON/.test(e.tagName) || e.getAttribute('role') === 'button' || e.tagName === 'INPUT'; });
  for (var j = 0; j < cands.length; j++) {
    var b = cands[j], txt = label(b);
    if (!txt || txt.length > 45 || !REJECT.test(txt) || !visible(b)) continue;
    if (!COOKIE.test(ctxText(b))) continue;
    if (!ok(b)) continue;
    return click(b);
  }
}

// Visas atvērtās ēnu DOM saknes (piem. <ikea-cookie-consent>, Usercentrics)
function roots(r, out) {
  out.push(r);
  var all = r.querySelectorAll('*');
  for (var i = 0; i < all.length; i++) if (all[i].shadowRoot) roots(all[i].shadowRoot, out);
  return out;
}

function run() { if (done || Date.now() - t0 > 25000) return; try { var rs = roots(document, []); for (var i = 0; i < rs.length && !done; i++) tryReject(rs[i]); } catch (e) {} }
run();
var obs = new MutationObserver(function () { if (done) { obs.disconnect(); return; } clearTimeout(window.__bzck); window.__bzck = setTimeout(run, 400); });
obs.observe(document.documentElement, { childList: true, subtree: true });
[800, 2000, 4500, 8000, 12000].forEach(function (ms) { setTimeout(run, ms); });
setTimeout(function () { obs.disconnect(); }, 25000);
