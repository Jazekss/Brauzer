using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace Brauzer;

/// <summary>Viena procesa mērījums</summary>
public record ProcSample(int Pid, string Kind, double Cpu, long Mem, List<string> Urls);

/// <summary>Mēra Brauzer un WebView2 procesu CPU un RAM (kopīgs visiem logiem).</summary>
public static class PerfMonitor
{
    static readonly Dictionary<int, (TimeSpan Cpu, DateTime At)> Last = new();
    public static List<ProcSample> Samples { get; private set; } = new();
    public static double TotalCpu { get; private set; }
    public static long TotalMem { get; private set; }
    public static event Action? Sampled;
    static DispatcherTimer? timer;
    static int users;

    public static void Use() { users++; if (timer != null) return; timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }; timer.Tick += async (_, _) => await SampleAsync(); timer.Start(); _ = SampleAsync(); }
    public static void Release() { users = Math.Max(0, users - 1); if (users == 0) { timer?.Stop(); timer = null; } }

    static bool busy;
    public static async Task SampleAsync()
    {
        if (busy || !App.S.ShowPerf && !App.S.HeavyWarn && TaskManagerPage.Open == 0) return;
        busy = true;
        try
        {
            IReadOnlyList<CoreWebView2ProcessExtendedInfo> infos;
            try { infos = await (await App.EnvAsync()).GetProcessExtendedInfosAsync(); }
            catch { infos = Array.Empty<CoreWebView2ProcessExtendedInfo>(); } // WebView2 vēl nav palaists (tikai iekšējās lapas)
            var list = new List<ProcSample>();
            var now = DateTime.UtcNow;
            void Add(int pid, string kind, List<string> urls)
            {
                try
                {
                    using var p = Process.GetProcessById(pid);
                    var cpu = p.TotalProcessorTime;
                    double pct = 0;
                    if (Last.TryGetValue(pid, out var l))
                    {
                        var dt = (now - l.At).TotalMilliseconds;
                        if (dt > 0) pct = (cpu - l.Cpu).TotalMilliseconds / dt / Environment.ProcessorCount * 100;
                    }
                    Last[pid] = (cpu, now);
                    list.Add(new ProcSample(pid, kind, Math.Max(0, pct), p.PrivateMemorySize64, urls));
                }
                catch { }
            }
            Add(Environment.ProcessId, "app", new());
            foreach (var i in infos)
            {
                var urls = i.AssociatedFrameInfos.Select(f => f.Source).Where(s => !string.IsNullOrEmpty(s)).ToList();
                Add(i.ProcessInfo.ProcessId, i.ProcessInfo.Kind.ToString(), urls);
            }
            foreach (var pid in Last.Keys.Where(k => list.All(s => s.Pid != k)).ToList()) Last.Remove(pid);
            Samples = list;
            TotalCpu = list.Sum(s => s.Cpu);
            TotalMem = list.Sum(s => s.Mem);
            Sampled?.Invoke();
        }
        catch { }
        finally { busy = false; }
    }

    /// <summary>Cilnes renderētāja process (pēc lapas adreses galvenajā rāmī)</summary>
    public static ProcSample? ForTab(BrowserTab t)
    {
        if (t.IsInternal || t.Web.CoreWebView2 == null || t.Sleeping) return null;
        var url = t.Web.CoreWebView2.Source;
        return Samples.FirstOrDefault(s => s.Kind == "Renderer" && s.Urls.Contains(url));
    }
}

public partial class MainWindow
{
    DispatcherTimer? saverTimer;
    bool perfUsed;
    readonly Dictionary<BrowserTab, int> heavyCount = new();
    readonly HashSet<BrowserTab> heavyWarned = new();

    void StartMonitors()
    {
        saverTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
        saverTimer.Tick += (_, _) => SleepBackground(force: false);
        saverTimer.Start();
        PerfMonitor.Sampled += OnPerf;
        PerfMonitor.Use(); perfUsed = true;
        Downloads.Changed += OnDownloadsChanged;
        Watcher.Start();
        ApplySaver();
    }

    void StopMonitors()
    {
        saverTimer?.Stop();
        PerfMonitor.Sampled -= OnPerf;
        if (perfUsed) PerfMonitor.Release();
        perfUsed = false;
        Downloads.Changed -= OnDownloadsChanged;
    }

    void OnDownloadsChanged() => Dispatcher.BeginInvoke(UpdateDownloadButton);

    void OnPerf()
    {
        if (S.ShowPerf)
        {
            PerfCpu.Text = $"{PerfMonitor.TotalCpu:0} %";
            PerfRam.Text = Fmt.Size(PerfMonitor.TotalMem);
        }
        if (!S.HeavyWarn) return;
        foreach (var t in Tabs.ToList())
        {
            var s = PerfMonitor.ForTab(t);
            var heavy = s != null && (s.Cpu > 55 || s.Mem > 1_500_000_000L);
            heavyCount[t] = heavy ? heavyCount.GetValueOrDefault(t) + 1 : 0;
            // ~8 sekundes pēc kārtas liela slodze – brīdina vienreiz par šo cilni
            if (heavyCount[t] >= 4 && heavyWarned.Add(t))
                ShowBar("", L.T("Cilne stipri noslogo datoru"), $"{Short(t.Title, 50)} · CPU {s!.Cpu:0} % · RAM {Fmt.Size(s.Mem)}",
                    (L.T("Iemidzināt"), false, () => { if (t == cur) { var o = Tabs.FirstOrDefault(x => x != t); if (o != null) Activate(o); } SleepTab(t); }),
                    (L.T("Aizvērt cilni"), true, () => CloseTab(t)));
        }
    }

    void Perf_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) => OpenTaskManager();

    internal void OpenTaskManager()
    {
        var existing = App.Windows.SelectMany(w => w.Tabs.Select(t => (w, t))).FirstOrDefault(x => x.t.InternalUrl == "brauzer://tasks");
        if (existing.t != null) { existing.w.Activate(); existing.w.Activate(existing.t); return; }
        OpenTab("brauzer://tasks", index: cur != null ? Tabs.IndexOf(cur) + 1 : -1);
    }

    // ---------- Taupības režīms ----------

    internal void ApplySaver()
    {
        foreach (var t in Tabs)
        {
            var cw = t.Web.CoreWebView2;
            if (cw == null) continue;
            try
            {
                cw.MemoryUsageTargetLevel = S.Saver == 2 && !t.Frame.IsVisible ? CoreWebView2MemoryUsageTargetLevel.Low : CoreWebView2MemoryUsageTargetLevel.Normal;
            }
            catch { }
        }
    }

    /// <summary>Iemidzina fona cilnes (taupības režīmā – pēc noteiktā laika, ar roku – uzreiz)</summary>
    internal void SleepBackground(bool force)
    {
        if (!force && S.Saver == 0) return;
        var minutes = S.Saver == 2 ? 5 : Math.Max(1, S.SleepMinutes);
        var n = 0;
        foreach (var t in Tabs)
        {
            if (t == cur || t == cur?.SplitWith || t.Sleeping || t.IsInternal || t.Loading || t.Audible || t.Web.CoreWebView2 == null) continue;
            if (!force && (DateTime.Now - t.LastActive).TotalMinutes < minutes) continue;
            if (SleepTab(t)) n++;
        }
        ApplySaver();
        if (force) Toast(n > 0 ? L.T("Iemidzinātas cilnes: {0}", n) : L.T("Nav ko iemidzināt"));
    }

    internal bool SleepTab(BrowserTab t)
    {
        var cw = t.Web.CoreWebView2;
        if (cw == null || t.Frame.IsVisible) return false;
        t.Web.Visibility = Visibility.Collapsed;
        try
        {
            cw.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
            t.Sleeping = true; // uzreiz parāda kā iemidzinātu; ja WebView2 atsakās, atgriež atpakaļ
            _ = SuspendAsync(t, cw);
            return true;
        }
        catch { return false; }
    }

    async Task SuspendAsync(BrowserTab t, CoreWebView2 cw)
    {
        try
        {
            var ok = await cw.TrySuspendAsync();
            if (!ok) { t.Sleeping = false; App.Log(new Exception("TrySuspend=false: " + t.Url)); }
        }
        catch (Exception ex) { t.Sleeping = false; App.Log(ex); }
    }

    void Wake(BrowserTab t)
    {
        t.Sleeping = false;
        var cw = t.Web.CoreWebView2;
        if (cw == null) return;
        try { cw.Resume(); cw.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal; } catch { }
        heavyCount.Remove(t);
    }
}
