using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using NAudio.MediaFoundation;
using NAudio.Wave;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;

namespace Brauzer;

/// <summary>Video un audio pārveidošana ar Windows iebūvētajiem kodekiem (nekas nav jālejupielādē)</summary>
public static class MediaConvert
{
    static readonly string[] VideoExts = { ".mp4", ".m4v", ".mov", ".webm", ".mkv", ".avi", ".wmv", ".ts", ".3gp" };
    static readonly string[] AudioExts = { ".mp3", ".m4a", ".aac", ".wav", ".flac", ".ogg", ".oga", ".opus", ".wma" };
    public static bool Can(string path) { var e = Path.GetExtension(path).ToLowerInvariant(); return VideoExts.Contains(e) || AudioExts.Contains(e); }
    public static IEnumerable<string> Exts => VideoExts.Concat(AudioExts);
    public static bool IsVideoExt(string path) => VideoExts.Contains(Path.GetExtension(path).ToLowerInvariant());

    public record Info(string Path, long Size, TimeSpan Dur, string VCodec, int W, int H, double Fps, long VBitrate, string ACodec)
    {
        public bool HasVideo => W > 0;
        public bool HasAudio => ACodec.Length > 0;
        public string Text => string.Join(" · ", new[] { System.IO.Path.GetExtension(Path).TrimStart('.').ToUpperInvariant(), HasVideo ? $"{VCodec} {W}×{H}" : "", ACodec, Dur > TimeSpan.Zero ? Time(Dur) : "", Fmt.Size(Size) }.Where(x => x.Length > 0));
    }

    public record Options(string Ext, int Quality, int Height, TimeSpan From, TimeSpan To, bool Mute);

    static string Time(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");

    /// <summary>«1:23», «83», «1:02:03» → laiks; nederīgs – null</summary>
    public static TimeSpan? ParseTime(string s)
    {
        s = s.Trim().Replace(',', '.');
        if (s.Length == 0) return TimeSpan.Zero;
        double v = 0; var p = s.Split(':');
        if (p.Length > 3) return null;
        foreach (var x in p)
        {
            if (!double.TryParse(x, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var n)) return null;
            v = v * 60 + n;
        }
        return v < 360000 ? TimeSpan.FromSeconds(v) : null;
    }

    public static async Task<Info> ProbeAsync(string path)
    {
        try
        {
            path = Path.GetFullPath(path); // WinRT nepieņem «/»
            var f = await StorageFile.GetFileFromPathAsync(path);
            var p = await MediaEncodingProfile.CreateFromFileAsync(f);
            var d = (await f.Properties.GetVideoPropertiesAsync()).Duration;
            if (d <= TimeSpan.Zero) d = (await f.Properties.GetMusicPropertiesAsync()).Duration;
            if (d <= TimeSpan.Zero && p.Audio != null) try { d = await Task.Run(() => { using var r = new MediaFoundationReader(path); return r.TotalTime; }); } catch { }
            var v = p.Video; var fps = v != null && v.FrameRate.Denominator > 0 ? (double)v.FrameRate.Numerator / v.FrameRate.Denominator : 0;
            return new Info(path, new FileInfo(path).Length, d, v?.Subtype ?? "", (int)(v?.Width ?? 0), (int)(v?.Height ?? 0), fps, v?.Bitrate ?? 0, p.Audio?.Subtype ?? "");
        }
        catch (Exception ex) { App.Log(ex); throw new InvalidOperationException("codec"); }
    }

    static int AudioRate(Options o) => o.Ext switch { ".mp3" => new[] { 320, 192, 128 }[o.Quality], ".m4a" => new[] { 192, 160, 128 }[o.Quality], _ => 160 } * 1000;

    static (int W, int H) OutSize(Info i, int height)
    {
        var h = height > 0 && height < i.H ? height : i.H;
        return ((int)Math.Round(i.W * (double)h / i.H / 2) * 2, h / 2 * 2);
    }

    static long VideoRate(Info i, Options o)
    {
        var (w, h) = OutSize(i, o.Height);
        var r = (long)(w * h * Math.Clamp(i.Fps > 0 ? i.Fps : 30, 10, 60) * new[] { 0.14, 0.08, 0.045 }[o.Quality]);
        // nav jēgas tērēt vairāk nekā oriģinālā
        if (i.VBitrate > 0 && i.VBitrate < r) r = (long)(i.VBitrate * new[] { 1.0, 0.75, 0.5 }[o.Quality]);
        return Math.Max(r, 100_000);
    }

    static TimeSpan Length(Info i, Options o) { var end = o.To > TimeSpan.Zero && (i.Dur <= TimeSpan.Zero || o.To < i.Dur) ? o.To : i.Dur; return end > o.From ? end - o.From : TimeSpan.Zero; }

    /// <summary>Aptuvens rezultāta izmērs baitos (0 – nevar pateikt)</summary>
    public static long Estimate(Info i, Options o)
    {
        var s = Length(i, o).TotalSeconds;
        return (long)(o.Ext switch
        {
            ".mp4" => s * (VideoRate(i, o) + (i.HasAudio && !o.Mute ? AudioRate(o) : 0)) / 8,
            ".wav" => s * 48000 * 4,
            ".flac" => 0,
            _ => s * AudioRate(o) / 8,
        });
    }

    /// <summary>Pārveido failu; raksta pagaidu failā un tikai gatavu pārsauc. Atgriež jaunā faila ceļu.</summary>
    public static async Task<string> FileAsync(Info i, Options o, string outDir, IProgress<double>? progress, CancellationToken ct)
    {
        if (i.Dur > TimeSpan.Zero && Length(i, o) <= TimeSpan.Zero) throw new InvalidOperationException("time");
        outDir = Path.GetFullPath(outDir); Directory.CreateDirectory(outDir);
        var part = Path.Combine(outDir, "." + Guid.NewGuid().ToString("N")[..8] + ".part" + o.Ext);
        try
        {
            if (o.Ext == ".mp4") await VideoAsync(i, o, part, progress, ct);
            else if (o.Ext == ".flac") await FlacAsync(i, o, part, progress, ct);
            else await Task.Run(() => Audio(i, o, part, progress, ct), CancellationToken.None);
            ct.ThrowIfCancellationRequested();
            if (!File.Exists(part) || new FileInfo(part).Length == 0) throw new InvalidOperationException("codec");
            var name = Path.GetFileNameWithoutExtension(i.Path);
            for (var n = 1; ; n++)
            {
                var dst = Path.Combine(outDir, n == 1 ? name + o.Ext : $"{name} ({n}){o.Ext}");
                try { File.Move(part, dst); return dst; } catch (IOException) when (File.Exists(dst) && n < 1000) { }
            }
        }
        finally { try { File.Delete(part); } catch { } }
    }

    static async Task VideoAsync(Info i, Options o, string dst, IProgress<double>? progress, CancellationToken ct)
    {
        if (!i.HasVideo) throw new InvalidOperationException("codec");
        var src = await StorageFile.GetFileFromPathAsync(i.Path);
        var dir = await StorageFolder.GetFolderFromPathAsync(Path.GetDirectoryName(dst)!);
        var output = await dir.CreateFileAsync(Path.GetFileName(dst), CreationCollisionOption.ReplaceExisting);
        var p = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD1080p);
        var (w, h) = OutSize(i, o.Height);
        p.Video.Width = (uint)w; p.Video.Height = (uint)h; p.Video.Bitrate = (uint)Math.Min(VideoRate(i, o), 80_000_000);
        var fps = i.Fps is > 1 and <= 60.5 ? i.Fps : i.Fps > 60 ? 60 : 30;
        p.Video.FrameRate.Numerator = (uint)Math.Round(fps * 1000); p.Video.FrameRate.Denominator = 1000;
        if (o.Mute || !i.HasAudio) p.Audio = null; else p.Audio = AudioEncodingProperties.CreateAac(48000, 2, (uint)AudioRate(o));
        var t = new MediaTranscoder { TrimStartTime = o.From, HardwareAccelerationEnabled = true };
        if (o.To > TimeSpan.Zero && (i.Dur <= TimeSpan.Zero || o.To < i.Dur)) t.TrimStopTime = o.To;
        var r = await t.PrepareFileTranscodeAsync(src, output, p);
        if (!r.CanTranscode) throw new InvalidOperationException("codec");
        await r.TranscodeAsync().AsTask(ct, new Progress<double>(x => progress?.Report(x)));
    }

    /// <summary>Skaņas gabals ar progresu un atcelšanu</summary>
    sealed class Cut(IWaveProvider src, long bytes, IProgress<double>? progress, CancellationToken ct) : IWaveProvider
    {
        long done; int last = -1;
        public WaveFormat WaveFormat => src.WaveFormat;
        public int Read(byte[] buffer, int offset, int count)
        {
            ct.ThrowIfCancellationRequested();
            if (bytes > 0) count = (int)Math.Min(count, bytes - done);
            if (count <= 0) return 0;
            var n = src.Read(buffer, offset, count);
            done += n;
            var pc = bytes > 0 ? (int)(done * 100 / bytes) : 0;
            if (pc != last) progress?.Report(last = pc);
            return n;
        }
    }

    static void Audio(Info i, Options o, string dst, IProgress<double>? progress, CancellationToken ct)
    {
        if (!i.HasAudio) throw new InvalidOperationException("noaudio");
        using var reader = new MediaFoundationReader(i.Path);
        if (o.From > TimeSpan.Zero) reader.CurrentTime = o.From;
        // 48 kHz vai 44,1 kHz stereo – to prot visi kodētāji
        var rate = reader.WaveFormat.SampleRate % 11025 == 0 ? 44100 : 48000;
        using var res = new MediaFoundationResampler(reader, new WaveFormat(rate, 16, 2)) { ResamplerQuality = 60 };
        var len = Length(i, o);
        var cut = new Cut(res, (long)(len.TotalSeconds * rate) * 4, progress, ct);
        switch (o.Ext)
        {
            case ".wav":
                WaveFileWriter.CreateWaveFile(dst, cut);
                if (new FileInfo(dst).Length < 100) throw new InvalidOperationException("noaudio"); // celiņš ir, bet tukšs
                break;
            case ".mp3": MediaFoundationEncoder.EncodeToMp3(cut, dst, AudioRate(o)); break;
            case ".m4a": MediaFoundationEncoder.EncodeToAac(cut, dst, AudioRate(o)); break;
        }
    }

    /// <summary>FLAC: vispirms WAV pagaidu mapē, tad Windows FLAC kodētājs</summary>
    static async Task FlacAsync(Info i, Options o, string dst, IProgress<double>? progress, CancellationToken ct)
    {
        var wav = Path.Combine(Path.GetTempPath(), "brauzer-" + Guid.NewGuid().ToString("N") + ".wav");
        try
        {
            await Task.Run(() => Audio(i, o with { Ext = ".wav" }, wav, new Half(progress, 0), ct), CancellationToken.None);
            var dir = await StorageFolder.GetFolderFromPathAsync(Path.GetDirectoryName(dst)!);
            var output = await dir.CreateFileAsync(Path.GetFileName(dst), CreationCollisionOption.ReplaceExisting);
            var r = await new MediaTranscoder().PrepareFileTranscodeAsync(await StorageFile.GetFileFromPathAsync(wav), output, MediaEncodingProfile.CreateFlac(AudioEncodingQuality.High));
            if (!r.CanTranscode) throw new InvalidOperationException("codec");
            await r.TranscodeAsync().AsTask(ct, new Half(progress, 50));
        }
        finally { try { File.Delete(wav); } catch { } }
    }

    sealed class Half(IProgress<double>? p, double from) : IProgress<double> { public void Report(double v) => p?.Report(from + v / 2); }

    internal static string Error(Exception e) => e switch
    {
        InvalidOperationException { Message: "noaudio" } or COMException { HResult: unchecked((int)0xC00D4A44) } => L.T("Failā nav skaņas"),
        InvalidOperationException { Message: "codec" } or COMException => L.T("Windows nav kodeka šim formātam"),
        InvalidOperationException { Message: "time" } => L.T("Pārbaudi sākuma un beigu laiku"),
        InvalidOperationException => e.Message,
        _ => L.T("Neizdevās"),
    };

    // ---------- logs ----------

    static readonly (string Name, string Ext)[] Outs = { ("MP4", ".mp4"), ("MP3", ".mp3"), ("M4A", ".m4a"), ("WAV", ".wav"), ("FLAC", ".flac") };

    public static void Open(MainWindow owner, IEnumerable<string> paths) => Open(owner, null, paths.ToList(), null, null);

    /// <param name="load">Fails no lapas: vispirms to iegūst (ar progresu), pēc tam rāda izvēles. Rezultāts – lejupielāžu mapē.</param>
    /// <param name="temp">Pagaidu mape, ko izdzēst pēc loga aizvēršanas</param>
    public static async void Open(MainWindow owner, Func<IProgress<double>, CancellationToken, Task<string>>? load, List<string>? paths, string? temp, Action<string>? done)
    {
        var (w, body) = FileTools.Card(owner, L.T("Konvertēt"), 560);
        var cts = new CancellationTokenSource(); var closed = false; Task? running = null;
        w.Closed += async (_, _) =>
        {
            closed = true; cts.Cancel();
            if (temp == null) return;
            if (running != null) try { await running; } catch { }
            for (var k = 0; k < 5; k++) { try { Directory.Delete(temp, true); break; } catch (DirectoryNotFoundException) { break; } catch { await Task.Delay(700); } }
        };
        ProgressBar Bar() { var b = new ProgressBar { Maximum = 100, Margin = new Thickness(0, 8, 0, 8) }; b.SetResourceReference(FrameworkElement.StyleProperty, "ThinProgress"); return b; }
        var state = UI.Text(L.T(load != null ? "Iegūst failu no lapas…" : "Nolasa failu…"), 12.5, "Dim", wrap: true, margin: new Thickness(0, 8, 0, 4));
        var bar = Bar(); bar.IsIndeterminate = true;
        body.Children.Add(state); body.Children.Add(bar);
        w.Show();

        var infos = new List<Info>(); var failed = new List<string>();
        async Task Prepare()
        {
            if (paths == null) paths = new List<string> { await load!(new Progress<double>(x => { bar.IsIndeterminate = x <= 0; bar.Value = x; }), cts.Token) };
            infos.Clear(); failed.Clear();
            foreach (var p in paths) try { infos.Add(await ProbeAsync(p)); } catch { failed.Add(p); }
        }
        while (true)
        {
            try { await (running = Prepare()); }
            catch (Exception ex)
            {
                if (closed) return;
                if (ex is not InvalidOperationException) App.Log(ex);
                bar.Visibility = Visibility.Collapsed; state.Text = "✗ " + Error(ex); state.SetResourceReference(TextBlock.ForegroundProperty, "Danger");
                return;
            }
            if (closed) return;
            if (infos.Count > 0) break;
            // neko nevar nolasīt: kurš kodeks trūkst + poga uz lejupielādi; pēc uzstādīšanas – vēlreiz
            bar.Visibility = Visibility.Collapsed;
            state.Text = "✗ " + string.Join(", ", failed.Select(Path.GetFileName)); state.SetResourceReference(TextBlock.ForegroundProperty, "Danger");
            var again = new TaskCompletionSource();
            var help = CodecHelp.Panel(owner, failed, () => again.TrySetResult());
            body.Children.Add(help);
            w.Closed += (_, _) => again.TrySetResult();
            await again.Task;
            if (closed) return;
            body.Children.Remove(help); bar.Visibility = Visibility.Visible;
            state.Text = L.T("Nolasa failu…"); state.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
        }
        body.Children.Remove(state); body.Children.Remove(bar);

        // ---- kas ir ----
        var rows = new Dictionary<Info, TextBlock>();
        var list = new StackPanel();
        foreach (var i in infos)
        {
            var n = UI.Text(Path.GetFileName(i.Path), 13, "Text", FontWeights.SemiBold, margin: new Thickness(0, 6, 0, 0)); n.TextTrimming = TextTrimming.CharacterEllipsis; n.ToolTip = Path.GetFileName(i.Path);
            var st = UI.Text(i.Text, 12, "Dim", wrap: true); rows[i] = st;
            list.Children.Add(n); list.Children.Add(st);
        }
        foreach (var f in failed) list.Children.Add(UI.Text("✗ " + Path.GetFileName(f), 12.5, "Danger", margin: new Thickness(0, 6, 0, 0)));
        if (failed.Count > 0) list.Children.Add(CodecHelp.Panel(owner, failed, null));
        body.Children.Add(new ScrollViewer { Content = list, MaxHeight = failed.Count > 0 ? 300 : 200, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 4, 0, 10) });

        // ---- izvēles ----
        var video = infos.Any(i => i.HasVideo); var one = infos.Count == 1 ? infos[0] : null;
        var outs = Outs.Where(x => (x.Ext != ".mp4" || video) && (x.Ext == ".mp4" || infos.Any(i => i.HasAudio))).ToArray();
        if (outs.Length == 0) outs = Outs[..1];
        int fmt = 0, quality = 1, height = 0; var mute = false;
        // jau MP4 / MP3 – piedāvā nākamo formātu
        if (one != null && outs.Length > 1 && Path.GetExtension(one.Path).Equals(outs[0].Ext, StringComparison.OrdinalIgnoreCase)) fmt = 1;
        var heights = new[] { 2160, 1440, 1080, 720, 480, 360 }.Where(x => x < infos.Max(i => i.H)).Prepend(0).ToArray();
        var from = UI.Input("", 80); var to = UI.Input("", 80);
        from.ToolTip = to.ToolTip = L.T("Piemēram, 1:30");
        var est = UI.Text("", 12.5, "Dim", margin: new Thickness(0, 8, 0, 8));
        Options? Opt()
        {
            if (one == null) return new Options(outs[fmt].Ext, quality, height, TimeSpan.Zero, TimeSpan.Zero, mute);
            return ParseTime(from.Text) is { } a && ParseTime(to.Text) is { } b && (b == TimeSpan.Zero || b > a) ? new Options(outs[fmt].Ext, quality, height, a, b, mute) : null;
        }
        Grid Line(string title, FrameworkElement c)
        {
            var g = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            var t = UI.Text(title, 12.5, "Dim"); t.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(t); Grid.SetColumn(c, 1); g.Children.Add(c);
            return g;
        }
        Grid qLine = null!, hLine = null!, mLine = null!;
        qLine = Line(L.T("Kvalitāte"), UI.Chips(new[] { L.T("Augsta"), L.T("Vidēja"), L.T("Mazs fails") }, 1, i => { quality = i; Sync(); }));
        var hc = UI.Combo(heights.Select(x => x == 0 ? L.T("Kā oriģinālam") : x + "p"), 0, i => { height = heights[i]; Sync(); }, 180); hc.HorizontalAlignment = HorizontalAlignment.Left;
        hLine = Line(L.T("Izmērs"), hc);
        mLine = Line(L.T("Bez skaņas"), UI.Switch(false, v => { mute = v; Sync(); })); ((FrameworkElement)mLine.Children[1]).HorizontalAlignment = HorizontalAlignment.Left;
        void Sync()
        {
            var e = outs[fmt].Ext;
            qLine.Visibility = e is ".wav" or ".flac" ? Visibility.Collapsed : Visibility.Visible;
            hLine.Visibility = e == ".mp4" && heights.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
            mLine.Visibility = e == ".mp4" && infos.Any(i => i.HasAudio) ? Visibility.Visible : Visibility.Collapsed;
            var o = Opt();
            var s = o == null ? 0 : infos.Sum(i => Estimate(i, o));
            est.Text = o == null ? L.T("Pārbaudi sākuma un beigu laiku") : s > 0 ? L.T("Aptuvenais izmērs: {0}", Fmt.Size(s)) : "";
        }
        body.Children.Add(Line(L.T("Formāts"), UI.Chips(outs.Select(x => x.Name).ToArray(), fmt, i => { fmt = i; Sync(); })));
        body.Children.Add(qLine); body.Children.Add(hLine);
        if (one != null)
        {
            var dash = UI.Text("–", 13, "Dim"); dash.VerticalAlignment = VerticalAlignment.Center;
            var all = UI.Text(one.Dur > TimeSpan.Zero ? L.T("no {0}; tukšs – viss", Time(one.Dur)) : "", 12, "Dim"); all.VerticalAlignment = VerticalAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(from, L.T("Sākums")); System.Windows.Automation.AutomationProperties.SetName(to, L.T("Beigas"));
            body.Children.Add(Line(L.T("Izgriezt"), UI.HStack(8, from, dash, to, all)));
            from.TextChanged += (_, _) => Sync(); to.TextChanged += (_, _) => Sync();
        }
        body.Children.Add(mLine); body.Children.Add(est);
        var run = Bar(); run.Visibility = Visibility.Collapsed; body.Children.Add(run);
        string? last = null; CancellationTokenSource? job = null;
        var go = UI.Button(L.T("Konvertēt"), () => { }, "AccentBtn");
        var stop = UI.Button(L.T("Atcelt"), () => job?.Cancel()); stop.Visibility = Visibility.Collapsed;
        var play = UI.Button(L.T("Atvērt"), () => { if (last != null) try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(last) { UseShellExecute = true }); } catch { } });
        var show = UI.Button(L.T("Rādīt mapē"), () => { if (last != null) try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + last + "\""); } catch { } });
        play.Visibility = show.Visibility = Visibility.Collapsed;
        body.Children.Add(UI.HStack(8, go, stop, play, show));
        Sync();

        var helped = new HashSet<Info>();
        async Task Work(Options o)
        {
            foreach (var i in infos)
            {
                if (job!.IsCancellationRequested) break;
                var st = rows[i]; st.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); st.Text = i.Text; run.Value = 0;
                try
                {
                    var dst = await FileAsync(i, o, temp != null ? App.S.Downloads : Path.GetDirectoryName(i.Path)!, new Progress<double>(x => run.Value = x), job.Token);
                    var size = new FileInfo(dst).Length;
                    st.Text = $"✓ {Path.GetFileName(dst)} · {Fmt.Size(i.Size)} → {Fmt.Size(size)}"; st.SetResourceReference(TextBlock.ForegroundProperty, "Text");
                    last = dst; done?.Invoke(dst);
                }
                catch (Exception) when (job.IsCancellationRequested) { st.Text = L.T("Atcelts"); }
                catch (Exception ex)
                {
                    if (ex is not InvalidOperationException) App.Log(ex);
                    st.Text = "✗ " + Error(ex); st.SetResourceReference(TextBlock.ForegroundProperty, "Danger");
                    if (ex is InvalidOperationException { Message: "codec" } && helped.Add(i)) list.Children.Insert(list.Children.IndexOf(st) + 1, CodecHelp.Panel(owner, new[] { i.Path }, null));
                }
            }
        }
        go.Click += async (_, _) =>
        {
            if (job != null || Opt() is not { } o) return;
            job = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
            go.IsEnabled = false; stop.Visibility = run.Visibility = Visibility.Visible;
            await (running = Work(o));
            job = null; go.IsEnabled = true; stop.Visibility = run.Visibility = Visibility.Collapsed;
            play.Visibility = show.Visibility = last != null ? Visibility.Visible : Visibility.Collapsed;
        };
    }
}
