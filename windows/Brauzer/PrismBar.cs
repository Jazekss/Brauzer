using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Brauzer;

/// <summary>Dalītās lejupielādes josla: katrs savienojums pilda savu faila vietu savā krāsā, beigās viss saplūst akcenta krāsā</summary>
public sealed class PrismBar : FrameworkElement
{
    static readonly Brush[] Hues = new[] { "#FF5D6C", "#4A9BFF", "#F7C531", "#58C96B", "#C56BF0", "#FF9142", "#2FC4C0", "#7A78FF" }
        .Select(c => { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)); b.Freeze(); return (Brush)b; }).ToArray();
    static readonly Brush Tip = Frozen(Color.FromArgb(0xB0, 255, 255, 255));
    static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    static DependencyProperty Reg<T>(string n, T def, PropertyChangedCallback? cb = null) =>
        DependencyProperty.Register(n, typeof(T), typeof(PrismBar), new FrameworkPropertyMetadata(def, FrameworkPropertyMetadataOptions.AffectsRender, cb));

    public static readonly DependencyProperty SourceProperty = Reg<SplitDownload?>(nameof(Source), null);
    /// <summary>Mainās līdz ar saņemtajiem datiem – pārzīmē joslu</summary>
    public static readonly DependencyProperty ProgressProperty = Reg(nameof(Progress), 0.0);
    public static readonly DependencyProperty MergingProperty = Reg(nameof(Merging), false, (d, e) => ((PrismBar)d).OnMerging((bool)e.NewValue));
    public static readonly DependencyProperty MergeProperty = Reg(nameof(Merge), 0.0);
    public static readonly DependencyProperty TrackProperty = Reg<Brush?>(nameof(Track), null);
    public static readonly DependencyProperty FillProperty = Reg<Brush?>(nameof(Fill), null);

    public SplitDownload? Source { get => (SplitDownload?)GetValue(SourceProperty); set => SetValue(SourceProperty, value); }
    public double Progress { get => (double)GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }
    public bool Merging { get => (bool)GetValue(MergingProperty); set => SetValue(MergingProperty, value); }
    public double Merge { get => (double)GetValue(MergeProperty); set => SetValue(MergeProperty, value); }
    public Brush? Track { get => (Brush?)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }

    void OnMerging(bool on)
    {
        BeginAnimation(MergeProperty, null);
        if (!on) return;
        if (!SystemParameters.ClientAreaAnimation) { Merge = 1; return; }
        BeginAnimation(MergeProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(450)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    protected override void OnRender(DrawingContext g)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        g.PushClip(new RectangleGeometry(new Rect(0, 0, w, h), h / 2, h / 2));
        g.DrawRectangle(Track, null, new Rect(0, 0, w, h));
        if (Source is { State.Total: > 0 } s)
        {
            var k = w / s.State.Total;
            foreach (var (start, pos, _, color, busy) in s.Snapshot())
            {
                if (pos <= start) continue;
                g.DrawRectangle(Hues[color % Hues.Length], null, new Rect(start * k, 0, Math.Max(1, (pos - start) * k), h));
                if (busy) g.DrawRectangle(Tip, null, new Rect(Math.Max(0, pos * k - 2), 0, 2, h));
            }
        }
        if (Merge > 0) { g.PushOpacity(Merge); g.DrawRectangle(Fill, null, new Rect(0, 0, w, h)); g.Pop(); }
        g.Pop();
    }
}
