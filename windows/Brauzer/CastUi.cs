using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace Brauzer;

/// <summary>Straumēšana uz TV: ierīces izvēle, video no lapas vai fails no datora, pults logs</summary>
public partial class MainWindow
{
    static CastSession? castSession;
    static Window? castWin;
    internal static bool Casting => castSession != null;

    async Task<CastDevice?> PickCastDevice(UIElement anchor, bool alwaysAsk = false)
    {
        Toast(L.T("Meklē TV tīklā…"));
        var list = await CastDiscovery.FindAsync();
        if (list.Count == 0) { Toast(L.T("TV netika atrasts. Pārbaudi, vai TV ir ieslēgts un vienā tīklā ar datoru.")); return null; }
        var last = list.FirstOrDefault(d => d.Id == S.CastDevice);
        if (list.Count == 1 && !alwaysAsk) return list[0];
        var tcs = new TaskCompletionSource<CastDevice?>();
        var m = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom };
        foreach (var d in list.OrderBy(d => d != last))
            MI(m, d.Name, d == last ? "\uE73E" : "\uE7F4", () => tcs.TrySetResult(d));
        m.Closed += (_, _) => Dispatcher.BeginInvoke(() => tcs.TrySetResult(null), DispatcherPriority.Background);
        m.IsOpen = true;
        return await tcs.Task;
    }

    /// <summary>Straumē lapas video: TV saņem to caur Brauzer starpserveri (ar lapas sīkdatnēm un adresi), tāpēc strādā arī tur, kur TV pats nevar</summary>
    /// <summary>Poga video stūrī: video adrese (ja tieša) vai lapā atrastā straume. Ierīci vienmēr jautā (lapa pati nevar sākt straumēt).</summary>
    internal void CastFromPage(BrowserTab t, string src, string title)
    {
        if (t != cur) return;
        string url = src, kind = src.Split('?')[0].EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase) ? "hls" : "video";
        if (!src.StartsWith("http"))
        {
            // MSE atskaņotāji (blob:) – ņem lapā atrasto straumi
            var best = t.Media.FirstOrDefault(x => x.Kind == "hls");
            if (best.Url == null) best = t.Media.FirstOrDefault(x => x.Kind == "video");
            if (best.Url == null) { Toast(L.T("Šim video neatradu adresi straumēšanai. Palaid video un mēģini vēlreiz.")); return; }
            url = best.Url; kind = best.Kind;
        }
        CastMedia(t, url, kind, title.Length > 0 ? title : t.Title, ask: true);
    }

    internal async void CastMedia(BrowserTab t, string url, string kind, string title, bool ask = false)
    {
        var dev = await PickCastDevice(MediaBtn, ask);
        if (dev == null) return;
        string cookie = "", ua = "";
        try
        {
            if (t.Web.CoreWebView2 is { } cw)
            {
                ua = cw.Settings.UserAgent;
                var list = await cw.CookieManager.GetCookiesAsync(url);
                cookie = string.Join("; ", list.Select(c => c.Name + "=" + c.Value));
            }
        }
        catch { }
        // pārbauda, vai adrese tiešām ir video, nevis HTML lapa
        var ctype = await CastRelay.ProbeAsync(url, t.Url, cookie, ua);
        if (ctype.StartsWith("text/html", StringComparison.OrdinalIgnoreCase))
        {
            lock (t.Media) t.Media.RemoveAll(x => x.Url == url);
            UpdateMedia();
            Toast(L.T("Šī adrese nav video – vietne atdod HTML lapu. Palaid video lapā un mēģini vēlreiz."));
            return;
        }
        if (ctype.Contains("mpegurl", StringComparison.OrdinalIgnoreCase)) kind = "hls";
        await StartCast(dev, t, CastRelay.ForUrl(dev.Ip, url, t.Url, cookie, ua), CastRelay.ContentType(url, kind), title, kind == "hls" && title.Contains("live", StringComparison.OrdinalIgnoreCase));
    }

    internal async void CastFile()
    {
        var d = new Microsoft.Win32.OpenFileDialog
        {
            Title = L.T("Straumēt failu uz TV"),
            Filter = L.T("Video, audio un attēli") + "|*.mp4;*.m4v;*.webm;*.mkv;*.mov;*.mp3;*.m4a;*.aac;*.ogg;*.opus;*.wav;*.flac;*.jpg;*.jpeg;*.png;*.webp;*.gif|" + L.T("Visi faili") + " (*.*)|*.*",
        };
        if (d.ShowDialog(this) != true) return;
        var dev = await PickCastDevice(LogoBtn);
        if (dev == null) return;
        var ext = System.IO.Path.GetExtension(d.FileName).ToLowerInvariant();
        var type = ext switch
        {
            ".webm" => "video/webm", ".mkv" => "video/x-matroska", ".mov" => "video/quicktime", ".mp3" => "audio/mpeg", ".m4a" or ".aac" => "audio/mp4",
            ".ogg" or ".opus" => "audio/ogg", ".wav" => "audio/wav", ".flac" => "audio/flac", ".jpg" or ".jpeg" => "image/jpeg", ".png" => "image/png",
            ".webp" => "image/webp", ".gif" => "image/gif", _ => "video/mp4",
        };
        await StartCast(dev, null, CastRelay.ForFile(dev.Ip, d.FileName), type, System.IO.Path.GetFileNameWithoutExtension(d.FileName), false);
    }

    async Task StartCast(CastDevice dev, BrowserTab? from, string url, string type, string title, bool live)
    {
        if (castSession != null) { await castSession.StopAsync(); castSession = null; }
        castWin?.Close();
        var s = new CastSession(dev);
        Toast(S.CastFwShown ? L.T("Savienojas ar {0}…", dev.Name) : L.T("Savienojas ar {0}… Ja Windows jautā par piekļuvi tīklam – atļauj «Privātajos tīklos», lai TV var saņemt video.", dev.Name));
        try { await s.StartAsync(url, type, title, live); }
        catch (Exception ex)
        {
            s.Dispose(); CastRelay.Stop();
            Toast(ex is TimeoutException && url.Contains(":" + CastRelay.Port + "/")
                ? L.T("{0} nevarēja ielādēt video. Ja Windows jautāja par piekļuvi tīklam, atļauj Brauzer «Privātajos tīklos» un mēģini vēlreiz.", dev.Name)
                : L.T("Neizdevās straumēt uz {0}: {1}", dev.Name, ex.Message));
            return;
        }
        S.CastDevice = dev.Id; S.CastFwShown = true; S.Save();
        castSession = s;
        // video datorā apstājas – citādi skan gan TV, gan datorā
        if (from?.Web.CoreWebView2 is { } fcw) _ = fcw.ExecuteScriptAsync("window.__bzCastPause?window.__bzCastPause():document.querySelectorAll('video,audio').forEach(function(v){v.pause()})");
        s.Ended += () => Dispatcher.BeginInvoke(() => { if (castSession == s) EndCast(); });
        ShowCastRemote();
    }

    static void EndCast()
    {
        castSession?.Dispose();
        castSession = null;
        CastRelay.Stop();
        castWin?.Close();
    }

    /// <summary>Pults: pauze, ±10 s, laika josla, skaļums, apturēt. Atjaunojas tikai, kamēr logs atvērts.</summary>
    internal void ShowCastRemote()
    {
        var s = castSession;
        if (s == null) return;
        if (castWin != null) { castWin.Activate(); return; }
        var (w, body) = FileTools.Card(this, L.T("Straumē uz {0}", s.Device.Name), 440);
        castWin = w;
        body.Children.Add(UI.Text(s.Title, 13, "Text", wrap: true, margin: new Thickness(0, 4, 0, 8)));
        var seek = new Slider { Minimum = 0, Maximum = 1, Margin = new Thickness(0, 0, 0, 2) };
        var times = new DockPanel();
        var tNow = UI.Text("0:00", 12, "Dim"); var tEnd = UI.Text("", 12, "Dim");
        DockPanel.SetDock(tEnd, Dock.Right); times.Children.Add(tEnd); times.Children.Add(tNow);
        body.Children.Add(seek); body.Children.Add(times);
        bool dragging = false;
        seek.PreviewMouseDown += (_, _) => dragging = true;
        seek.PreviewMouseUp += (_, _) => { dragging = false; _ = s.Seek(seek.Value); };

        var play = UI.IconButton("\uE769", () => { _ = s.State == "PLAYING" ? s.Pause() : s.Play(); }, L.T("Pauze / atskaņot"), 18);
        var back = UI.IconButton("\uED3C", () => _ = s.Seek(Math.Max(0, s.Now - 10)), L.T("10 s atpakaļ"), 16);
        var fwd = UI.IconButton("\uED3D", () => _ = s.Seek(s.Now + 10), L.T("10 s uz priekšu"), 16);
        var mute = UI.IconButton("\uE767", () => _ = s.SetMuted(!s.Muted), L.T("Izslēgt skaņu"), 16);
        var vol = new Slider { Minimum = 0, Maximum = 100, Value = s.Volume * 100, Width = 120, VerticalAlignment = VerticalAlignment.Center };
        vol.ValueChanged += (_, e) => { if (vol.IsMouseCaptureWithin || vol.IsKeyboardFocusWithin) _ = s.SetVolume(e.NewValue / 100); };
        var stop = UI.Button(L.T("Apturēt"), () => { _ = s.StopAsync(); EndCast(); }, "Btn", "\uE71A");
        var row = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        DockPanel.SetDock(stop, Dock.Right);
        row.Children.Add(stop);
        row.Children.Add(UI.HStack(4, back, play, fwd, mute, vol));
        body.Children.Add(row);
        body.Children.Add(UI.Text(L.T("Brauzer jāpatur atvērts – video uz TV iet caur šo datoru."), 11.5, "Dim", wrap: true, margin: new Thickness(0, 10, 0, 0)));

        static string Fmt(double v) { var t = TimeSpan.FromSeconds(Math.Max(0, v)); return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss"); }
        void Upd()
        {
            if (castSession != s) return;
            var now = s.Now;
            if (s.Duration > 0) { seek.Maximum = s.Duration; tEnd.Text = Fmt(s.Duration); seek.IsEnabled = true; } else { tEnd.Text = L.T("tiešraide"); seek.IsEnabled = false; }
            if (!dragging) seek.Value = Math.Min(seek.Maximum, now);
            tNow.Text = Fmt(dragging ? seek.Value : now);
            if (play.Content is TextBlock pt) pt.Text = s.State == "PLAYING" ? "\uE769" : "\uE768";
            else play.Content = s.State == "PLAYING" ? "\uE769" : "\uE768";
            if (!vol.IsMouseCaptureWithin) vol.Value = s.Volume * 100;
            mute.Opacity = s.Muted ? 0.5 : 1;
        }
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        timer.Tick += (_, _) => Upd();
        timer.Start();
        w.Closed += (_, _) => { timer.Stop(); if (castWin == w) castWin = null; };
        Upd();
        w.Show();
    }
}
