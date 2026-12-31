using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;

namespace Brauzer;

/// <summary>
/// Sinhronizācija starp ierīcēm caur Brauzer serveri (Cloudflare Worker, mape sync/). Protokols – sync/PROTOCOL.md (tas pats Android versijā).
/// Viss tiek šifrēts šeit (AES-256-GCM ar atslēgu no 32 baitu sinhronizācijas atslēgas); serveris redz tikai nejaušus id.
/// Kolekcijas: bm (grāmatzīmes), pw / s.pw (paroles pa režīmiem), rule (paslēptie elementi), tabs (atvērtās cilnes), inbox (sūtījumi starp ierīcēm).
/// </summary>
public static class Sync
{
    public const string DefaultEndpoint = "https://brauzer-sync.urlguard-relay.workers.dev";
    public const string Platform = "windows";

    // ---------- Stāvoklis (DPAPI šifrēts fails) ----------
    sealed class Item { public long T { get; set; } public string H { get; set; } = ""; public bool D { get; set; } public JsonObject? V { get; set; } }
    sealed class State
    {
        public string K { get; set; } = "";
        public string Endpoint { get; set; } = DefaultEndpoint;
        public string Device { get; set; } = "";
        public string Name { get; set; } = "";
        public long Seq { get; set; }
        public long Last { get; set; }
        public string LastError { get; set; } = "";
        public Dictionary<string, Item> Items { get; set; } = new();
        public List<Recv> Received { get; set; } = new();
        /// <summary>Citu ierīču pēdējais ciļņu ieraksts (JSON) – lai pēc palaišanas tie redzami uzreiz</summary>
        public Dictionary<string, string>? Others { get; set; }
        /// <summary>1 = vecāku versiju saņemtā (nelietotā) vēsture jau ielikta lokāli</summary>
        public int Hv { get; set; }
    }

    /// <summary>Atsūtīta saite (no telefona) – glabājas, līdz to atver vai noņem; bez paziņojumiem</summary>
    public sealed class Recv { public string Key { get; set; } = ""; public string Title { get; set; } = ""; public string Url { get; set; } = ""; public string From { get; set; } = ""; public long Time { get; set; } public bool Seen { get; set; } }

    public static List<Recv> Received => Load()?.Received.ToList() ?? new();
    public static int Unseen => Load()?.Received.Count(r => !r.Seen) ?? 0;
    public static void MarkSeen() { var s = Load(); if (s != null && s.Received.Any(r => !r.Seen)) { s.Received.ForEach(r => r.Seen = true); Save(); RefreshDots(); Changed?.Invoke(); } }
    public static void RemoveReceived(string? key) { var s = Load(); if (s == null) return; if (key == null) s.Received.Clear(); else s.Received.RemoveAll(r => r.Key == key); Save(); RefreshDots(); Changed?.Invoke(); }

    static DateTime lastTouch;
    /// <summary>Lapa atvērta: pēc brīža nosūta cilnes, lai otrā ierīcē "pēdējā atvērtā" būtu aktuāla (ne biežāk kā 15 s)</summary>
    public static void Touch()
    {
        if (Load() == null || DateTime.Now - lastTouch < TimeSpan.FromSeconds(15)) return;
        lastTouch = DateTime.Now;
        _ = Task.Delay(4000).ContinueWith(_ => Application.Current.Dispatcher.InvokeAsync(() => { lastKick = DateTime.Now; _ = NowAsync(); }));
    }

    static System.Windows.Threading.DispatcherTimer? soon;
    /// <summary>Pēc lietotāja izmaiņas (jaunās cilnes saites): sinhronizē pēc 3 s, vairākas izmaiņas – vienā reizē</summary>
    public static void TouchSoon()
    {
        if (Load() == null) return;
        if (soon == null) { soon = new() { Interval = TimeSpan.FromSeconds(3) }; soon.Tick += (_, _) => { soon.Stop(); lastKick = DateTime.Now; _ = NowAsync(); }; }
        soon.Stop(); soon.Start();
    }

    static string FilePath => Path.Combine(Settings.Root, "sync.dat");
    static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Brauzer.sync");
    static State? st;
    static readonly SemaphoreSlim gate = new(1, 1);
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(40) };
    static System.Windows.Threading.DispatcherTimer? timer;

    public static bool On => Load() != null;
    public static string Endpoint => Load()?.Endpoint ?? DefaultEndpoint;
    public static long LastSync => Load()?.Last ?? 0;
    public static string LastError => Load()?.LastError ?? "";
    public static string DeviceName => Load()?.Name ?? Environment.MachineName;
    public static string DeviceId => Load()?.Device ?? "";
    public static event Action? Changed;
    /// <summary>Punkts uz izvēlnes pogas visos logos, ja ir neredzētas atsūtītās saites</summary>
    public static void RefreshDots()
    {
        var n = Unseen;
        foreach (var w in App.Windows) w.SyncDot.Visibility = n > 0 && !w.SecretMode ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Citu ierīču atvērtās cilnes (no kolekcijas tabs)</summary>
    public static List<(string Device, string Name, string Platform, long Time, List<(string Url, string Title)> Tabs, (string Url, string Title)? Cur)> OtherTabs { get; } = new();

    static void AddOther(string dev, JsonObject v)
    {
        OtherTabs.RemoveAll(x => x.Device == dev);
        var list = (v["tabs"] as JsonArray ?? new()).Select(x => ((string?)x!["u"] ?? "", (string?)x["t"] ?? "")).Where(x => x.Item1.StartsWith("http")).ToList();
        (string, string)? curTab = v["cur"] is JsonObject co && ((string?)co["u"] ?? "").StartsWith("http") ? ((string)co["u"]!, (string?)co["t"] ?? "") : null;
        OtherTabs.Add((dev, (string?)v["name"] ?? "?", (string?)v["platform"] ?? "", (long?)v["time"] ?? 0, list, curTab));
    }

    static State? Load()
    {
        if (st != null) return st.K.Length > 0 ? st : null;
        try
        {
            if (File.Exists(FilePath))
                st = JsonSerializer.Deserialize<State>(ProtectedData.Unprotect(File.ReadAllBytes(FilePath), Entropy, DataProtectionScope.CurrentUser));
        }
        catch (Exception ex) { App.Log(ex); }
        st ??= new State();
        // vecāka versija citu ierīču cilnes neglabāja – vienreiz nolasa visu no sākuma, lai tās iegūtu
        if (st.Others == null) { st.Others = new(); if (st.K.Length > 0) st.Seq = 0; }
        OtherTabs.Clear();
        foreach (var (d, j) in st.Others) try { if (JsonNode.Parse(j) is JsonObject v) AddOther(d, v); } catch { }
        return st.K.Length > 0 ? st : null;
    }

    static void Save()
    {
        if (st == null) return;
        try
        {
            Directory.CreateDirectory(Settings.Root);
            var tmp = FilePath + ".tmp";
            File.WriteAllBytes(tmp, ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(st), Entropy, DataProtectionScope.CurrentUser));
            File.Move(tmp, FilePath, true);
        }
        catch (Exception ex) { App.Log(ex); }
    }

    // ---------- Atslēgas ----------
    static byte[] Hmac(byte[] key, string s) => HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(s));
    static string Hex(byte[] b, int chars) => Convert.ToHexString(b).ToLowerInvariant()[..chars];
    static byte[] KeyBytes(State s) => Convert.FromBase64String(s.K);
    static string Acct(byte[] k) => Hex(SHA256.HashData(Encoding.UTF8.GetBytes("bzsync-acct").Concat(k).ToArray()), 32);
    static string Token(byte[] k) => Hex(Hmac(k, "bzsync-auth"), 64);
    static byte[] EncKey(byte[] k) => Hmac(k, "bzsync-enc");
    static byte[] MacKey(byte[] k) => Hmac(k, "bzsync-id");
    static string CollId(byte[] mk, string c) => Hex(Hmac(mk, "c:" + c), 16);
    static string RecId(byte[] mk, string c, string key) => Hex(Hmac(mk, "r:" + c + "\n" + key), 32);

    static string B64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    static byte[] FromB64Url(string s) { s = s.Replace('-', '+').Replace('_', '/'); return Convert.FromBase64String(s + new string('=', (4 - s.Length % 4) % 4)); }

    static string Encrypt(byte[] ek, string recId, string json)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var plain = Encoding.UTF8.GetBytes(json);
        var ct = new byte[plain.Length]; var tag = new byte[16];
        using var aes = new AesGcm(ek, 16);
        aes.Encrypt(nonce, plain, ct, tag, Encoding.UTF8.GetBytes(recId));
        return Convert.ToBase64String(nonce.Concat(ct).Concat(tag).ToArray());
    }

    static string? Decrypt(byte[] ek, string recId, string data)
    {
        try
        {
            var b = Convert.FromBase64String(data);
            if (b.Length < 28) return null;
            var plain = new byte[b.Length - 28];
            using var aes = new AesGcm(ek, 16);
            aes.Decrypt(b.AsSpan(0, 12), b.AsSpan(12, plain.Length), b.AsSpan(b.Length - 16), plain, Encoding.UTF8.GetBytes(recId));
            return Encoding.UTF8.GetString(plain);
        }
        catch { return null; }
    }

    // ---------- Sapārošana ----------
    /// <summary>Kods otrai ierīcei (QR): BZSYNC1|atslēga|serveris</summary>
    public static string PairCode() { var s = Load(); return s == null ? "" : "BZSYNC1|" + B64Url(KeyBytes(s)) + "|" + s.Endpoint; }

    public static bool IsPairCode(string s) => s.Trim().StartsWith("BZSYNC1|");

    /// <summary>Ieslēdz: ar jaunu atslēgu (pirmā ierīce) vai ar otras ierīces kodu</summary>
    public static string? Enable(string? code = null, string? endpoint = null)
    {
        Load();
        byte[] k; var ep = endpoint ?? DefaultEndpoint;
        if (code != null)
        {
            var p = code.Trim().Split('|');
            if (p.Length < 3 || p[0] != "BZSYNC1") return L.T("Nederīgs sinhronizācijas kods");
            try { k = FromB64Url(p[1]); } catch { return L.T("Nederīgs sinhronizācijas kods"); }
            if (k.Length != 32) return L.T("Nederīgs sinhronizācijas kods");
            ep = p[2];
        }
        else k = RandomNumberGenerator.GetBytes(32);
        st = new State { K = Convert.ToBase64String(k), Endpoint = ep.TrimEnd('/'), Device = Hex(RandomNumberGenerator.GetBytes(16), 32), Name = Environment.MachineName, Others = new() };
        vaultRev = 0; vaultHealed = false;
        Save();
        Start();
        _ = NowAsync();
        return null;
    }

    public static void Disable()
    {
        timer?.Stop();
        st = new State();
        try { File.Delete(FilePath); } catch { }
        OtherTabs.Clear();
        Changed?.Invoke();
    }

    /// <summary>Dzēš visus datus no servera (visām ierīcēm) un izslēdz</summary>
    public static async Task<string?> WipeServerAsync()
    {
        var s = Load(); if (s == null) return null;
        var k = KeyBytes(s);
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Delete, s.Endpoint + "/v1/" + Acct(k));
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(k)); req.Headers.TryAddWithoutValidation("X-Device", s.Device);
            using var res = await Http.SendAsync(req);
            if (!res.IsSuccessStatusCode) return "HTTP " + (int)res.StatusCode;
        }
        catch (Exception ex) { return ex.Message; }
        Disable();
        return null;
    }

    public static void Start()
    {
        // tikai testiem: BRAUZER_SYNC_TEST=<pārošanas kods> pieslēdz bez jautājumiem
        if (Load() == null && Environment.GetEnvironmentVariable("BRAUZER_SYNC_TEST") is { Length: > 0 } tc) { Enable(tc); return; }
        if (Load() == null) return;
        if (timer == null)
        {
            timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(3) };
            timer.Tick += (_, _) => _ = NowAsync();
        }
        timer.Start();
        _ = Task.Delay(8000).ContinueWith(_ => NowAsync());
    }

    static DateTime lastKick;
    /// <summary>Kad kaut kas mainās (piem., logs aktivizēts) – sinhronizē, bet ne biežāk kā reizi 30 s</summary>
    /// <summary>Adreses josla fokusā: sinhronizē, ja pēdējā reize bija pirms vairāk nekā 8 s; true – ja kaut kas notika</summary>
    public static async Task<bool> KickNowAsync()
    {
        if (Load() == null || DateTime.Now - lastKick < TimeSpan.FromSeconds(8)) return false;
        lastKick = DateTime.Now;
        return await NowAsync() == null;
    }

    public static void Kick()
    {
        if (Load() == null || DateTime.Now - lastKick < TimeSpan.FromSeconds(30)) return;
        lastKick = DateTime.Now;
        _ = NowAsync();
    }

    // ---------- Kolekcijas ----------
    /// <summary>Lean – stāvoklī glabā tikai {last} (vēsture: tūkstošiem ierakstu, sync.dat paliek mazs)</summary>
    record Coll(string Name, Func<Dictionary<string, JsonObject>> Snapshot, Action<string, JsonObject?> Apply, bool Lean = false, bool Append = false);
    // Append – tikai pievieno un maina: ja ieraksts te pazudis, to nevis dzēš citur, bet paņem atpakaļ no servera

    static Coll[] Collections() => new[]
    {
        new Coll("bm", SnapBookmarks, ApplyBookmark),
        new Coll("pw", () => SnapPasswords(false), (k, v) => ApplyPassword(false, k, v)),
        new Coll("s.pw", () => SnapPasswords(true), (k, v) => ApplyPassword(true, k, v)),
        new Coll("link", () => StartPage.SnapLinks(false), (k, v) => { StartPage.ApplyLink(false, k, v); linksChanged = true; }),
        new Coll("s.link", () => StartPage.SnapLinks(true), (k, v) => { StartPage.ApplyLink(true, k, v); secretLinksChanged = true; }),
        new Coll("rule", SnapRules, ApplyRule),
        new Coll("s.ext", VaultExt.Snap, (_, _) => { }, Append: true),
        new Coll("hist", SnapHistory, ApplyHistory, Lean: true),
    };

    // ---------- Vēsture (tikai parastais režīms, pēdējās 30 dienas) ----------
    public const long HistDays = 30;
    static long HistCut => NowMs() - HistDays * 86400_000L;

    static Dictionary<string, JsonObject> SnapHistory()
    {
        var d = new Dictionary<string, JsonObject>();
        if (!App.S.SyncHistory) return d;
        foreach (var h in Store.HistorySince(HistCut))
        {
            if (h.Url.Length > 2000) continue;
            var mine = h.Dev.Length == 0;
            d[h.Url] = new JsonObject { ["url"] = h.Url, ["title"] = h.Title, ["last"] = h.Last, ["dev"] = mine ? DeviceId : h.Dev, ["dn"] = mine ? DeviceName : h.DevName };
        }
        return d;
    }

    static void ApplyHistory(string url, JsonObject? v)
    {
        if (!App.S.SyncHistory) return;
        if (v == null) { Store.DeleteHistory(url); return; }
        var dev = (string?)v["dev"] ?? "";
        var mine = dev == DeviceId;
        Store.ApplySyncedVisit(url, (string?)v["title"] ?? "", (long?)v["last"] ?? 0, mine ? "" : dev, mine ? "" : (string?)v["dn"] ?? "");
    }

    static JsonObject? LeanV(Coll? c, JsonObject? v) => v == null ? null : c?.Lean == true ? new JsonObject { ["last"] = v["last"]?.DeepClone() } : (JsonObject)v.DeepClone();

    static string FolderPath(long id, Dictionary<long, BmFolder> all)
    {
        var parts = new List<string>();
        for (int n = 0; id != 0 && all.TryGetValue(id, out var f) && n < 20; n++) { parts.Insert(0, f.Label.Replace("/", "∕")); id = f.Parent; }
        return string.Join("/", parts);
    }

    static Dictionary<string, JsonObject> SnapBookmarks()
    {
        var folders = Store.AllFolders().ToDictionary(f => f.Id);
        var d = new Dictionary<string, JsonObject>();
        var imported = Store.ImportedUrls();
        foreach (var b in Store.Bookmarks())
        {
            var o = new JsonObject { ["url"] = b.Url, ["title"] = b.Title, ["folder"] = FolderPath(b.Folder, folders), ["pos"] = (long)Math.Round(b.Pos) };
            if (imported.Contains(b.Url)) o["imp"] = 1; // telefons rindā virs adreses rāda tikai paša pievienotās; ja nav – lauku nesūta (cita datora vērtība paliek)
            d[b.Url] = o;
        }
        return d;
    }

    static void ApplyBookmark(string url, JsonObject? v)
    {
        if (v == null) { Store.DeleteBookmark(url); return; }
        var title = (string?)v["title"] ?? "";
        long folder = 0;
        foreach (var part in ((string?)v["folder"] ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries))
            folder = Store.FindFolder(folder, part) ?? Store.AddFolder(part, folder);
        if (Store.GetBookmark(url) is { } b)
        {
            if (b.Title != title) Store.RenameBookmark(url, title);
            if (b.Folder != folder) Store.MoveBookmark(url, folder);
            // vieta mainīta citā datorā; telefons pārvietojot atstāj veco vietu – tad paliek mapes beigās
            if ((long?)v["pos"] is { } p && p != (long)Math.Round(b.Pos)) Store.SetBookmarkPos(url, p);
        }
        else
        {
            Store.AddBookmark(url, title, null, folder);
            if ((long?)v["pos"] is { } p) Store.SetBookmarkPos(url, p);
        }
    }

    static Dictionary<string, JsonObject> SnapPasswords(bool secret) =>
        Store.AllPasswords("", secret).GroupBy(c => c.Host + "\n" + c.User).ToDictionary(g => g.Key,
            g => new JsonObject { ["host"] = g.First().Host, ["user"] = g.First().User, ["pass"] = g.First().Pass });

    static void ApplyPassword(bool secret, string key, JsonObject? v)
    {
        var i = key.IndexOf('\n'); if (i < 0) return;
        if (v == null) Store.DeletePassword(key[..i], key[(i + 1)..], secret);
        else Store.SavePassword((string?)v["host"] ?? key[..i], (string?)v["user"] ?? key[(i + 1)..], (string?)v["pass"] ?? "", secret);
    }

    static Dictionary<string, JsonObject> SnapRules()
    {
        var d = new Dictionary<string, JsonObject>();
        foreach (var (host, list) in App.S.HideRules)
            foreach (var sel in list.Where(x => x != MainWindow.UnlockScroll))
                d[host + "\n" + sel] = new JsonObject { ["host"] = host, ["sel"] = sel };
        return d;
    }

    static bool linksChanged, secretLinksChanged;
    static bool rulesChanged;
    static void ApplyRule(string key, JsonObject? v)
    {
        var i = key.IndexOf('\n'); if (i < 0) return;
        var host = key[..i]; var sel = key[(i + 1)..];
        var R = App.S.HideRules;
        if (v == null)
        {
            if (R.TryGetValue(host, out var l) && l.Remove(sel)) { if (l.All(x => x == MainWindow.UnlockScroll)) R.Remove(host); rulesChanged = true; }
        }
        else
        {
            if (!R.TryGetValue(host, out var l)) R[host] = l = new List<string>();
            if (!l.Contains(sel)) { l.Add(sel); rulesChanged = true; }
        }
    }

    // ---------- Hash (kārtoti lauki, lai vienāds saturs = vienāds hash) ----------
    static JsonNode? Canon(JsonNode? n) => n switch
    {
        JsonObject o => new JsonObject(o.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => KeyValuePair.Create(p.Key, Canon(p.Value)))),
        JsonArray a => new JsonArray(a.Select(Canon).ToArray()),
        null => null,
        _ => JsonNode.Parse(n.ToJsonString()),
    };
    static string Hash(JsonObject v) => Hex(SHA256.HashData(Encoding.UTF8.GetBytes(Canon(v)!.ToJsonString())), 24);

    /// <summary>Vietējās vērtības + nezināmie lauki no iepriekšējās versijas (lai citas ierīces dati nepazūd)</summary>
    static JsonObject Merge(JsonObject local, JsonObject? prev)
    {
        var r = (JsonObject)JsonNode.Parse(local.ToJsonString())!;
        if (prev != null) foreach (var (k, val) in prev) if (!r.ContainsKey(k)) r[k] = val == null ? null : JsonNode.Parse(val.ToJsonString());
        return r;
    }

    static long vaultRev; static bool vaultHealed;
    static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    // ---------- Sūtījumi (inbox) ----------
    /// <summary>Nosūta uz citām ierīcēm: app = "Note+", "AniSprite" vai "tab"</summary>
    public static async Task<bool> SendAsync(string to, string app, string title, string text, string url, byte[]? img = null, string ext = "")
    {
        var s = Load(); if (s == null) return false;
        var v = new JsonObject { ["to"] = to, ["app"] = app, ["title"] = title, ["text"] = text, ["url"] = url, ["from"] = s.Name, ["fromDevice"] = s.Device };
        if (img != null) { v["img"] = Convert.ToBase64String(img); v["ext"] = ext; }
        var key = Hex(RandomNumberGenerator.GetBytes(16), 32);
        await gate.WaitAsync();
        try
        {
            var k = KeyBytes(s);
            var res = await PushAsync(s, k, new() { MakeRec(k, "inbox", key, new JsonObject { ["c"] = "inbox", ["k"] = key, ["t"] = NowMs(), ["d"] = 0, ["v"] = v }) });
            return res;
        }
        finally { gate.Release(); }
    }

    static (string id, string coll, string data) MakeRec(byte[] k, string coll, string key, JsonObject payload)
    {
        var mk = MacKey(k);
        var id = RecId(mk, coll, key);
        return (id, CollId(mk, coll), Encrypt(EncKey(k), id, payload.ToJsonString()));
    }

    static async Task<bool> PushAsync(State s, byte[] k, List<(string id, string coll, string data)> recs)
    {
        for (int i = 0; i < recs.Count; i += 200)
        {
            var part = recs.Skip(i).Take(200).Select(r => new { r.id, r.coll, r.data });
            using var req = new HttpRequestMessage(HttpMethod.Post, s.Endpoint + "/v1/" + Acct(k) + "/push")
            { Content = new StringContent(JsonSerializer.Serialize(new { records = part }), Encoding.UTF8, "application/json") };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(k)); req.Headers.TryAddWithoutValidation("X-Device", s.Device);
            using var res = await Http.SendAsync(req);
            if (!res.IsSuccessStatusCode) { s.LastError = "push HTTP " + (int)res.StatusCode + " " + await res.Content.ReadAsStringAsync(); return false; }
        }
        return true;
    }

    // ---------- Ierīces (serveris: kad redzēta, aptuvenā vieta) ----------
    public sealed record DevInfo(string Dev, long First, long Last, string City, string Country, bool Revoked);

    public static async Task<List<DevInfo>?> DevicesAsync()
    {
        var s = Load(); if (s == null) return null;
        var k = KeyBytes(s);
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, s.Endpoint + "/v1/" + Acct(k) + "/devices");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(k)); req.Headers.TryAddWithoutValidation("X-Device", s.Device);
            using var res = await Http.SendAsync(req);
            if (!res.IsSuccessStatusCode) return null;
            var j = JsonNode.Parse(await res.Content.ReadAsStringAsync())!;
            return j["devices"]!.AsArray().Select(d => new DevInfo((string)d!["dev"]!, (long?)d["first"] ?? 0, (long?)d["last"] ?? 0, (string?)d["city"] ?? "", (string?)d["country"] ?? "", ((long?)d["revoked"] ?? 0) != 0)).ToList();
        }
        catch { return null; }
    }

    /// <summary>Atslēdz citu ierīci: serveris to vairs nelaiž, tās cilnes tiek dzēstas</summary>
    public static async Task<string?> RevokeAsync(string dev)
    {
        var s = Load(); if (s == null) return null;
        var k = KeyBytes(s);
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Delete, s.Endpoint + "/v1/" + Acct(k) + "/devices/" + dev);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(k)); req.Headers.TryAddWithoutValidation("X-Device", s.Device);
            using var res = await Http.SendAsync(req);
            if (!res.IsSuccessStatusCode) return "HTTP " + (int)res.StatusCode;
            await PushAsync(s, k, new() { MakeRec(k, "tabs", dev, new JsonObject { ["c"] = "tabs", ["k"] = dev, ["t"] = NowMs(), ["d"] = 1 }) });
            OtherTabs.RemoveAll(x => x.Device == dev);
            s.Others?.Remove(dev); Save();
            Changed?.Invoke();
            return null;
        }
        catch (Exception ex) { return ex.Message; }
    }

    // ---------- Galvenais cikls ----------
    public static async Task<string?> NowAsync()
    {
        var s = Load(); if (s == null) return null;
        if (!await gate.WaitAsync(0)) return null;
        try
        {
            var k = KeyBytes(s); var ek = EncKey(k); var mk = MacKey(k);
            var acct = Acct(k); var token = Token(k);
            var colls = Collections().ToDictionary(c => c.Name);
            var incoming = new List<(string coll, string key, JsonObject? v)>();
            var inbox = new List<(string key, JsonObject v)>();
            var tabs = new Dictionary<string, JsonObject>();
            var live = new HashSet<string>(); // ieraksti, kas līdz šim te bija (ne dzēsti)
            var hv0 = s.Hv;
            // ja nosūtīt neizdodas, ieraksti atgriežas iepriekšējā stāvoklī – nākamreiz tos sūtīs vēlreiz
            var undo = new Dictionary<string, Item?>();
            var vaultNow = vaultRev; var heal = false;

            // 1) Lejup
            var seq = s.Seq;
            for (int guard = 0; guard < 200; guard++)
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, s.Endpoint + "/v1/" + acct + "/pull?since=" + seq + "&limit=500");
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token); req.Headers.TryAddWithoutValidation("X-Device", s.Device);
                using var res = await Http.SendAsync(req);
                var body = await res.Content.ReadAsStringAsync();
                if ((int)res.StatusCode == 403 && body.Contains("revoked")) { Disable(); Application.Current.Dispatcher.BeginInvoke(() => Changed?.Invoke()); return L.T("Šī ierīce ir atslēgta no sinhronizācijas"); }
                if (!res.IsSuccessStatusCode) { s.LastError = "pull HTTP " + (int)res.StatusCode + " " + body; Save(); return s.LastError; }
                var j = JsonNode.Parse(body)!;
                foreach (var r in j["records"]!.AsArray())
                {
                    var id = (string)r!["id"]!;
                    var json = Decrypt(ek, id, (string)r["data"]!);
                    if (json == null || JsonNode.Parse(json) is not JsonObject p) continue;
                    var c = (string?)p["c"] ?? ""; var key = (string?)p["k"] ?? ""; var t = (long?)p["t"] ?? 0; var del = (int?)p["d"] == 1;
                    if (RecId(mk, c, key) != id) continue; // ieraksts nesakrīt ar savu id – ignorē
                    var v = del ? null : p["v"] as JsonObject;
                    if (c == "inbox") { if (v != null) inbox.Add((key, (JsonObject)v.DeepClone())); continue; }
                    if (c == "tabs") { if (v != null && key != s.Device) tabs[key] = (JsonObject)v.DeepClone(); else tabs.Remove(key); continue; }
                    var sk = c + "\n" + key;
                    s.Items.TryGetValue(sk, out var cur);
                    if (cur != null && cur.T >= t) continue;
                    colls.TryGetValue(c, out var cc);
                    if (cur is { D: false }) live.Add(sk);
                    s.Items[sk] = new Item { T = t, D = del, V = LeanV(cc, v), H = v == null ? "" : Hash(v) };
                    if (colls.ContainsKey(c)) incoming.Add((c, key, v == null ? null : (JsonObject)v.DeepClone()));
                }
                seq = (long?)j["seq"] ?? seq;
                if ((bool?)j["more"] != true) break;
            }

            // 2) Lietot lokāli (UI pavedienā – iestatījumi un logi)
            var pushes = new List<(string id, string coll, string data)>();
            await Application.Current.Dispatcher.InvokeAsync(() =>
            {
                rulesChanged = linksChanged = secretLinksChanged = false;
                StartPage.SnapLinks(false); StartPage.SnapLinks(true); // numurē, lai saņemto kārtību var salikt kopā ar vietējo
                // versijas līdz 0.2.27 vēstures ierakstus glabāja stāvoklī, bet nelietoja – ieliek tos vēsturē, citādi tie izskatītos lokāli dzēsti
                if (s.Hv < 1)
                {
                    var hc = colls["hist"];
                    foreach (var (sk, it) in s.Items.Where(x => x.Key.StartsWith("hist\n") && !x.Value.D && x.Value.V?["url"] != null).ToList())
                    {
                        if (App.S.SyncHistory) try { hc.Apply(sk[5..], it.V); } catch (Exception ex) { App.Log(ex); }
                        it.V = LeanV(hc, it.V);
                    }
                    s.Hv = 1;
                }
                // līdz 0.2.37 jaunās cilnes saites no telefona stāvoklī nonāca, bet netika liktas – citādi tās izskatītos dzēstas
                if (s.Hv < 2)
                {
                    foreach (var (sk, it) in s.Items.Where(x => (x.Key.StartsWith("link\n") || x.Key.StartsWith("s.link\n")) && !x.Value.D && x.Value.V != null).ToList())
                    { var i = sk.IndexOf('\n'); try { colls[sk[..i]].Apply(sk[(i + 1)..], it.V); } catch (Exception ex) { App.Log(ex); } }
                    s.Hv = 2;
                }
                // lietotājs te tikko izdzēsa, bet dzēšana vēl nav nosūtīta – citas ierīces kopija to nedrīkst atjaunot (zemāk nosūtīs dzēšanu)
                var have = new Dictionary<string, HashSet<string>?>();
                HashSet<string>? Have(string c)
                {
                    if (!have.TryGetValue(c, out var h)) { try { h = colls[c].Snapshot().Keys.ToHashSet(); } catch (Exception ex) { App.Log(ex); } have[c] = h; }
                    return h;
                }
                // šifrēto paplašinājumu dati – visi vienā reizē. Vērtība stāvoklī paliek, līdz tā tiešām ierakstīta datubāzē
                // (arī tie, ko vecāka versija saņēma, bet nepazina)
                incoming.RemoveAll(x => x.coll == "s.ext");
                var vault = s.Items.Where(x => x.Key.StartsWith("s.ext\n") && x.Value.V != null).Select(x => (x.Key[6..], x.Value.V!)).ToList();
                if (vault.Count > 0)
                {
                    VaultExt.Apply(vault); // kļūda pārtrauc ciklu, un nākamreiz mēģina vēlreiz
                    foreach (var (sk, it) in s.Items.Where(x => x.Key.StartsWith("s.ext\n"))) it.V = null;
                    vaultRev = 0;
                }
                incoming.RemoveAll(x => x.v != null && !colls[x.coll].Lean && live.Contains(x.coll + "\n" + x.key) && (hv0 >= 2 || x.coll is not ("link" or "s.link")) && Have(x.coll)?.Contains(x.key) == false);
                foreach (var (c, key, v) in incoming)
                    try { colls[c].Apply(key, v); } catch (Exception ex) { App.Log(ex); }
                if (linksChanged) StartPage.LinksApplied(false);
                if (secretLinksChanged) StartPage.LinksApplied(true);
                if (rulesChanged) { App.S.Save(); _ = MainWindow.RefreshHideScriptsAsync(); }
                if (incoming.Any(x => x.coll == "bm"))
                    foreach (var w in App.Windows) { w.RefreshBookmarksBar(); foreach (var t in w.Tabs) if (t.Page is SettingsPage sp && sp.Top == "bookmarks") sp.Refresh(); }
                if (incoming.Any(x => x.coll == "hist"))
                    foreach (var w in App.Windows) foreach (var t in w.Tabs) if (t.Page is SettingsPage sp && sp.Top == "history") sp.Refresh();
                if (incoming.Any(x => x.coll is "pw" or "s.pw"))
                    foreach (var w in App.Windows) foreach (var t in w.Tabs) if (t.Page is SettingsPage sp && sp.Top == "passwords") sp.Refresh();

                // citu ierīču cilnes
                foreach (var (dev, v) in tabs) { (s.Others ??= new())[dev] = v.ToJsonString(); AddOther(dev, v); }

                // sūtījumi šai ierīcei
                foreach (var (key, v) in inbox)
                {
                    var to = (string?)v["to"] ?? "";
                    if ((string?)v["fromDevice"] == s.Device || (to != Platform && to != s.Device && to != "any")) continue;
                    if (Deliver(s, key, v)) pushes.Add(MakeRec(k, "inbox", key, new JsonObject { ["c"] = "inbox", ["k"] = key, ["t"] = NowMs(), ["d"] = 1 }));
                }

                // 3) Augšup: kas mainījies kopš pēdējās reizes
                var now = NowMs();
                foreach (var c in colls.Values)
                {
                    if (c.Append) { if (VaultExt.Rev == vaultRev) continue; vaultNow = VaultExt.Rev; }
                    Dictionary<string, JsonObject> snap;
                    try { snap = c.Snapshot(); } catch (Exception ex) { App.Log(ex); continue; }
                    foreach (var (key, local) in snap)
                    {
                        var sk = c.Name + "\n" + key;
                        s.Items.TryGetValue(sk, out var prev);
                        // citas ierīces vēstures ierakstu atpakaļ nesūta (tikai dzēšanu) – citādi atšķirīgi nosaukumi sūtītos turp un atpakaļ
                        if (c.Lean && prev != null && !prev.D && (string?)local["dev"] != DeviceId) continue;
                        var v = c.Lean ? local : Merge(local, prev?.V);
                        var h = Hash(v);
                        if (prev != null && !prev.D && prev.H == h) continue;
                        var at = Math.Max(now, (prev?.T ?? 0) + 1); // arī tad, ja otras ierīces pulkstenis steidzas
                        undo[sk] = prev;
                        s.Items[sk] = new Item { T = at, H = h, V = c.Append ? null : LeanV(c, v) };
                        pushes.Add(MakeRec(k, c.Name, key, new JsonObject { ["c"] = c.Name, ["k"] = key, ["t"] = at, ["d"] = 0, ["v"] = v.DeepClone() }));
                    }
                    foreach (var (sk, it) in s.Items.Where(x => x.Key.StartsWith(c.Name + "\n") && !x.Value.D).ToList())
                    {
                        var key = sk[(c.Name.Length + 1)..];
                        if (snap.ContainsKey(key)) continue;
                        if (c.Append)
                        {
                            if (vaultHealed) continue; // vienreiz palaišanas laikā: nākamajā ciklā nolasa visu no sākuma
                            s.Items.Remove(sk); heal = true; continue;
                        }
                        // vēsture, kas vienkārši novecojusi (> 30 d.) vai sinhronizācija izslēgta – nedzēš citās ierīcēs
                        if (c.Lean && (!App.S.SyncHistory || ((long?)it.V?["last"] ?? 0) < HistCut + 3600_000)) { s.Items.Remove(sk); continue; }
                        var at = Math.Max(now, it.T + 1);
                        undo[sk] = it;
                        s.Items[sk] = new Item { T = at, D = true };
                        pushes.Add(MakeRec(k, c.Name, key, new JsonObject { ["c"] = c.Name, ["k"] = key, ["t"] = at, ["d"] = 1 }));
                    }
                }
                // manas cilnes (tikai parastais režīms, bez inkognito)
                var mine = new JsonArray();
                foreach (var w in App.Windows)
                    foreach (var t in w.Tabs.Where(t => !t.Incognito && !t.Secret && !t.IsInternal && t.Url.StartsWith("http")).Take(100))
                        mine.Add(new JsonObject { ["u"] = t.Url, ["t"] = t.Title });
                var active = (App.LastActive ?? App.Windows.FirstOrDefault())?.Current;
                var curObj = active != null && !active.Incognito && !active.Secret && !active.IsInternal && active.Url.StartsWith("http") ? new JsonObject { ["u"] = active.Url, ["t"] = active.Title } : null;
                var tv = new JsonObject { ["name"] = s.Name, ["platform"] = Platform, ["time"] = now, ["tabs"] = mine };
                if (curObj != null) tv["cur"] = curObj;
                var th = Hash(new JsonObject { ["tabs"] = mine.DeepClone(), ["cur"] = curObj?.DeepClone() });
                if (!s.Items.TryGetValue("tabs\n" + s.Device, out var pt) || pt.H != th || now - pt.T > 3600_000)
                {
                    s.Items["tabs\n" + s.Device] = new Item { T = now, H = th };
                    pushes.Add(MakeRec(k, "tabs", s.Device, new JsonObject { ["c"] = "tabs", ["k"] = s.Device, ["t"] = now, ["d"] = 0, ["v"] = tv }));
                }
            });

            var sent = false;
            try { sent = pushes.Count == 0 || await PushAsync(s, k, pushes); }
            finally { if (!sent) foreach (var (sk, it) in undo) if (it == null) s.Items.Remove(sk); else s.Items[sk] = it; }
            if (!sent) { Save(); return s.LastError; }
            vaultRev = vaultNow;
            if (heal) { vaultHealed = true; seq = 0; }
            s.Seq = seq; s.Last = NowMs(); s.LastError = "";
            Save();
            Application.Current.Dispatcher.BeginInvoke(() => { RefreshDots(); Changed?.Invoke(); });
            return null;
        }
        catch (Exception ex)
        {
            App.Log(ex);
            if (st != null) { st.LastError = ex.Message; Save(); }
            return ex.Message;
        }
        finally { gate.Release(); }
    }

    /// <summary>Sūtījums šai ierīcei: Note+ / AniSprite (caur inbox mapi) vai cilne. true = apstrādāts (dzēst no servera)</summary>
    static bool Deliver(State s, string key, JsonObject v)
    {
        var app = (string?)v["app"] ?? ""; var title = (string?)v["title"] ?? ""; var text = (string?)v["text"] ?? ""; var url = (string?)v["url"] ?? "";
        var from = (string?)v["from"] ?? "";
        var w = App.Windows.FirstOrDefault(x => x.IsActive) ?? App.Windows.FirstOrDefault();
        try
        {
            switch (app)
            {
                case "tab":
                    // bez paziņojuma: buferī "Atsūtītās saites" (izvēlnē un adreses joslā, kad tā tukša)
                    if (!url.StartsWith("http")) return true;
                    if (!s.Received.Any(r => r.Key == key)) s.Received.Insert(0, new Recv { Key = key, Title = title, Url = url, From = from, Time = NowMs() });
                    if (s.Received.Count > 50) s.Received.RemoveRange(50, s.Received.Count - 50);
                    return true;
                case Inbox.NotePlus:
                    if (!Inbox.Has(Inbox.NotePlus)) { w?.Toast(L.T("Note+ nav šajā datorā – sūtījums gaida citā ierīcē")); return false; }
                    if ((string?)v["imgUrl"] is { Length: > 0 } iu)
                    {
                        var blocks = new List<(bool, string)>();
                        if (text.Trim().Length > 0) blocks.Add((false, text));
                        blocks.Add((true, iu));
                        _ = Inbox.SendNoteAsync(title, blocks, url, (string?)v["pageUrl"] ?? url);
                    }
                    else Inbox.SendText(Inbox.NotePlus, title, text, url);
                    w?.Toast(L.T("Pievienots lietotnē {0}: {1}", "Note+", Short(title.Length > 0 ? title : text)));
                    return true;
                case Inbox.AniSprite:
                    if (!Inbox.Has(Inbox.AniSprite)) { w?.Toast(L.T("AniSprite nav šajā datorā – sūtījums gaida citā ierīcē")); return false; }
                    if ((string?)v["img"] is { Length: > 0 } b64)
                        Inbox.SaveImage(Inbox.AniSprite, Convert.FromBase64String(b64), (string?)v["ext"] ?? "png", title, url, (string?)v["pageUrl"] ?? "");
                    else if (url.Length > 0) _ = Inbox.SendImageAsync(Inbox.AniSprite, url, (string?)v["pageUrl"] ?? "", title);
                    w?.Toast(L.T("Pievienots lietotnē {0}: {1}", "AniSprite", Short(title.Length > 0 ? title : L.T("attēls"))));
                    return true;
            }
        }
        catch (Exception ex) { App.Log(ex); }
        return false;
    }

    static string Short(string s) => s.Length > 60 ? s[..57] + "…" : s;
}
