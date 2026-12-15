// Koda formatētājs (JSON / CSS / JavaScript / HTML) – bez ārējām bibliotēkām. BZFMT.format(code, mode, indent) → {out, mode, err}
var BZFMT = (function () {
  function detect(s) {
    var t = s.trim();
    if (/^[\[{]/.test(t)) { try { JSON.parse(t); return 'json'; } catch (e) { } }
    if (/^</.test(t)) return 'html';
    if (/^(@[a-z-]+|[.#:*\[a-z][^{};=()]*)\{[^{}]*:[^{}]*\}/i.test(t.replace(/\/\*[\s\S]*?\*\//g, '').replace(/\s+/g, ' ')) && !/\b(function|=>|const|let|var|return)\b/.test(t)) return 'css';
    if (/^[\[{]/.test(t)) return 'json';
    return 'js';
  }
  // ---------- JSON ----------
  function json(s, ind, min) {
    try { return JSON.stringify(JSON.parse(s), null, min ? 0 : ind); }
    catch (e) {
      var m = /position (\d+)/.exec(e.message), msg = e.message;
      if (m && !/line \d+/.test(msg)) { var pos = +m[1], pre = s.slice(0, pos).split('\n'); msg += ' (' + pre.length + ':' + (pre[pre.length - 1].length + 1) + ')'; }
      // biežākās kļūdas: komats pirms } / ], komentāri – mēģinām vēlreiz
      try { var fixed = s.replace(/\/\/[^\n]*|\/\*[\s\S]*?\*\//g, '').replace(/,\s*([}\]])/g, '$1'); return { out: JSON.stringify(JSON.parse(fixed), null, min ? 0 : ind), warn: msg }; } catch (e2) { }
      throw new Error(msg);
    }
  }
  // ---------- CSS ----------
  function cssSegs(s) {
    var segs = [], buf = '', i = 0, d = 0;
    while (i < s.length) {
      var c = s[i];
      if (c === '/' && s[i + 1] === '*') { var e = s.indexOf('*/', i + 2); e = e < 0 ? s.length : e + 2; if (buf.trim()) { segs.push({ t: buf, end: '' }); buf = ''; } segs.push({ cm: s.slice(i, e) }); i = e; continue; }
      if (c === '"' || c === "'") { var j = i + 1; while (j < s.length && s[j] !== c) { if (s[j] === '\\') j++; j++; } buf += s.slice(i, j + 1); i = j + 1; continue; }
      if (c === '(') d++; else if (c === ')') d--;
      if (d <= 0 && (c === '{' || c === '}' || c === ';')) { segs.push({ t: buf, end: c }); buf = ''; i++; continue; }
      buf += c; i++;
    }
    if (buf.trim()) segs.push({ t: buf, end: '' });
    return segs;
  }
  function splitTop(s, ch) { var r = [], b = '', d = 0; for (var i = 0; i < s.length; i++) { var c = s[i]; if (c === '(' || c === '[') d++; if (c === ')' || c === ']') d--; if (c === ch && !d) { r.push(b); b = ''; } else b += c; } r.push(b); return r; }
  function css(s, ind, min) {
    var segs = cssSegs(s), out = [], lv = 0, pad = function () { return new Array(lv + 1).join(ind); };
    function norm(t) { return t.replace(/\s+/g, ' ').trim(); }
    if (min) {
      var m = '';
      segs.forEach(function (g) { if (g.cm) return; var t = norm(g.t).replace(/\s*([>+~,:])\s*/g, function (a, b) { return b; }); if (g.end === '}' && !t) m = m.replace(/;$/, ''); m += t + g.end; });
      return m.replace(/;}/g, '}');
    }
    segs.forEach(function (g) {
      if (g.cm) { out.push(pad() + g.cm.trim()); return; }
      var t = norm(g.t);
      if (g.end === '{') { out.push(pad() + splitTop(t, ',').map(function (x) { return x.trim(); }).join(',\n' + pad()) + ' {'); lv++; return; }
      if (t) { var k = t.indexOf(':'); if (k > 0 && !/^@/.test(t)) t = t.slice(0, k).trim() + ': ' + t.slice(k + 1).trim(); out.push(pad() + t + ';'); }
      if (g.end === '}') { lv = Math.max(0, lv - 1); out.push(pad() + '}'); if (!lv) out.push(''); }
    });
    return out.join('\n').replace(/\n{3,}/g, '\n\n').trim();
  }
  // ---------- JavaScript ----------
  var KW_RE = /^(return|typeof|instanceof|in|of|new|delete|void|throw|case|do|else|yield|await)$/;
  function jsTokens(s) {
    var toks = [], i = 0, nl = false, prev = null;
    function push(t, v) { var o = { t: t, v: v, nl: nl }; nl = false; toks.push(o); if (t !== 'cm') prev = o; }
    function regexOk() { if (!prev) return true; if (prev.t === 'op') return !/^[)\]}]$/.test(prev.v); if (prev.t === 'w') return KW_RE.test(prev.v); return false; }
    while (i < s.length) {
      var c = s[i];
      if (c === '\n') { nl = true; i++; continue; }
      if (/\s/.test(c)) { i++; continue; }
      if (c === '/' && s[i + 1] === '/') { var e = s.indexOf('\n', i); e = e < 0 ? s.length : e; push('cm', s.slice(i, e)); toks[toks.length - 1].line = true; i = e; continue; }
      if (c === '/' && s[i + 1] === '*') { var e2 = s.indexOf('*/', i + 2); e2 = e2 < 0 ? s.length : e2 + 2; push('cm', s.slice(i, e2)); i = e2; continue; }
      if (c === '"' || c === "'" || c === '`') {
        var j = i + 1, dep = 0;
        while (j < s.length) {
          if (s[j] === '\\') { j += 2; continue; }
          if (c === '`' && s[j] === '$' && s[j + 1] === '{') { dep++; j += 2; continue; }
          if (c === '`' && dep && s[j] === '}') { dep--; j++; continue; }
          if (s[j] === c && !dep) break;
          j++;
        }
        push('s', s.slice(i, j + 1)); i = j + 1; continue;
      }
      if (c === '/' && regexOk()) {
        var k = i + 1, cls = false;
        while (k < s.length && s[k] !== '\n') { if (s[k] === '\\') { k += 2; continue; } if (s[k] === '[') cls = true; else if (s[k] === ']') cls = false; else if (s[k] === '/' && !cls) break; k++; }
        k++; while (/[a-z]/i.test(s[k] || '')) k++;
        push('s', s.slice(i, k)); i = k; continue;
      }
      var w = /^[A-Za-z_$\u00a0-\uffff][\w$\u00a0-\uffff]*|^\d[\w.]*|^\.\d+\w*/.exec(s.slice(i, i + 200));
      if (w) { push('w', w[0]); i += w[0].length; continue; }
      var op = /^(>>>=|\.\.\.|===|!==|\*\*=|<<=|>>=|>>>|\?\?=|&&=|\|\|=|=>|==|!=|<=|>=|&&|\|\||\?\?|\?\.|\+\+|--|\+=|-=|\*=|\/=|%=|&=|\|=|\^=|\*\*|<<|>>|[{}()[\];,.<>+\-*/%&|^!~?:=@#])/.exec(s.slice(i, i + 4));
      push('op', op ? op[0] : c); i += op ? op[0].length : 1;
    }
    return toks;
  }
  function js(s, ind) {
    var toks = jsTokens(s), out = '', lv = 0, stack = [], line = '', lines = [], forDepth = 0;
    function pad() { return new Array(Math.max(lv, 0) + 1).join(ind); }
    function flush() { if (line.trim()) lines.push(pad() + line.trim()); else if (line === '' && lines.length && lines[lines.length - 1] !== '' && false) lines.push(''); line = ''; }
    function sp() { if (line && !/[\s(\[.!~]$/.test(line) && !/(\+\+|--)$/.test(line) ) line += ' '; }
    var prev = null;
    for (var n = 0; n < toks.length; n++) {
      var t = toks[n], v = t.v, top = stack[stack.length - 1];
      // ASI drošība: avota rindas pārnesums ārpus iekavām paliek
      if (t.nl && line.trim() && top !== '(' && top !== '[' && !(prev && prev.t === 'op' && /^[,{(\[]$/.test(prev.v))) flush();
      if (t.t === 'cm') { if (t.line) { sp(); line += v; flush(); } else { sp(); line += v; if (t.nl || /\n/.test(v)) flush(); } prev = t; continue; }
      if (t.t === 'op') {
        if (v === '{') { sp(); line += '{'; stack.push('{'); flush(); lv++; }
        else if (v === '}') { flush(); lv--; stack.pop(); line = '}'; var nx = toks[n + 1]; if (!nx || !(nx.t === 'op' && /^[),;.\]]$/.test(nx.v) || nx.t === 'w' && /^(else|catch|finally|while)$/.test(nx.v))) flush(); }
        else if (v === '(' || v === '[') { if (prev && (prev.t === 'w' && /^(if|for|while|switch|catch|function|return|typeof)$/.test(prev.v) || prev.t === 'op' && !/^[)\]]$/.test(prev.v) && prev.v !== '(' && prev.v !== '[' && prev.v !== '!' && prev.v !== '.' && prev.v !== '?.')) sp(); line += v; stack.push(v); if (v === '(' && prev && prev.v === 'for') forDepth = stack.length; }
        else if (v === ')' || v === ']') { line = line.replace(/\s+$/, '') + v; if (stack.length === forDepth && v === ')') forDepth = 0; stack.pop(); }
        else if (v === ';') { line = line.replace(/\s+$/, '') + ';'; if (forDepth && stack.length >= forDepth) line += ' '; else flush(); }
        else if (v === ',') { line = line.replace(/\s+$/, '') + ','; if (top === '{') flush(); else line += ' '; }
        else if (v === '.' || v === '?.') { line = line.replace(/\s+$/, '') + v; }
        else if (v === '!' || v === '~' || v === '...') { sp(); line += v; }
        else if (v === '++' || v === '--') { if (prev && (prev.t === 'w' || /^[)\]]$/.test(prev.v))) line = line.replace(/\s+$/, '') + v; else { sp(); line += v; } }
        else if (v === ':') { line = line.replace(/\s+$/, '') + ': '; if (top === undefined || top === '{') { /* case x: / label */ } }
        else if ((v === '-' || v === '+') && (!prev || prev.t === 'op' && !/^[)\]}]$/.test(prev.v) || prev.t === 'w' && KW_RE.test(prev.v))) { sp(); line += v; }
        else { sp(); line += v + ' '; }
      } else { sp(); line += v; }
      prev = t;
    }
    flush();
    return lines.join('\n').replace(/ +$/gm, '');
  }
  // ---------- HTML ----------
  var VOID = /^(area|base|br|col|embed|hr|img|input|link|meta|param|source|track|wbr|!doctype)$/i;
  var INLINE = /^(a|abbr|b|bdi|bdo|br|cite|code|data|dfn|em|i|kbd|mark|q|s|samp|small|span|strong|sub|sup|time|u|var|img|label|button|select|option)$/i;
  function html(s, ind, min) {
    var re = /<!--[\s\S]*?-->|<(script|style|pre|textarea)\b[^>]*>[\s\S]*?<\/\1\s*>|<\/?[a-zA-Z!][^>]*>|[^<]+/g, m, out = [], lv = 0, line = '';
    function pad() { return new Array(Math.max(lv, 0) + 1).join(ind); }
    function flush() { if (line.trim()) out.push(pad() + line.trim()); line = ''; }
    if (min) return s.replace(/<!--(?!\[)[\s\S]*?-->/g, '').replace(/>\s+</g, '><').replace(/\s{2,}/g, ' ').trim();
    var all = [];
    while ((m = re.exec(s))) all.push(m);
    for (var q = 0; q < all.length; q++) {
      m = all[q]; var tok = m[0];
      // īss bloka elements tikai ar tekstu/iekļautajiem: <li>1</li>, <title>T</title> – vienā rindā
      var on = !m[1] && /^<([a-zA-Z][\w:-]*)/.exec(tok);
      if (on && !INLINE.test(on[1]) && !VOID.test(on[1]) && !/\/>$/.test(tok)) {
        var acc = tok.replace(/\s+/g, ' '), ok = false, r2 = q + 1;
        for (; r2 < all.length && acc.length < 110; r2++) {
          var tk = all[r2][0], nm2 = (/^<\/?([a-zA-Z][\w:-]*)/.exec(tk) || [])[1];
          if (tk[0] !== '<') { acc += tk.replace(/\s+/g, ' '); continue; }
          if (tk[1] === '/' && nm2 && nm2.toLowerCase() === on[1].toLowerCase()) { acc += tk; ok = true; break; }
          if (all[r2][1] || !nm2 || !INLINE.test(nm2)) break;
          acc += tk.replace(/\s+/g, ' ');
        }
        if (ok && acc.length < 110) { flush(); out.push(pad() + acc.replace(/^(<[^>]*>)\s+/, '$1').replace(/\s+<\/(?=[^<]*$)/, '</')); q = r2; continue; }
      }
      if (/^<!--/.test(tok)) { flush(); out.push(pad() + tok.trim()); continue; }
      if (m[1]) {
        flush();
        var oe = tok.indexOf('>') + 1, ce = tok.lastIndexOf('<'), open = tok.slice(0, oe), body = tok.slice(oe, ce), close = tok.slice(ce), name = m[1].toLowerCase();
        out.push(pad() + open.replace(/\s+/g, ' '));
        if (name === 'pre' || name === 'textarea' || !body.trim()) { out[out.length - 1] += body + close; continue; }
        var inner;
        try { inner = name === 'style' ? css(body, ind) : /type=["']?(application\/(ld\+)?json|importmap)/i.test(open) ? json(body, ind) : js(body, ind); } catch (e) { inner = body.trim(); }
        if (typeof inner === 'object') inner = inner.out;
        lv++; inner.split('\n').forEach(function (l) { out.push(l ? pad() + l : ''); }); lv--;
        out.push(pad() + close); continue;
      }
      if (tok[0] === '<') {
        var nm = (/^<\/?([a-zA-Z!][\w:-]*)/.exec(tok) || [])[1] || '', closing = tok[1] === '/', tag = tok.replace(/\s+/g, ' ');
        if (INLINE.test(nm)) { line += tag; continue; }
        flush();
        if (closing) { lv--; out.push(pad() + tag); }
        else { out.push(pad() + tag); if (!VOID.test(nm) && !/\/>$/.test(tok)) lv++; }
        continue;
      }
      var txt = tok.replace(/\s+/g, ' ');
      if (txt.trim()) line += (line && /^\s/.test(txt) ? ' ' : '') + txt.trim() + (/\s$/.test(txt) ? ' ' : '');
    }
    flush();
    return out.join('\n');
  }
  function format(code, mode, ind, min) {
    if (mode === 'auto') mode = detect(code);
    try {
      var r = mode === 'json' ? json(code, ind, min) : mode === 'css' ? css(code, ind, min) : mode === 'html' ? html(code, ind, min) : js(code, ind);
      return typeof r === 'object' ? { out: r.out, mode: mode, warn: r.warn } : { out: r, mode: mode };
    } catch (e) { return { out: '', mode: mode, err: e.message }; }
  }
  return { format: format, detect: detect };
})();
