// Brauzer sinhronizācijas serveris (Cloudflare Worker + D1).
// Ierīces šifrē visu pašas (AES-256-GCM) – serveris redz tikai nejaušus id un šifrētus baitus.
//   POST /v1/:acct/push   {records:[{id,coll,data}]}   → {seq}
//   GET  /v1/:acct/pull?since=N&limit=500              → {records:[{id,coll,seq,data}], seq, more}
//   DELETE /v1/:acct                                    → dzēš visu kontu
//   GET  /v1/:acct/devices                              → {devices:[{dev,first,last,city,country,revoked}]}
//   DELETE /v1/:acct/devices/:dev                       → ierīce atslēgta (tās pieprasījumi saņem 403 revoked)
// Galvene "X-Device: <ierīces id>" – kad redzēta un aptuvenā vieta (pilsēta/valsts no Cloudflare; IP netiek glabāta).
// Autorizācija: "Authorization: Bearer <token>"; pirmais push izveido kontu (glabā SHA-256 no tokena).

export interface Env {
  DB: D1Database;
  MAX_RECORD: string;     // viena ieraksta maks. garums (base64 zīmes)
  MAX_ACCOUNT: string;    // konta maks. apjoms baitos
}

const ID = /^[a-f0-9]{16,64}$/;

function json(o: unknown, status = 200): Response {
  return new Response(JSON.stringify(o), {
    status,
    headers: { 'content-type': 'application/json', 'cache-control': 'no-store' },
  });
}

async function sha256(s: string): Promise<string> {
  const d = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(s));
  return [...new Uint8Array(d)].map((b) => b.toString(16).padStart(2, '0')).join('');
}

function same(a: string, b: string): boolean {
  if (a.length !== b.length) return false;
  let r = 0;
  for (let i = 0; i < a.length; i++) r |= a.charCodeAt(i) ^ b.charCodeAt(i);
  return r === 0;
}

export default {
  async fetch(req: Request, env: Env): Promise<Response> {
    const url = new URL(req.url);
    const m = /^\/v1\/([a-f0-9]{32})(\/(push|pull|devices)(\/([a-f0-9]{16,64}))?)?$/.exec(url.pathname);
    if (url.pathname === '/' || url.pathname === '/v1') return json({ ok: true, service: 'brauzer-sync', v: 1 });
    if (!m) return json({ error: 'not_found' }, 404);
    const acct = m[1];
    const op = m[3] ?? '';
    const target = m[5] ?? '';
    const token = (req.headers.get('authorization') ?? '').replace(/^Bearer\s+/i, '');
    if (token.length < 32 || token.length > 128) return json({ error: 'auth' }, 401);
    const auth = await sha256(token);
    const now = Date.now();
    const row = await env.DB.prepare('SELECT auth, seq, bytes FROM accounts WHERE id = ?').bind(acct).first<{ auth: string; seq: number; bytes: number }>();
    if (row && !same(row.auth, auth)) return json({ error: 'auth' }, 401);

    // ierīce: atslēgta → atteikums; citādi atzīmē, kad redzēta un kur
    const dev = (req.headers.get('x-device') ?? '').toLowerCase();
    if (ID.test(dev)) {
      const d = await env.DB.prepare('SELECT revoked FROM devices WHERE acct = ? AND dev = ?').bind(acct, dev).first<{ revoked: number }>();
      if (d?.revoked) return json({ error: 'revoked' }, 403);
      if (row || op === 'push') {
        const cf = (req as unknown as { cf?: { city?: string; country?: string } }).cf ?? {};
        await env.DB.prepare('INSERT INTO devices (acct, dev, first, last, city, country) VALUES (?, ?, ?, ?, ?, ?) ON CONFLICT(acct, dev) DO UPDATE SET last = excluded.last, city = excluded.city, country = excluded.country')
          .bind(acct, dev, now, now, String(cf.city ?? '').slice(0, 80), String(cf.country ?? '').slice(0, 8)).run();
      }
    }

    if (op === 'devices') {
      if (!row) return json({ devices: [] });
      if (req.method === 'GET' && !target) {
        const rs = await env.DB.prepare('SELECT dev, first, last, city, country, revoked FROM devices WHERE acct = ? ORDER BY last DESC').bind(acct).all();
        return json({ devices: rs.results ?? [] });
      }
      if (req.method === 'DELETE' && target) {
        if (target === dev) return json({ error: 'self' }, 400);
        await env.DB.prepare('INSERT INTO devices (acct, dev, first, last, revoked) VALUES (?, ?, ?, ?, 1) ON CONFLICT(acct, dev) DO UPDATE SET revoked = 1').bind(acct, target, now, 0).run();
        return json({ ok: true });
      }
      return json({ error: 'method' }, 405);
    }

    if (req.method === 'GET' && op === 'pull') {
      if (!row) return json({ records: [], seq: 0, more: false });
      const since = Math.max(0, Number(url.searchParams.get('since') ?? 0) | 0);
      const limit = Math.min(1000, Math.max(1, Number(url.searchParams.get('limit') ?? 500) | 0));
      const rs = await env.DB.prepare('SELECT id, coll, seq, data FROM records WHERE acct = ? AND seq > ? ORDER BY seq LIMIT ?')
        .bind(acct, since, limit + 1).all<{ id: string; coll: string; seq: number; data: string }>();
      const list = rs.results ?? [];
      const more = list.length > limit;
      if (more) list.pop();
      await env.DB.prepare('UPDATE accounts SET seen = ? WHERE id = ?').bind(now, acct).run();
      return json({ records: list, seq: more ? list[list.length - 1].seq : row.seq, more });
    }

    if (req.method === 'POST' && op === 'push') {
      const len = Number(req.headers.get('content-length') ?? 0);
      if (len > 4_000_000) return json({ error: 'too_big' }, 413);
      let body: { records?: { id: string; coll: string; data: string }[] };
      try { body = await req.json(); } catch { return json({ error: 'bad_json' }, 400); }
      const recs = (body.records ?? []).slice(0, 500);
      const maxRec = Number(env.MAX_RECORD || 1_500_000);
      for (const r of recs) {
        if (!ID.test(r.id) || !ID.test(r.coll) || typeof r.data !== 'string' || r.data.length > maxRec || !/^[A-Za-z0-9+/=]*$/.test(r.data))
          return json({ error: 'bad_record', id: r.id }, 400);
      }
      if (!row) {
        await env.DB.prepare('INSERT INTO accounts (id, auth, seq, created, seen, bytes) VALUES (?, ?, 0, ?, ?, 0)').bind(acct, auth, now, now).run();
      }
      const add = recs.reduce((s, r) => s + r.data.length, 0);
      if ((row?.bytes ?? 0) + add > Number(env.MAX_ACCOUNT || 50_000_000)) return json({ error: 'quota' }, 507);
      if (recs.length === 0) return json({ seq: row?.seq ?? 0 });
      // seq piešķir atomiski: konta skaitītājs + ieraksti vienā partijā
      const base = await env.DB.prepare('UPDATE accounts SET seq = seq + ?, seen = ? WHERE id = ? RETURNING seq')
        .bind(recs.length, now, acct).first<{ seq: number }>();
      const end = base!.seq;
      const first = end - recs.length + 1;
      await env.DB.batch(recs.map((r, i) =>
        env.DB.prepare('INSERT INTO records (acct, id, coll, seq, data) VALUES (?, ?, ?, ?, ?) ON CONFLICT(acct, id) DO UPDATE SET coll = excluded.coll, seq = excluded.seq, data = excluded.data')
          .bind(acct, r.id, r.coll, first + i, r.data)));
      // apjoms – pēc fakta (pārrakstītie ieraksti netiek skaitīti divreiz)
      await env.DB.prepare('UPDATE accounts SET bytes = (SELECT COALESCE(SUM(length(data)), 0) FROM records WHERE acct = ?) WHERE id = ?').bind(acct, acct).run();
      return json({ seq: end });
    }

    if (req.method === 'DELETE' && op === '') {
      if (!row) return json({ ok: true });
      await env.DB.batch([
        env.DB.prepare('DELETE FROM records WHERE acct = ?').bind(acct),
        env.DB.prepare('DELETE FROM accounts WHERE id = ?').bind(acct),
        env.DB.prepare('DELETE FROM devices WHERE acct = ?').bind(acct),
      ]);
      return json({ ok: true });
    }
    return json({ error: 'method' }, 405);
  },
} satisfies ExportedHandler<Env>;
