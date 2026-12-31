using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace Brauzer;

/// <summary>Lejupielāde pa daļām: pārņem no WebView2 tikai tad, kad serveris to tiešām atļauj; citādi viss paliek pa vecam</summary>
public static partial class Downloads
{
    static string StatePath(long id) => Path.Combine(Settings.Root, "downloads", id + ".json");

    static async Task SplitAsync(MainWindow w, CoreWebView2 cw, DlEntry it, CoreWebView2DownloadOperation op, bool overwrite)
    {
        SplitDownload? sp = null;
        try
        {
            if (S.DlConnections < 2 || it.Total < SplitDownload.MinSize || !it.Url.StartsWith("http") || op.MimeType == "text/html") return;
            sp = new SplitDownload(new SplitDownload.Saved
            {
                Id = it.Id, Url = it.Url, Path = it.Path, Temp = Unique(it.Path + ".brauzer"), Referer = RefererFor(cw.Source, it.Url), Overwrite = overwrite,
            }, S.DlConnections) { StateFile = it.Private || it.Id == 0 ? null : StatePath(it.Id) };
            Wire(sp, it.Profile);

            var i = await sp.ProbeAsync();
            // tas pats fails? (POST vai vienreizēja saite var atdot ko citu)
            if (i == null || i.Total != it.Total || i.ContentType == "text/html" || (op.ContentDisposition.Length > 0 && i.Disposition.Length > 0 && op.ContentDisposition != i.Disposition)) return;
            // ja liela daļa jau saņemta, pārslēgties nav vērts
            if (it.State != 0 || it.Paused || op.State != CoreWebView2DownloadState.InProgress || op.BytesReceived > it.Total / 4) return;
            if (!sp.Prepare(i)) return;

            it.Switching = true;
            op.Pause();
            var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            sp.FirstData = () => first.TrySetResult();
            var run = sp.RunAsync();
            await Task.WhenAny(first.Task, run);
            if (!first.Task.IsCompleted || it.State != 0 || !Items.Contains(it))
            {
                await sp.StopAsync();
                sp.Discard();
                it.Switching = false;
                if (it.State == 0) op.Resume(); // parastā lejupielāde turpina no savas vietas
                return;
            }
            it.Received = sp.Received; it.Rebase();
            it.Split = sp; it.Op = null; it.Switching = false;
            op.Cancel();
            await FollowAsync(w, it, sp, run);
        }
        catch (Exception e) when (it.Split == null)
        {
            // pārbaude neizdevās (tīkls, aizvērta cilne) – paliek parastā lejupielāde
            System.Diagnostics.Debug.WriteLine(e.Message);
            if (it.Switching)
            {
                it.Switching = false;
                if (sp != null) { await sp.StopAsync(); sp.Discard(); }
                try { if (it.State == 0) op.Resume(); } catch { }
            }
        }
    }

    static async Task FollowAsync(MainWindow w, DlEntry it, SplitDownload sp, Task<SplitDownload.End> run)
    {
        void Show() { it.Received = sp.Received; it.Tick(); Changed?.Invoke(); }
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        timer.Tick += (_, _) => { if (it.State == 0 && !it.Paused) Show(); };
        timer.Start();
        SplitDownload.End end;
        try
        {
            end = await run;
            if (end == SplitDownload.End.Changed && it.State == 0)
            {
                // fails serverī ir nomainīts – sāk no jauna, vienu reizi
                sp.Discard();
                SplitDownload.Info? i = null;
                try { i = await sp.ProbeAsync(); } catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException) { }
                if (it.State != 0) return;
                if (i != null && i.ContentType != "text/html" && sp.Prepare(i)) { it.Total = i.Total; it.Received = 0; it.Rebase(); end = await sp.RunAsync(); }
            }
        }
        finally { timer.Stop(); }
        if (it.State != 0) return; // atcelta
        Show();
        if (end == SplitDownload.End.Done)
        {
            try { it.Path = await Task.Run(() => sp.Finish(Unique, sp.StateFile == null)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Stopped(it, L.T("Diskā nevar ierakstīt")); return; }
            if (it.State != 0) return;
            it.Merging = true;
            Close(it, 1);
            Unseen = true;
            Changed?.Invoke();
            Finished(w, it);
            await Task.Delay(900);
            it.Merging = false;
            it.Split = null;
            DropPrivate();
            return;
        }
        if (end == SplitDownload.End.Changed) { sp.Discard(); it.Split = null; Close(it, 2); Changed?.Invoke(); return; }
        Stopped(it, end switch
        {
            SplitDownload.End.Lost => L.T("Savienojums pārtrūka"),
            SplitDownload.End.Refused => L.T("Serveris failu vairs nedod – lejupielādē no lapas vēlreiz"),
            SplitDownload.End.Disk => L.T("Diskā nevar ierakstīt"),
            _ => null,
        });
    }

    static void Stopped(DlEntry it, string? why) { it.Note = why; it.Paused = true; it.Rebase(); it.Tick(); RaiseChanged(); }

    static void Close(DlEntry it, int state)
    {
        it.Ended = Store.Now();
        it.Op = null;
        it.State = state;
        try { Store.FinishDownload(it.Id, it.Path, it.Total, state); } catch { }
        it.Refresh();
    }

    static async void ToggleSplit(DlEntry d)
    {
        if (d.Split is not { } sp || d.State != 0) return;
        if (!d.Paused) { d.Note = null; d.Paused = true; d.Tick(); await sp.StopAsync(); return; }
        if (sp.Running) return; // iepriekšējā pauze vēl beidzas
        d.Note = null; d.Paused = false;
        d.Received = sp.Received; d.Rebase(); d.Tick();
        sp.Connections = Math.Clamp(S.DlConnections, 1, 8);
        if ((App.LastActive ?? App.Windows.LastOrDefault()) is { } w) await FollowAsync(w, d, sp, sp.RunAsync());
    }

    /// <summary>Atceļ jebkuru lejupielādi (parasto, dalīto vai paša Brauzer straumi)</summary>
    public static async void Cancel(DlEntry d)
    {
        if (d.State != 0) return;
        d.Cancel?.Cancel();
        if (d.Split is { } sp)
        {
            Close(d, 3);
            Changed?.Invoke();
            await sp.StopAsync();
            sp.Discard();
            d.Split = null;
            return;
        }
        if (d.Op == null) return;
        var idle = d.Paused || d.Switching; // apturētai WebView2 stāvokli vairs nemaina
        try { d.Op.Cancel(); } catch { }
        if (idle && d.State == 0) { Close(d, 3); Changed?.Invoke(); }
    }

    /// <summary>Pārlūku aizverot: pieraksta, kur katra daļa apstājās; privātajām nepabeigtos failus izdzēš</summary>
    public static void StopAll()
    {
        var all = Items.Where(i => i.State == 0 && i.Split != null).Select(i => i.Split!).ToList();
        if (all.Count == 0) return;
        try { Task.WaitAll(all.Select(s => Task.Run(async () => { await s.StopAsync(); if (s.StateFile == null) s.Discard(); })).ToArray(), 3000); } catch { }
    }

    /// <summary>Iepriekšējā reizē nepabeigta dalītā lejupielāde – rāda apturētu, ar ▶ turpina</summary>
    static void RestoreSplit(DlEntry it)
    {
        var f = StatePath(it.Id);
        if (!File.Exists(f) || SplitDownload.Load(f) is not { } st || st.Path != it.Path) return;
        var sp = new SplitDownload(st, S.DlConnections) { StateFile = f };
        Wire(sp, "Default");
        it.Total = st.Total; it.Received = sp.Received; it.Rebase();
        it.Split = sp; it.State = 0; it.Paused = true;
    }

    // ---------- Galvenes ----------

    /// <summary>Kā pārlūks: tai pašai vietnei visa adrese, citai tikai domēns, no https uz http – neko</summary>
    static string RefererFor(string page, string url)
    {
        if (!Uri.TryCreate(page, UriKind.Absolute, out var p) || !p.Scheme.StartsWith("http") || !Uri.TryCreate(url, UriKind.Absolute, out var u)) return "";
        if (p.Scheme == "https" && u.Scheme != "https") return "";
        return p.GetLeftPart(UriPartial.Authority) == u.GetLeftPart(UriPartial.Authority) ? p.GetLeftPart(UriPartial.Query) : p.GetLeftPart(UriPartial.Authority) + "/";
    }

    static void Wire(SplitDownload sp, string profile) =>
        sp.Headers = url => Application.Current.Dispatcher.InvokeAsync(() => HeadersAsync(profile, sp.State.Referer, url)).Task.Unwrap();

    /// <summary>Tā paša profila sīkdatnes tieši šai adresei (pāradresācijām prasa katrai atsevišķi)</summary>
    static async Task<Dictionary<string, string>> HeadersAsync(string profile, string referer, string url)
    {
        var h = new Dictionary<string, string>();
        var cw = App.Windows.SelectMany(w => w.AllTabs).Select(t => { try { return t.Web.CoreWebView2 is { } c && c.Profile.ProfileName == profile ? c : null; } catch { return null; } }).FirstOrDefault(c => c != null);
        if (referer.Length > 0) h["Referer"] = referer;
        if (cw == null) return h;
        try
        {
            h["User-Agent"] = cw.Settings.UserAgent;
            var to = new Uri(url).Host;
            var from = referer.Length > 0 ? new Uri(referer).Host : to;
            var same = to == from || to.EndsWith("." + from) || from.EndsWith("." + to);
            var list = (await cw.CookieManager.GetCookiesAsync(url)).Where(c => same || c.SameSite != CoreWebView2CookieSameSiteKind.Strict).ToList();
            if (list.Count > 0) h["Cookie"] = string.Join("; ", list.Select(c => c.Name + "=" + c.Value));
        }
        catch { }
        return h;
    }
}
