// Sīkdatņu un privātuma paziņojumi: apstiprina (daudzas lapas bez piekrišanas nestrādā). window.__bzCkAccept===false – tikai noraida.
// Vecuma pārbaudes (18+) logus neaiztiek nekad – ne noraida, ne apstiprina.
// (ne "atbilstoši vecumam" / "age-appropriate" – tā Google raksta sīkdatņu logā)
var AGE = /18\s*\+|\b18\s*(gad|year|лет)|pilngad|vecuma (pārbaud|apstiprin|ierobežo)|(apstiprin|norād)\w* (savu )?vecumu|age verification|verify your age|confirm your age|are you over|adults? only|подтвердите (свой )?возраст|совершеннолет/i;
var COOKIE = /cookie|sīkdat|sikdat|sīkfail|sikfail|privātum|privacy|gdpr|consent|piekrišan|куки|cookies|файлы/i;
var REJECT = /^(noraidīt( visu| visas| visus)?( sīkfailus| sīkdatnes)?|nepiekrītu|noraidīt nebūtiskās|tikai (nepieciešamās|obligātās|būtiskās)( sīkdatnes)?|atteikties no visām|reject( all)?( cookies)?|decline( all)?|deny( all)?|refuse( all)?|only (necessary|essential)( cookies)?|use necessary cookies only|necessary only|continue without accepting|decline optional( cookies)?|refuse non-essential( cookies)?|reject non-essential( cookies)?|reject optional( cookies)?|only allow essential cookies|allow essential cookies only|use essential cookies only|noraidīt (neobligātās|papildu)( sīkdatnes| sīkfailus)?|atļaut tikai (nepieciešamās|obligātās|būtiskās)( sīkdatnes)?|отклонить( все| необязательные( файлы cookie)?)?|только необходимые|alle ablehnen|ablehnen|odrzuć wszystkie|odrzuć|atmesti visus|atmesti|keeldu|keeldu kõigist)$/i;
var ACCEPT_ALL = /\b(all|visu|visas|visus|visiem|visām|visam|alle|wszystkie|visus|kõik|все|всі|alla)\b/i;
var ACCEPT = /^((yes,? )?i (agree|accept|consent)|consent|(accept|allow) all (and|&) (close|continue)|accept (all )?(and|&) proceed|agree to all|(piekrītu|piekrist) (visām|visiem|visam)( sīkdatnēm| sīkfailiem)?|(piekrītu|piekrist|apstiprināt|pieņemt|atļaut) (un|&) (turpināt|aizvērt)|(pieņemt|apstiprināt|atļaut|akceptēt)( visas| visus)? (sīkdatnes|sīkfailus)|akceptēt( visu| visas| visus)?|apstiprinu|sapratu,? (piekrītu|paldies)|принять и (продолжить|закрыть)|прийняти( все| всі)?|погоджуюсь|приймаю|zgadzam się|alle zulassen|godta( alle)?|godkänn( alla)?|acceptera( alla)?|accept( all)?( cookies)?|accept (and|&) (close|continue)|allow( all)?( cookies)?|agree( (and|&) (close|continue))?|i agree|i accept|got it|ok(ay)?|understood|piekrītu|piekrist( visiem| visām| visam)?|pieņemt( visu| visas| visus)?|pieņemu|apstiprināt( visu| visas)?|atļaut( visu| visas| visus)?|labi|sapratu|принять( все)?( файлы cookie)?|согласен|согласиться|хорошо|понятно|alle akzeptieren|akzeptieren|zustimmen|akceptuję|zaakceptuj wszystkie|sutinku|priimti visus|nõustun|luba kõik)$/i;
var KNOWN_OK = ['#onetrust-accept-btn-handler', '#CybotCookiebotDialogBodyLevelButtonLevelOptinAllowAll', '#didomi-notice-agree-button',
  '.qc-cmp2-summary-buttons button[mode="primary"]', '.cky-btn-accept', '.cmplz-accept', '.osano-cm-accept-all', '.iubenda-cs-accept-btn',
  '.cc-allow', '.fc-cta-consent', '[data-testid="uc-accept-all-button"]'];
var ACCEPT_OK = window.__bzCkAccept !== false, seenOk = 0;
// Zināmās piekrišanas platformas (OneTrust, Cookiebot, Didomi, Quantcast, CookieYes, Complianz, Osano, Klaro, iubenda, consentmanager...)
var KNOWN = ['#onetrust-reject-all-handler', '#CybotCookiebotDialogBodyButtonDecline', '#didomi-notice-disagree-button',
  '.qc-cmp2-summary-buttons button[mode="secondary"]', '.cky-btn-reject', '.cmplz-deny', '.osano-cm-denyAll',
  '.cm-btn-decline', '.klaro .cm-btn-danger', '.iubenda-cs-reject-btn', '#cmpbntnotxt', '.cc-deny', '.cookie-notice-reject',
  '[data-cookiefirst-action="reject"]', '#tarteaucitronAllDenied2', '.fc-cta-do-not-consent', '[data-testid="uc-deny-all-button"]'];
var done = false, t0 = Date.now();

function visible(el) { var r = el.getBoundingClientRect(); return r.width > 0 && r.height > 0 && getComputedStyle(el).visibility !== 'hidden'; }
// Paziņojuma teksts ap pogu (pāri ēnu DOM robežām) – līdz fiksētam/dialoga konteineram
function ctxText(el) {
  var t = '', c = el, n = 0, near = null;
  while (c && n++ < 16) {
    var p = c.parentElement;
    if (!p) {
      var r = c.getRootNode && c.getRootNode();
      if (r && r.host) { t += ' ' + [].map.call(r.children, function (x) { return x.innerText || ''; }).join(' '); c = r.host; continue; }
      break;
    }
    c = p;
    if (p === document.body) break;
    if (!near && (p.innerText || '').length >= 150) near = p;
    var cs = getComputedStyle(p);
    if (cs.position === 'fixed' || cs.position === 'sticky' || p.getAttribute('role') === 'dialog' || p.tagName === 'DIALOG') break;
  }
  // nav fiksēta loga (piem. consent.google.com – visa lapa ir piekrišanas logs) → tuvākais bloks ar tekstu
  if (c === document.body || !c) c = near;
  return (t + ' ' + (c ? c.innerText || '' : '')).slice(0, 6000);
}
function ok(btn) {
  var t = ctxText(btn);
  return !AGE.test(t);
}
// Pogas teksts – arī ja tas nāk caur <slot> no ārējā elementa (pielāgotās pogas ēnu DOM)
function label(b) {
  var t = (b.innerText || b.value || '').replace(/\s+/g, ' ').trim();
  if (!t) { var h = b.getRootNode && b.getRootNode().host; if (h) t = (h.innerText || h.textContent || '').replace(/\s+/g, ' ').trim(); }
  return t.replace(/^[\s✓✔×›»>→]+|[\s.!✓✔›»>→]+$/g, '');
}
var tries = 0, sent = false;
function click(btn, accepted) {
  done = true; tries++;
  var inner = btn.shadowRoot && btn.shadowRoot.querySelector('button');
  (inner || btn).click();
  // Lapa var vēl nebūt gatava (piem. YouTube) – ja poga joprojām redzama, mēģina vēlreiz
  setTimeout(function () {
    if (btn.isConnected && visible(btn) && tries < 4) { done = false; if (!accepted) seenOk = 0; run(); return; }
    if (!sent) { sent = true; brauzer.send('cookie', { host: location.hostname, accepted: !!accepted }); }
  }, 1500);
}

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

// Piekrišanas poga – tikai sīkdatņu / privātuma logā
function findAccept(root) {
  for (var i = 0; i < KNOWN_OK.length; i++) {
    var k = root.querySelector(KNOWN_OK[i]);
    if (k && visible(k) && ok(k)) return k;
  }
  var cands = root.querySelectorAll('button, a, [role="button"], input[type="button"], input[type="submit"]'), any = null;
  for (var j = 0; j < cands.length; j++) {
    var b = cands[j], txt = label(b);
    if (!txt || txt.length > 45 || !ACCEPT.test(txt) || !visible(b)) continue;
    var c = ctxText(b);
    if (!COOKIE.test(c) || c.length < 40) continue;
    if (!ok(b)) continue;
    if (ACCEPT_ALL.test(txt)) return b; // «Piekrītu visam» pirms «Labi»
    if (!any) any = b;
  }
  return any;
}

// Visas atvērtās ēnu DOM saknes (piem. <ikea-cookie-consent>, Usercentrics)
function roots(r, out) {
  out.push(r);
  var all = r.querySelectorAll('*');
  for (var i = 0; i < all.length; i++) if (all[i].shadowRoot) roots(all[i].shadowRoot, out);
  return out;
}

function run() {
  if (done || Date.now() - t0 > 45000) return;
  try {
    var rs = roots(document, []);
    if (!ACCEPT_OK) { for (var i = 0; i < rs.length && !done; i++) tryReject(rs[i]); return; }
    for (var j = 0; j < rs.length; j++) {
      var a = findAccept(rs[j]);
      if (!a) continue;
      if (!seenOk) { seenOk = Date.now(); setTimeout(run, 650); return; }
      if (Date.now() - seenOk >= 600) return click(a, true);
      return;
    }
  } catch (e) {}
}
run();
var obs = new MutationObserver(function () { if (done) { obs.disconnect(); return; } clearTimeout(window.__bzck); window.__bzck = setTimeout(run, 400); });
obs.observe(document.documentElement, { childList: true, subtree: true });
[800, 2000, 4500, 8000, 12000, 20000, 30000].forEach(function (ms) { setTimeout(run, ms); });
setTimeout(function () { obs.disconnect(); }, 45000);
