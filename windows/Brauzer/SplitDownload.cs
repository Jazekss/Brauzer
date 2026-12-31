using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace Brauzer;

/// <summary>
/// Lejupielāde pa daļām ar vairākiem savienojumiem («prizma»). Sāk ar vienu, pārējos pievieno pa vienam; ja serveris atsaka,
/// paliek pie tik, cik atļauts. Brīvs savienojums pārņem pusi no lielākās atlikušās daļas. Fails atbilst pēc ETag / Last-Modified (If-Range).
/// Bez atkarībām no pārlūka logiem – sīkdatnes un pārējās galvenes dod <see cref="Headers"/>.
/// </summary>
public sealed class SplitDownload
{
    public const long MinSize = 10L << 20;   // mazākiem failiem dalīšana neko nedod
    const long MinPart = 2L << 20;           // mazāku atlikumu vairs nedala
    const int MaxRetries = 6;

    public sealed class Part { public long Start { get; set; } public long Pos { get; set; } public long End { get; set; } public int Color { get; set; } internal bool Busy; }
    public sealed record Info(string FinalUrl, long Total, string ETag, string Modified, string ContentType, string Disposition);
    /// <summary>Diskā saglabātais stāvoklis turpināšanai pēc pārlūka aizvēršanas (bez sīkdatnēm)</summary>
    public sealed class Saved { public long Id { get; set; } public string Url { get; set; } = ""; public string Path { get; set; } = ""; public string Temp { get; set; } = ""; public string Referer { get; set; } = ""; public long Total { get; set; } public string ETag { get; set; } = ""; public string Modified { get; set; } = ""; public bool Overwrite { get; set; } public List<Part> Parts { get; set; } = new(); }

    public enum End { Done, Paused, Lost, Changed, Refused, Disk }

    sealed class ChangedException : Exception { }
    sealed class RefusedException : Exception { public RefusedException(HttpStatusCode c) : base("HTTP " + (int)c) { } }

    static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        UseCookies = false, AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.None,
        MaxConnectionsPerServer = 32, ConnectTimeout = TimeSpan.FromSeconds(15), PooledConnectionIdleTimeout = TimeSpan.FromSeconds(5),
    }) { Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>Galvenes konkrētai adresei (User-Agent, Referer, Cookie) – prasa katrai pāradresācijai no jauna, lai sīkdatnes neaizceļo uz citu vietni</summary>
    public Func<string, Task<Dictionary<string, string>>> Headers { get; set; } = _ => Task.FromResult(new Dictionary<string, string>());
    public Saved State { get; }
    public int Connections { get; set; }
    /// <summary>Kur glabāt stāvokli; null – neglabā (privātās cilnes)</summary>
    public string? StateFile { get; set; }
    public int Active { get; private set; }
    public bool Running => run is { IsCompleted: false };
    public Action? FirstData;

    readonly object gate = new();
    CancellationTokenSource? cts;
    Task<End>? run;
    SafeFileHandle? file;
    Info? info;
    Dictionary<string, string> head = new();
    int limit, good;

    public SplitDownload(Saved s, int connections) { State = s; Connections = Math.Clamp(connections, 1, 8); }

    public long Received { get { lock (gate) return State.Parts.Sum(p => p.Pos - p.Start); } }
    public List<(long Start, long Pos, long End, int Color, bool Busy)> Snapshot() { lock (gate) return State.Parts.Select(p => (p.Start, p.Pos, p.End, p.Color, p.Busy)).ToList(); }

    // ---------- Pārbaude ----------

    static bool Http_(string u) => Uri.TryCreate(u, UriKind.Absolute, out var x) && (x.Scheme == "https" || x.Scheme == "http");

    static HttpRequestMessage Request(string url, Dictionary<string, string> h, long from, long to, string ifRange)
    {
        var q = new HttpRequestMessage(HttpMethod.Get, url);
        foreach (var (k, v) in h) q.Headers.TryAddWithoutValidation(k, v);
        q.Headers.TryAddWithoutValidation("Accept", "*/*");
        q.Headers.TryAddWithoutValidation("Accept-Encoding", "identity");
        q.Headers.Range = new RangeHeaderValue(from, to);
        if (ifRange.Length > 0) q.Headers.TryAddWithoutValidation("If-Range", ifRange);
        return q;
    }

    static string Raw(HttpResponseMessage r, string name) =>
        r.Headers.NonValidated.TryGetValues(name, out var a) ? a.ToString() : r.Content.Headers.NonValidated.TryGetValues(name, out var b) ? b.ToString() : "";

    /// <summary>Vai serveris dod faila daļas? null – nedod (tad lejupielādē parastajā veidā).</summary>
    public async Task<Info?> ProbeAsync(CancellationToken ct = default)
    {
        using var lim = CancellationTokenSource.CreateLinkedTokenSource(ct);
        lim.CancelAfter(TimeSpan.FromSeconds(15));
        var url = State.Url;
        for (int hop = 0; hop < 10; hop++)
        {
            if (!Http_(url)) return null;
            var h = await Headers(url);
            using var q = Request(url, h, 0, 0, "");
            using var r = await Http.SendAsync(q, HttpCompletionOption.ResponseHeadersRead, lim.Token);
            if ((int)r.StatusCode is 301 or 302 or 303 or 307 or 308 && r.Headers.Location is { } loc)
            {
                var next = new Uri(new Uri(url), loc).AbsoluteUri;
                if (url.StartsWith("https:") && !next.StartsWith("https:")) return null; // nepazemina drošību
                url = next; continue;
            }
            if (r.StatusCode != HttpStatusCode.PartialContent || r.Content.Headers.ContentEncoding.Count > 0) return null;
            if (r.Content.Headers.ContentRange is not { Length: > 0, From: 0, To: 0 } cr) return null;
            var tag = Raw(r, "ETag"); if (tag.StartsWith("W/")) tag = ""; // vājš ETag nederētu If-Range
            if (tag.Length == 0 && Raw(r, "Last-Modified").Length == 0) return null; // nevarētu pārbaudīt, ka visas daļas ir no viena faila
            head = h;
            return info = new Info(url, cr.Length!.Value, tag, Raw(r, "Last-Modified"), r.Content.Headers.ContentType?.MediaType ?? "", Raw(r, "Content-Disposition"));
        }
        return null;
    }

    // ---------- Palaišana ----------

    /// <summary>Sagatavo jaunu failu. false – diskā tā nevar (nav vietas vai diska formāts neder).</summary>
    public bool Prepare(Info i)
    {
        try
        {
            if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(State.Temp))!).AvailableFreeSpace < i.Total + (50L << 20)) return false;
        }
        catch (ArgumentException) { } // tīkla mape – brīvo vietu tā nevar uzzināt
        try
        {
            using var f = File.OpenHandle(State.Temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read);
            if (!Sparse(f, true)) { f.Dispose(); File.Delete(State.Temp); return false; } // citādi Windows, rakstot faila beigās, vispirms aizpildītu visu ar nullēm
            RandomAccess.SetLength(f, i.Total);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        State.Total = i.Total; State.ETag = i.ETag; State.Modified = i.Modified;
        lock (gate) { State.Parts.Clear(); State.Parts.Add(new Part { Start = 0, Pos = 0, End = i.Total }); }
        return true;
    }

    public Task<End> RunAsync()
    {
        if (Running) return run!;
        cts?.Dispose();
        cts = new CancellationTokenSource();
        return run = Task.Run(() => MainAsync(cts.Token));
    }

    public async Task StopAsync()
    {
        cts?.Cancel();
        if (run != null) try { await run; } catch { }
    }

    async Task<End> MainAsync(CancellationToken ct)
    {
        try
        {
            if (info == null)
            {
                try
                {
                    var i = await ProbeAsync(ct);
                    if (i == null) return End.Refused;
                    if (i.Total != State.Total || i.ETag != State.ETag || i.Modified != State.Modified) return End.Changed;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { return End.Paused; }
                catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException) { return End.Lost; }
            }
            try { file = File.OpenHandle(State.Temp, FileMode.Open, FileAccess.ReadWrite, FileShare.Read, FileOptions.Asynchronous); }
            catch (FileNotFoundException) { return End.Changed; }
            limit = Connections; good = 0;
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var saver = SaverAsync(stop.Token);
            var end = await PoolAsync(stop);
            stop.Cancel();
            await saver;
            if (end == End.Done)
            {
                RandomAccess.FlushToDisk(file); file.Dispose();
                using var f = File.OpenHandle(State.Temp, FileMode.Open, FileAccess.ReadWrite); Sparse(f, false);
            }
            else Save(true);
            return end;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return End.Disk; }
        finally { file?.Dispose(); file = null; Active = 0; lock (gate) foreach (var p in State.Parts) p.Busy = false; info = null; }
    }

    /// <summary>Tur dzīvus savienojumus: jaunu pievieno tikai tad, kad iepriekšējais jau saņem datus</summary>
    async Task<End> PoolAsync(CancellationTokenSource stop)
    {
        var ct = stop.Token;
        var live = new Dictionary<Task<End?>, Part>();
        int retries = 0, soft = 0; long lastGot = Received; Task? raise = null;
        while (true)
        {
            if (raise is { IsCompleted: true }) { raise = null; limit = Math.Max(limit, good); }
            // vienā reizē – ne vairāk par vienu jaunu savienojumu
            var started = new TaskCompletionSource();
            var added = false;
            if (live.Count < limit && Take() is { } p)
            {
                var color = 0; while (live.Values.Any(x => x.Color == color)) color++;
                // iesākta daļa saglabā savu krāsu: jauno savienojumu sāk kā atsevišķu gabalu
                p = Recolor(p, color);
                live[Task.Run(() => PartAsync(p, started, ct))] = p; added = true;
            }
            lock (gate) Active = live.Count;
            if (live.Count == 0) return Received >= State.Total ? End.Done : End.Lost;

            if (added)
            {
                await Task.WhenAny(live.Keys.Cast<Task>().Append(started.Task));
                if (started.Task.IsCompleted) { good = Math.Max(good, live.Count); retries = 0; if (limit < good) limit = good; }
            }
            else await Task.WhenAny(raise == null ? live.Keys : live.Keys.Cast<Task>().Append(raise));

            foreach (var t in live.Keys.Where(t => t.IsCompleted).ToList())
            {
                var part = live[t]; live.Remove(t);
                lock (gate) { part.Busy = false; Active = live.Count; }
                End? r;
                try { r = await t; }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { r = End.Paused; }
                catch (ChangedException) { r = End.Changed; }
                catch (IOException e) when (e.Data.Contains("disk")) { r = End.Disk; }
                catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException or RefusedException)
                {
                    var got = Received;
                    if (got > lastGot) { retries = 0; lastGot = got; }
                    if (live.Count > 0)
                    {
                        // atteica – paliek pie strādājošajiem, daļu pārņems kāds no tiem; ja tik daudz jau reiz strādāja, pēc brīža pamēģina vēl
                        limit = live.Count;
                        if (live.Count < good && ++soft <= 3) raise ??= Task.Delay(1500, ct); else good = live.Count;
                        continue;
                    }
                    if (++retries > MaxRetries) r = e is RefusedException ? End.Refused : End.Lost;
                    else
                    {
                        try { await Task.Delay(TimeSpan.FromSeconds(Math.Min(15, 1 << (retries - 1))), ct); } catch (OperationCanceledException) { return End.Paused; }
                        limit = Math.Max(1, Math.Min(good, Connections)); // pēc tīkla pārrāvuma atkal tik, cik strādāja
                        continue;
                    }
                }
                if (r is { } bad)
                {
                    stop.Cancel();
                    try { await Task.WhenAll(live.Keys); } catch { }
                    return bad;
                }
            }
            if (ct.IsCancellationRequested) { try { await Task.WhenAll(live.Keys); } catch { } return End.Paused; }
        }
    }

    /// <summary>Nākamā brīvā daļa vai puse no lielākās, ko kāds jau lādē</summary>
    Part? Take()
    {
        lock (gate)
        {
            var free = State.Parts.Where(p => !p.Busy && p.Pos < p.End).MaxBy(p => p.End - p.Pos);
            if (free != null) { free.Busy = true; return free; }
            var big = State.Parts.Where(p => p.Busy).MaxBy(p => p.End - p.Pos);
            if (big == null || big.End - big.Pos < 2 * MinPart) return null;
            var mid = big.Pos + (big.End - big.Pos) / 2;
            var n = new Part { Start = mid, Pos = mid, End = big.End, Color = big.Color, Busy = true };
            big.End = mid;
            State.Parts.Add(n);
            return n;
        }
    }

    Part Recolor(Part p, int color)
    {
        lock (gate)
        {
            if (p.Color == color) return p;
            if (p.Pos == p.Start) { p.Color = color; return p; }
            var n = new Part { Start = p.Pos, Pos = p.Pos, End = p.End, Color = color, Busy = true };
            p.End = p.Pos; p.Busy = false;
            State.Parts.Add(n);
            return n;
        }
    }

    async Task<End?> PartAsync(Part p, TaskCompletionSource started, CancellationToken ct)
    {
        long from, to;
        lock (gate) { from = p.Pos; to = p.End - 1; }
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
        idle.CancelAfter(TimeSpan.FromSeconds(20));
        using var q = Request(info!.FinalUrl, head, from, to, State.ETag.Length > 0 ? State.ETag : State.Modified);
        using var r = await Http.SendAsync(q, HttpCompletionOption.ResponseHeadersRead, idle.Token);
        if (r.StatusCode == HttpStatusCode.OK) throw new ChangedException();
        if (r.StatusCode != HttpStatusCode.PartialContent) throw new RefusedException(r.StatusCode);
        var cr = r.Content.Headers.ContentRange;
        if (cr?.From != from || cr.Length != State.Total || r.Content.Headers.ContentEncoding.Count > 0) throw new ChangedException();
        await using var s = await r.Content.ReadAsStreamAsync(idle.Token);
        var buf = new byte[128 * 1024];
        while (true)
        {
            idle.CancelAfter(TimeSpan.FromSeconds(30));
            var n = await s.ReadAsync(buf, idle.Token);
            if (n == 0) { lock (gate) return p.Pos >= p.End ? null : throw new IOException("savienojums aizvērts"); }
            // vieta failā, kur rakstīt; End var būt samazinājies, ja pusi pārņēma cits
            int w; long at;
            lock (gate) { at = p.Pos; w = (int)Math.Min(n, p.End - at); }
            if (w > 0)
            {
                try { await RandomAccess.WriteAsync(file!, buf.AsMemory(0, w), at, CancellationToken.None); }
                catch (IOException e) { e.Data["disk"] = true; throw; }
                lock (gate) p.Pos = at + w; // Take() dala tikai aiz Pos, un pusceļš ir vismaz MinPart tālāk par rakstāmo gabalu
                if (!started.Task.IsCompleted) { started.TrySetResult(); Interlocked.Exchange(ref FirstData, null)?.Invoke(); }
            }
            lock (gate) if (p.Pos >= p.End) return null;
        }
    }

    // ---------- Stāvoklis diskā ----------

    async Task SaverAsync(CancellationToken ct)
    {
        try { while (true) { await Task.Delay(5000, ct); Save(true); } } catch (OperationCanceledException) { }
    }

    readonly object saveGate = new();
    void Save(bool flush)
    {
        if (StateFile == null) return;
        lock (saveGate)
        {
            try
            {
                string json;
                lock (gate) json = JsonSerializer.Serialize(State);
                if (flush && file is { IsClosed: false } f) RandomAccess.FlushToDisk(f); // vispirms dati, tad pieraksts par tiem
                Directory.CreateDirectory(Path.GetDirectoryName(StateFile)!);
                File.WriteAllText(StateFile + ".tmp", json);
                File.Move(StateFile + ".tmp", StateFile, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ObjectDisposedException) { }
        }
    }

    public static Saved? Load(string stateFile)
    {
        try
        {
            var s = JsonSerializer.Deserialize<Saved>(File.ReadAllText(stateFile));
            if (s == null || s.Total <= 0 || !Http_(s.Url) || !File.Exists(s.Temp) || new FileInfo(s.Temp).Length != s.Total) return null;
            // daļām kopā jānosedz viss fails bez caurumiem
            long at = 0;
            foreach (var p in s.Parts.OrderBy(p => p.Start).ThenBy(p => p.End)) { if (p.Start != at || p.Pos < p.Start || p.Pos > p.End) return null; at = p.End; }
            return at == s.Total ? s : null;
        }
        catch { return null; }
    }

    public void Restart() { lock (gate) { State.Parts.Clear(); State.Parts.Add(new Part { End = State.Total }); } info = null; }

    /// <summary>Izdzēš nepabeigto failu un pierakstu (pēc StopAsync)</summary>
    public void Discard()
    {
        try { File.Delete(State.Temp); } catch { }
        DropState();
    }
    public void DropState() { if (StateFile != null) try { File.Delete(StateFile); } catch { } }

    /// <summary>Pabeigtu failu pārsauc īstajā vārdā un atzīmē, ka tas nāk no interneta (Windows to pārbauda pirms atvēršanas)</summary>
    public string Finish(Func<string, string> unique, bool hideUrl)
    {
        var dst = State.Overwrite ? State.Path : unique(State.Path);
        static string One(string u) => u.Replace("\r", "").Replace("\n", "");
        try
        {
            File.WriteAllText(State.Temp + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n" +
                (hideUrl ? "HostUrl=about:internet\r\n" : (State.Referer.Length > 0 ? "ReferrerUrl=" + One(State.Referer) + "\r\n" : "") + "HostUrl=" + One(State.Url) + "\r\n"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException) { }
        File.Move(State.Temp, dst, State.Overwrite);
        DropState();
        return dst;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(SafeFileHandle h, uint code, ref byte inBuf, int inSize, IntPtr outBuf, int outSize, out int ret, IntPtr ov);
    static bool Sparse(SafeFileHandle f, bool on) { byte b = on ? (byte)1 : (byte)0; return DeviceIoControl(f, 0x900C4, ref b, 1, IntPtr.Zero, 0, out _, IntPtr.Zero); }
}
