using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Brauzer;

/// <summary>Chromecast / Google TV ierīce tīklā</summary>
public record CastDevice(string Id, string Name, string Model, IPAddress Ip, int Port);

/// <summary>Google TV / Chromecast atrašana tīklā (mDNS _googlecast._tcp) – vaicā tikai, kad lietotājs grib straumēt</summary>
public static class CastDiscovery
{
    static readonly IPEndPoint Mdns = new(IPAddress.Parse("224.0.0.251"), 5353);

    public static async Task<List<CastDevice>> FindAsync(int ms = 2500)
    {
        var found = new Dictionary<string, CastDevice>();
        var sys = SystemDnssdAsync(found, ms + 1500);
        var q = Query("_googlecast._tcp.local");
        var socks = new List<UdpClient>();
        foreach (var ip in LocalIPv4())
        {
            try
            {
                var u = new UdpClient(new IPEndPoint(ip, 0));
                u.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, ip.GetAddressBytes());
                await u.SendAsync(q, q.Length, Mdns);
                socks.Add(u);
            }
            catch { }
        }
        var end = DateTime.UtcNow.AddMilliseconds(ms);
        await Task.WhenAll(socks.Select(async u =>
        {
            while (DateTime.UtcNow < end)
            {
                var rt = u.ReceiveAsync();
                if (await Task.WhenAny(rt, Task.Delay(end - DateTime.UtcNow)) != rt) break;
                try { if (Parse(rt.Result.Buffer, rt.Result.RemoteEndPoint.Address) is { } d) lock (found) found[d.Id] = d; } catch { }
            }
            u.Dispose();
        }));
        await sys;
        lock (found) return found.Values.GroupBy(d => d.Ip.ToString()).Select(g => g.First()).OrderBy(d => d.Name).ToList();
    }

    /// <summary>Windows DNS-SD (sistēmas mDNS serviss) – strādā arī tad, ja ugunsmūris aiztur tiešās mDNS atbildes</summary>
    static async Task SystemDnssdAsync(Dictionary<string, CastDevice> found, int ms)
    {
        try
        {
            const string aqs = "System.Devices.AepService.ProtocolId:=\"{4526e8c1-8aac-4153-9b16-55e86ada0e54}\" AND System.Devices.Dnssd.Domain:=\"local\" AND System.Devices.Dnssd.ServiceName:=\"_googlecast._tcp\"";
            string[] props = { "System.Devices.Dnssd.InstanceName", "System.Devices.IpAddress", "System.Devices.Dnssd.PortNumber", "System.Devices.Dnssd.TextAttributes" };
            var w = Windows.Devices.Enumeration.DeviceInformation.CreateWatcher(aqs, props, Windows.Devices.Enumeration.DeviceInformationKind.AssociationEndpointService);
            void Add(IReadOnlyDictionary<string, object> p)
            {
                if (p.TryGetValue("System.Devices.IpAddress", out var ipo) && ipo is string[] ips && ips.FirstOrDefault(x => IPAddress.TryParse(x, out var a) && a.AddressFamily == AddressFamily.InterNetwork) is { } ip)
                {
                    int port = p.TryGetValue("System.Devices.Dnssd.PortNumber", out var po) && po is ushort u ? u : 8009;
                    string id = "", fn = "", md = "";
                    if (p.TryGetValue("System.Devices.Dnssd.TextAttributes", out var to) && to is string[] txt)
                        foreach (var kv in txt) { if (kv.StartsWith("id=")) id = kv[3..]; else if (kv.StartsWith("fn=")) fn = kv[3..]; else if (kv.StartsWith("md=")) md = kv[3..]; }
                    var name = fn.Length > 0 ? fn : p.TryGetValue("System.Devices.Dnssd.InstanceName", out var inn) && inn is string s ? s : ip;
                    var d = new CastDevice(id.Length > 0 ? id : ip, name, md, IPAddress.Parse(ip), port);
                    lock (found) found.TryAdd(d.Id, d);
                }
            }
            w.Added += (_, di) => Add(di.Properties);
            w.Updated += (_, du) => Add(du.Properties);
            w.Start();
            await Task.Delay(ms);
            try { w.Stop(); } catch { }
        }
        catch { }
    }

    static IEnumerable<IPAddress> LocalIPv4() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.SupportsMulticast)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
            .Select(a => a.Address);

    static byte[] Query(string name)
    {
        var b = new List<byte> { 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
        foreach (var l in name.Split('.')) { b.Add((byte)l.Length); b.AddRange(Encoding.ASCII.GetBytes(l)); }
        b.Add(0);
        b.AddRange(new byte[] { 0, 12, 0x80, 1 }); // PTR, QU (atbilde tieši mums)
        return b.ToArray();
    }

    static string Name(byte[] d, ref int p)
    {
        var parts = new List<string>(); int jumps = 0, ret = -1;
        while (true)
        {
            int len = d[p];
            if (len == 0) { p++; break; }
            if ((len & 0xC0) == 0xC0) { if (ret < 0) ret = p + 2; p = ((len & 0x3F) << 8) | d[p + 1]; if (++jumps > 20) break; continue; }
            parts.Add(Encoding.UTF8.GetString(d, p + 1, len)); p += len + 1;
        }
        if (ret >= 0) p = ret;
        return string.Join(".", parts);
    }

    static CastDevice? Parse(byte[] d, IPAddress from)
    {
        int U16(int p) => (d[p] << 8) | d[p + 1];
        int qd = U16(4), n = U16(6) + U16(8) + U16(10), p = 12;
        for (int i = 0; i < qd; i++) { Name(d, ref p); p += 4; }
        string id = "", fn = "", md = ""; int port = 8009; IPAddress? ip = null; bool cast = false;
        for (int i = 0; i < n && p < d.Length; i++)
        {
            var nm = Name(d, ref p);
            int type = U16(p), rdlen = U16(p + 8), rd = p + 10;
            if (nm.Contains("_googlecast")) cast = true;
            if (type == 33) port = U16(rd + 4);                                   // SRV
            else if (type == 1 && rdlen == 4) ip = new IPAddress(d[rd..(rd + 4)]); // A
            else if (type == 16)                                                  // TXT
                for (int k = rd; k < rd + rdlen;)
                {
                    int l = d[k]; var kv = Encoding.UTF8.GetString(d, k + 1, l); k += l + 1;
                    if (kv.StartsWith("id=")) id = kv[3..]; else if (kv.StartsWith("fn=")) fn = kv[3..]; else if (kv.StartsWith("md=")) md = kv[3..];
                }
            p = rd + rdlen;
        }
        if (!cast) return null;
        ip ??= from;
        return new CastDevice(id.Length > 0 ? id : ip.ToString(), fn.Length > 0 ? fn : md.Length > 0 ? md : ip.ToString(), md, ip, port);
    }
}

/// <summary>Cast v2 savienojums ar Default Media Receiver: palaist, ielādēt video, pauze, laika josla, skaļums, apturēt</summary>
public sealed class CastSession : IDisposable
{
    const string NsConn = "urn:x-cast:com.google.cast.tp.connection", NsBeat = "urn:x-cast:com.google.cast.tp.heartbeat",
        NsRecv = "urn:x-cast:com.google.cast.receiver", NsMedia = "urn:x-cast:com.google.cast.media", AppId = "CC1AD845";

    public CastDevice Device { get; }
    public string State { get; private set; } = "IDLE";   // PLAYING / PAUSED / BUFFERING / IDLE
    public double Time { get; private set; }
    public double Duration { get; private set; }
    public double Volume { get; private set; } = 1;
    public bool Muted { get; private set; }
    public string Title { get; private set; } = "";
    public string? Error { get; private set; }
    DateTime timeAt = DateTime.UtcNow;
    /// <summary>Izsauc no fona pavediena, kad mainās stāvoklis</summary>
    public event Action? Changed;
    public event Action? Ended;

    TcpClient? tcp; SslStream? ssl;
    readonly SemaphoreSlim wlock = new(1, 1);
    readonly CancellationTokenSource cts = new();
    int req;
    string? transport, sessionId; int mediaSession;
    TaskCompletionSource<bool>? launched, loaded;

    public CastSession(CastDevice d) { Device = d; }

    /// <summary>Pašreizējais laiks ar aprēķinu starp statusa ziņām</summary>
    public double Now => State == "PLAYING" ? Math.Min(Duration > 0 ? Duration : double.MaxValue, Time + (DateTime.UtcNow - timeAt).TotalSeconds) : Time;

    public async Task StartAsync(string url, string contentType, string title, bool live)
    {
        Title = title;
        tcp = new TcpClient();
        using (var t = new CancellationTokenSource(6000)) await tcp.ConnectAsync(Device.Ip, Device.Port, t.Token);
        // Cast ierīcēm ir paštaisīts sertifikāts; savienojums ir tikai uz lietotāja izvēlēto ierīci lokālajā tīklā
        ssl = new SslStream(tcp.GetStream(), false);
        await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = Device.Ip.ToString(), RemoteCertificateValidationCallback = (_, _, _, _) => true });
        _ = Task.Run(ReadLoop);
        await Send(NsConn, "receiver-0", new JsonObject { ["type"] = "CONNECT" });
        _ = Task.Run(Heartbeat);
        launched = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await Send(NsRecv, "receiver-0", new JsonObject { ["type"] = "LAUNCH", ["appId"] = AppId, ["requestId"] = ++req });
        if (await Task.WhenAny(launched.Task, Task.Delay(15000)) != launched.Task) throw new TimeoutException("TV neatbild (LAUNCH)");
        await Send(NsConn, transport!, new JsonObject { ["type"] = "CONNECT" });
        loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await Send(NsMedia, transport!, new JsonObject
        {
            ["type"] = "LOAD", ["requestId"] = ++req, ["sessionId"] = sessionId, ["autoplay"] = true, ["currentTime"] = 0,
            ["media"] = new JsonObject
            {
                ["contentId"] = url, ["contentType"] = contentType, ["streamType"] = live ? "LIVE" : "BUFFERED",
                ["metadata"] = new JsonObject { ["metadataType"] = 0, ["title"] = title },
            },
        });
        if (await Task.WhenAny(loaded.Task, Task.Delay(30000)) != loaded.Task) throw new TimeoutException("TV neielādēja video");
        if (!loaded.Task.Result) throw new IOException(Error ?? "LOAD_FAILED");
    }

    Task Media(string type, JsonObject? extra = null)
    {
        if (transport == null || mediaSession == 0) return Task.CompletedTask;
        var o = new JsonObject { ["type"] = type, ["requestId"] = ++req, ["mediaSessionId"] = mediaSession };
        if (extra != null) foreach (var kv in extra.ToList()) { extra.Remove(kv.Key); o[kv.Key] = kv.Value; }
        return Send(NsMedia, transport, o);
    }
    public Task Play() => Media("PLAY");
    public Task Pause() => Media("PAUSE");
    public Task Seek(double s) { Time = s; timeAt = DateTime.UtcNow; return Media("SEEK", new JsonObject { ["currentTime"] = s }); }
    public Task SetVolume(double v) { Volume = v; return Send(NsRecv, "receiver-0", new JsonObject { ["type"] = "SET_VOLUME", ["requestId"] = ++req, ["volume"] = new JsonObject { ["level"] = Math.Clamp(v, 0, 1) } }); }
    public Task SetMuted(bool m) { Muted = m; return Send(NsRecv, "receiver-0", new JsonObject { ["type"] = "SET_VOLUME", ["requestId"] = ++req, ["volume"] = new JsonObject { ["muted"] = m } }); }
    public async Task StopAsync()
    {
        try
        {
            if (sessionId != null) await Send(NsRecv, "receiver-0", new JsonObject { ["type"] = "STOP", ["requestId"] = ++req, ["sessionId"] = sessionId });
        }
        catch { }
        Dispose();
    }

    async Task Heartbeat()
    {
        while (!cts.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(5000, cts.Token);
                await Send(NsBeat, "receiver-0", new JsonObject { ["type"] = "PING" });
                if (State is "PLAYING" or "BUFFERING") await Media("GET_STATUS");
            }
            catch { break; }
        }
    }

    async Task Send(string ns, string dest, JsonObject payload)
    {
        if (ssl == null) return;
        var msg = Proto(ns, dest, payload.ToJsonString());
        var frame = new byte[4 + msg.Length];
        frame[0] = (byte)(msg.Length >> 24); frame[1] = (byte)(msg.Length >> 16); frame[2] = (byte)(msg.Length >> 8); frame[3] = (byte)msg.Length;
        msg.CopyTo(frame, 4);
        await wlock.WaitAsync();
        try { await ssl.WriteAsync(frame, cts.Token); await ssl.FlushAsync(); }
        finally { wlock.Release(); }
    }

    // CastMessage protobuf: 1 protocol_version, 2 source_id, 3 destination_id, 4 namespace, 5 payload_type, 6 payload_utf8
    static byte[] Proto(string ns, string dest, string json)
    {
        var o = new MemoryStream();
        void Var(long v) { while (v > 0x7F) { o.WriteByte((byte)(v & 0x7F | 0x80)); v >>= 7; } o.WriteByte((byte)v); }
        void Str(int f, string s) { var b = Encoding.UTF8.GetBytes(s); o.WriteByte((byte)(f << 3 | 2)); Var(b.Length); o.Write(b); }
        o.WriteByte(0x08); o.WriteByte(0);
        Str(2, "sender-0"); Str(3, dest); Str(4, ns);
        o.WriteByte(0x28); o.WriteByte(0);
        Str(6, json);
        return o.ToArray();
    }

    static (string Ns, string Json) Unproto(byte[] d)
    {
        int p = 0; string ns = "", js = "";
        long Var() { long v = 0; int sh = 0; while (true) { var b = d[p++]; v |= (long)(b & 0x7F) << sh; if (b < 0x80) break; sh += 7; } return v; }
        while (p < d.Length)
        {
            var tag = (int)Var(); int f = tag >> 3, w = tag & 7;
            if (w == 0) { Var(); continue; }
            if (w != 2) break;
            var len = (int)Var(); var s = Encoding.UTF8.GetString(d, p, len); p += len;
            if (f == 4) ns = s; else if (f == 6) js = s;
        }
        return (ns, js);
    }

    async Task ReadLoop()
    {
        var hdr = new byte[4];
        try
        {
            while (!cts.IsCancellationRequested && ssl != null)
            {
                await ssl.ReadExactlyAsync(hdr, cts.Token);
                var len = (hdr[0] << 24) | (hdr[1] << 16) | (hdr[2] << 8) | hdr[3];
                if (len <= 0 || len > 1 << 20) break;
                var buf = new byte[len];
                await ssl.ReadExactlyAsync(buf, cts.Token);
                var (ns, js) = Unproto(buf);
                if (js.Length > 0) Handle(ns, js);
            }
        }
        catch { }
        if (!cts.IsCancellationRequested) { State = "IDLE"; Ended?.Invoke(); }
    }

    void Handle(string ns, string js)
    {
        JsonNode? o;
        try { o = JsonNode.Parse(js); } catch { return; }
        var type = o?["type"]?.GetValue<string>();
        if (ns == NsBeat && type == "PING") { _ = Send(NsBeat, "receiver-0", new JsonObject { ["type"] = "PONG" }); return; }
        if (ns == NsConn && type == "CLOSE") { State = "IDLE"; Ended?.Invoke(); Dispose(); return; }
        if (ns == NsRecv && type == "RECEIVER_STATUS")
        {
            var st = o!["status"];
            if (st?["volume"] is { } v) { Volume = v["level"]?.GetValue<double>() ?? Volume; Muted = v["muted"]?.GetValue<bool>() ?? Muted; }
            var app = st?["applications"]?.AsArray().FirstOrDefault(a => a?["appId"]?.GetValue<string>() == AppId);
            if (app != null && transport == null)
            {
                transport = app["transportId"]?.GetValue<string>(); sessionId = app["sessionId"]?.GetValue<string>();
                launched?.TrySetResult(true);
            }
            else if (app == null && transport != null) { State = "IDLE"; Ended?.Invoke(); } // TV aizvēra lietotni (cits sāka straumēt)
            Changed?.Invoke();
            return;
        }
        if (ns != NsMedia) return;
        if (type is "LOAD_FAILED" or "LOAD_CANCELLED" or "INVALID_REQUEST") { Error = type; loaded?.TrySetResult(false); return; }
        if (type != "MEDIA_STATUS") return;
        var s = o!["status"]?.AsArray().FirstOrDefault();
        if (s == null) return;
        mediaSession = s["mediaSessionId"]?.GetValue<int>() ?? mediaSession;
        State = s["playerState"]?.GetValue<string>() ?? State;
        if (s["currentTime"] is { } ct) { Time = ct.GetValue<double>(); timeAt = DateTime.UtcNow; }
        if (s["media"]?["duration"] is { } du && du.GetValueKind() == JsonValueKind.Number) Duration = du.GetValue<double>();
        if (s["volume"] is { } vol) { /* straumes skaļums – lietojam ierīces skaļumu */ }
        if (State is "PLAYING" or "PAUSED" or "BUFFERING") loaded?.TrySetResult(true);
        if (State == "IDLE" && s["idleReason"]?.GetValue<string>() is { } why)
        {
            if (why == "ERROR") { Error = "ERROR"; loaded?.TrySetResult(false); }
            if (why is "FINISHED" or "CANCELLED" or "INTERRUPTED" or "ERROR") Ended?.Invoke();
        }
        Changed?.Invoke();
    }

    public void Dispose()
    {
        if (cts.IsCancellationRequested) return;
        cts.Cancel();
        try { ssl?.Dispose(); } catch { }
        try { tcp?.Dispose(); } catch { }
    }
}

/// <summary>Lokāls starpserveris TV: ielādē video ar vietnes galvenēm/sīkdatnēm, pievieno CORS, pārraksta HLS sarakstus; darbojas tikai straumēšanas laikā</summary>
public static class CastRelay
{
    record Item(string Url, string? File, string Referer, string Cookie, string Ua);
    static readonly Dictionary<string, Item> Items = new();
    static readonly Dictionary<Item, string> Tokens = new();
    static TcpListener? listener;
    static CancellationTokenSource? cts;
    static readonly HttpClient Http = new(new SocketsHttpHandler { AllowAutoRedirect = true, UseCookies = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { Timeout = Timeout.InfiniteTimeSpan };
    public static int Port { get; private set; }

    static void Ensure()
    {
        if (listener != null) return;
        listener = new TcpListener(IPAddress.Any, 0);
        listener.Start();
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        cts = new CancellationTokenSource();
        _ = Task.Run(Accept);
    }

    /// <summary>Aptur serveri un aizmirst adreses (kad straumēšana beigusies)</summary>
    public static void Stop()
    {
        cts?.Cancel();
        try { listener?.Stop(); } catch { }
        listener = null;
        lock (Items) { Items.Clear(); Tokens.Clear(); }
    }

    static string Add(Item it)
    {
        lock (Items)
        {
            // tiešraidēs saraksts atjaunojas ik pēc dažām sekundēm – tā pati adrese saņem to pašu žetonu
            if (Tokens.TryGetValue(it, out var old)) return old;
            var tok = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();
            Items[tok] = it; Tokens[it] = tok;
            return tok;
        }
    }

    /// <summary>Lokālā tīkla adrese, ko TV var sasniegt</summary>
    static string HostFor(IPAddress tv)
    {
        using var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        s.Connect(tv, 9);
        return ((IPEndPoint)s.LocalEndPoint!).Address.ToString();
    }

    public static string ForUrl(IPAddress tv, string url, string referer, string cookie, string ua)
    {
        Ensure();
        var ext = Path.GetExtension(new Uri(url).AbsolutePath);
        return $"http://{HostFor(tv)}:{Port}/m/{Add(new Item(url, null, referer, cookie, ua))}/v{ext}";
    }

    public static string ForFile(IPAddress tv, string path)
    {
        Ensure();
        return $"http://{HostFor(tv)}:{Port}/f/{Add(new Item("", path, "", "", ""))}/{Uri.EscapeDataString(Path.GetFileName(path))}";
    }

    static async Task Accept()
    {
        while (cts is { IsCancellationRequested: false } && listener != null)
        {
            TcpClient c;
            try { c = await listener.AcceptTcpClientAsync(cts.Token); } catch { break; }
            _ = Task.Run(() => Serve(c));
        }
    }

    static async Task Serve(TcpClient c)
    {
        using var _ = c;
        try
        {
            var ns = c.GetStream();
            var head = await ReadHead(ns);
            if (head == null) return;
            var lines = head.Split("\r\n");
            var rl = lines[0].Split(' ');
            if (rl.Length < 2) return;
            var method = rl[0];
            var hdrs = lines.Skip(1).Where(l => l.Contains(':')).ToDictionary(l => l[..l.IndexOf(':')].Trim().ToLowerInvariant(), l => l[(l.IndexOf(':') + 1)..].Trim(), StringComparer.OrdinalIgnoreCase);
            const string cors = "Access-Control-Allow-Origin: *\r\nAccess-Control-Allow-Headers: *\r\nAccess-Control-Allow-Methods: GET, HEAD, OPTIONS\r\nAccess-Control-Expose-Headers: Content-Length, Content-Range, Accept-Ranges\r\n";
            if (method == "OPTIONS") { await Write(ns, "HTTP/1.1 204 No Content\r\n" + cors + "Content-Length: 0\r\nConnection: close\r\n\r\n"); return; }
            var parts = rl[1].Split('/', StringSplitOptions.RemoveEmptyEntries);
            Item? it = null;
            if (parts.Length >= 2) lock (Items) Items.TryGetValue(parts[1], out it);
            if (it == null) { await Write(ns, "HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"); return; }
            hdrs.TryGetValue("range", out var range);
            if (it.File != null) { await ServeFile(ns, it.File, range, method == "HEAD", cors); return; }

            var rq = new HttpRequestMessage(method == "HEAD" ? HttpMethod.Head : HttpMethod.Get, it.Url);
            if (it.Ua.Length > 0) rq.Headers.TryAddWithoutValidation("User-Agent", it.Ua);
            if (it.Referer.Length > 0) { rq.Headers.TryAddWithoutValidation("Referer", it.Referer); rq.Headers.TryAddWithoutValidation("Origin", new Uri(it.Referer).GetLeftPart(UriPartial.Authority)); }
            if (it.Cookie.Length > 0) rq.Headers.TryAddWithoutValidation("Cookie", it.Cookie);
            if (range != null) rq.Headers.TryAddWithoutValidation("Range", range);
            using var rs = await Http.SendAsync(rq, HttpCompletionOption.ResponseHeadersRead);
            var ctype = rs.Content.Headers.ContentType?.MediaType ?? "";
            var final = rs.RequestMessage?.RequestUri?.ToString() ?? it.Url;
            var isList = ctype.Contains("mpegurl", StringComparison.OrdinalIgnoreCase) || final.Split('?')[0].EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase);
            if (isList && rs.IsSuccessStatusCode)
            {
                var text = await rs.Content.ReadAsStringAsync();
                var host = hdrs.TryGetValue("host", out var h) ? h : "";
                var body = Encoding.UTF8.GetBytes(RewriteM3u8(text, final, it, host));
                await Write(ns, $"HTTP/1.1 200 OK\r\nContent-Type: application/vnd.apple.mpegurl\r\nContent-Length: {body.Length}\r\nCache-Control: no-cache\r\n{cors}Connection: close\r\n\r\n");
                if (method != "HEAD") await ns.WriteAsync(body);
                return;
            }
            var sb = new StringBuilder($"HTTP/1.1 {(int)rs.StatusCode} {rs.ReasonPhrase}\r\n");
            if (ctype.Length > 0) sb.Append("Content-Type: ").Append(rs.Content.Headers.ContentType).Append("\r\n");
            if (rs.Content.Headers.ContentLength is { } cl) sb.Append("Content-Length: ").Append(cl).Append("\r\n");
            if (rs.Content.Headers.ContentRange is { } cr) sb.Append("Content-Range: ").Append(cr).Append("\r\n");
            sb.Append("Accept-Ranges: bytes\r\n").Append(cors).Append("Connection: close\r\n\r\n");
            await Write(ns, sb.ToString());
            if (method != "HEAD") await (await rs.Content.ReadAsStreamAsync()).CopyToAsync(ns, 1 << 16);
        }
        catch { }
    }

    /// <summary>Visas saites HLS sarakstā (segmenti, apakšsaraksti, atslēgas) pārvērš par starpservera saitēm</summary>
    static string RewriteM3u8(string text, string baseUrl, Item it, string host)
    {
        var b = new Uri(baseUrl);
        string Prox(string u)
        {
            var abs = new Uri(b, u).ToString();
            var ext = Path.GetExtension(new Uri(abs).AbsolutePath);
            return $"http://{host}/m/{Add(it with { Url = abs })}/s{ext}";
        }
        var sb = new StringBuilder();
        foreach (var raw in text.Split('\n'))
        {
            var l = raw.TrimEnd('\r');
            if (l.Length == 0) { sb.Append('\n'); continue; }
            if (l.StartsWith('#')) sb.Append(Regex.Replace(l, "URI=\"([^\"]+)\"", m => "URI=\"" + Prox(m.Groups[1].Value) + "\""));
            else sb.Append(Prox(l));
            sb.Append('\n');
        }
        return sb.ToString();
    }

    static async Task ServeFile(NetworkStream ns, string path, string? range, bool head, string cors)
    {
        await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16, true);
        long len = fs.Length, from = 0, to = len - 1;
        var m = range != null ? Regex.Match(range, @"bytes=(\d*)-(\d*)") : Match.Empty;
        if (m.Success)
        {
            if (m.Groups[1].Value.Length > 0) from = long.Parse(m.Groups[1].Value);
            if (m.Groups[2].Value.Length > 0) to = Math.Min(len - 1, long.Parse(m.Groups[2].Value));
            if (m.Groups[1].Value.Length == 0 && m.Groups[2].Value.Length > 0) { from = len - long.Parse(m.Groups[2].Value); to = len - 1; }
        }
        var type = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".mp4" or ".m4v" => "video/mp4", ".webm" => "video/webm", ".mkv" => "video/x-matroska", ".mov" => "video/quicktime",
            ".mp3" => "audio/mpeg", ".m4a" or ".aac" => "audio/mp4", ".ogg" or ".opus" => "audio/ogg", ".wav" => "audio/wav", ".flac" => "audio/flac",
            ".jpg" or ".jpeg" => "image/jpeg", ".png" => "image/png", ".webp" => "image/webp", ".gif" => "image/gif", _ => "application/octet-stream",
        };
        var status = m.Success ? "206 Partial Content" : "200 OK";
        var cr = m.Success ? $"Content-Range: bytes {from}-{to}/{len}\r\n" : "";
        await Write(ns, $"HTTP/1.1 {status}\r\nContent-Type: {type}\r\nContent-Length: {to - from + 1}\r\n{cr}Accept-Ranges: bytes\r\n{cors}Connection: close\r\n\r\n");
        if (head) return;
        fs.Position = from;
        var buf = new byte[1 << 16]; long left = to - from + 1;
        while (left > 0)
        {
            var n = await fs.ReadAsync(buf.AsMemory(0, (int)Math.Min(buf.Length, left)));
            if (n <= 0) break;
            await ns.WriteAsync(buf.AsMemory(0, n));
            left -= n;
        }
    }

    static async Task<string?> ReadHead(NetworkStream ns)
    {
        var buf = new List<byte>(1024); var one = new byte[1];
        while (buf.Count < 16384)
        {
            if (await ns.ReadAsync(one) <= 0) return null;
            buf.Add(one[0]);
            int n = buf.Count;
            if (n >= 4 && buf[n - 4] == 13 && buf[n - 3] == 10 && buf[n - 2] == 13 && buf[n - 1] == 10) return Encoding.ASCII.GetString(buf.ToArray());
        }
        return null;
    }

    static Task Write(NetworkStream ns, string s) => ns.WriteAsync(Encoding.ASCII.GetBytes(s)).AsTask();

    /// <summary>Atbildes Content-Type (pirmie baiti ar lapas galvenēm); "" – nevar noteikt</summary>
    public static async Task<string> ProbeAsync(string url, string referer, string cookie, string ua)
    {
        try
        {
            using var rq = new HttpRequestMessage(HttpMethod.Get, url);
            if (ua.Length > 0) rq.Headers.TryAddWithoutValidation("User-Agent", ua);
            if (referer.Length > 0) rq.Headers.TryAddWithoutValidation("Referer", referer);
            if (cookie.Length > 0) rq.Headers.TryAddWithoutValidation("Cookie", cookie);
            rq.Headers.TryAddWithoutValidation("Range", "bytes=0-1023");
            using var cts = new CancellationTokenSource(8000);
            using var rs = await Http.SendAsync(rq, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            return rs.Content.Headers.ContentType?.MediaType ?? "";
        }
        catch { return ""; }
    }

    public static string ContentType(string url, string kind)
    {
        if (kind == "hls" || url.Split('?')[0].EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase)) return "application/x-mpegURL";
        return Path.GetExtension(url.Split('?')[0]).ToLowerInvariant() switch
        {
            ".webm" => "video/webm", ".mp3" => "audio/mpeg", ".m4a" or ".aac" => "audio/mp4", ".ogg" or ".opus" => "audio/ogg",
            ".wav" => "audio/wav", ".flac" => "audio/flac", ".mkv" => "video/x-matroska",
            _ => kind == "audio" ? "audio/mpeg" : "video/mp4",
        };
    }
}
