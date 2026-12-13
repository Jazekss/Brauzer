using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Brauzer;

/// <summary>Brauzer iekšējās lapas (brauzer://settings, brauzer://tasks) – WPF lapas cilnes vietā, nevis atsevišķi logi.</summary>
public static class InternalPages
{
    public static bool IsInternal(string url) => url.StartsWith("brauzer://", StringComparison.OrdinalIgnoreCase);

    public static void Show(MainWindow w, BrowserTab t, string url)
    {
        url = url.TrimEnd('/').ToLowerInvariant();
        if (url == "brauzer://tasks")
        {
            if (t.Page is not TaskManagerPage) { (t.Page as IDisposable)?.Dispose(); t.Page = new TaskManagerPage(w); }
            t.Title = L.T("Uzdevumu pārvaldnieks");
            t.Glyph = "";
        }
        else
        {
            var section = url.StartsWith("brauzer://settings/") ? url["brauzer://settings/".Length..] : "";
            if (t.Page is SettingsPage sp) sp.Show(section);
            else { (t.Page as IDisposable)?.Dispose(); t.Page = new SettingsPage(w, section); }
            var p = (SettingsPage)t.Page!;
            t.Title = p.CurrentTitle;
            t.Glyph = p.CurrentGlyph;
            url = "brauzer://settings" + (p.Top == "settings" ? "" : "/" + p.Top);
        }
        t.InternalUrl = url;
        t.Frame.Child = t.Page;
    }
}

/// <summary>Uzdevumu pārvaldnieks: katras cilnes un Brauzer procesu CPU un RAM, iespēja iemidzināt vai aizvērt.</summary>
public class TaskManagerPage : Grid, IDisposable
{
    public static int Open;
    readonly MainWindow win;
    readonly ItemsControl list = new();
    readonly TextBlock total;

    public TaskManagerPage(MainWindow w)
    {
        win = w;
        Open++;
        SetResourceReference(BackgroundProperty, "Bg");
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());
        var head = new DockPanel { Margin = new Thickness(40, 28, 40, 6), MaxWidth = 1000 };
        total = UI.Text("", 13, "Dim");
        total.VerticalAlignment = VerticalAlignment.Bottom;
        DockPanel.SetDock(total, Dock.Right);
        head.Children.Add(total);
        head.Children.Add(UI.Text(L.T("Uzdevumu pārvaldnieks"), 26, "Text", FontWeights.SemiBold));
        Children.Add(head);
        var hint = UI.Text(L.T("Katras cilnes un Brauzer daļu procesora un atmiņas noslodze. Atjaunojas ik pēc 2 sekundēm."), 12.5, "Dim", wrap: true, margin: new Thickness(40, 0, 40, 14));
        hint.MaxWidth = 1000;
        SetRow(hint, 1); Children.Add(hint);

        var card = new Border { Margin = new Thickness(40, 0, 40, 30), MaxWidth = 1000, VerticalAlignment = VerticalAlignment.Top };
        card.SetResourceReference(StyleProperty, "Card");
        var inner = new DockPanel();
        inner.Children.Add(HeaderRow());
        DockPanel.SetDock(inner.Children[0], Dock.Top);
        var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list };
        inner.Children.Add(sv);
        card.Child = inner;
        SetRow(card, 2); Children.Add(card);

        PerfMonitor.Sampled += Refresh;
        PerfMonitor.Use();
        _ = PerfMonitor.SampleAsync();
    }

    static Grid Cols()
    {
        var g = new Grid { Margin = new Thickness(14, 8, 14, 8), Background = Brushes.Transparent };
        foreach (var w in new[] { new GridLength(1, GridUnitType.Star), new GridLength(150), new GridLength(80), new GridLength(100), new GridLength(70), new GridLength(80) })
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        return g;
    }

    static UIElement HeaderRow()
    {
        var g = Cols();
        string[] h = { L.T("Uzdevums"), L.T("Veids"), "CPU", L.T("Atmiņa"), "PID", "" };
        for (int i = 0; i < h.Length; i++)
        {
            var t = UI.Text(h[i], 12, "Dim", FontWeights.SemiBold);
            if (i is 2 or 3 or 4) t.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(t, i); g.Children.Add(t);
        }
        return g;
    }

    void Refresh()
    {
        var rows = new List<UIElement>();
        var used = new HashSet<int>();
        foreach (var w in App.Windows)
            foreach (var t in w.Tabs)
            {
                if (t.IsInternal) continue;
                var s = PerfMonitor.ForTab(t);
                if (s != null) used.Add(s.Pid);
                var kind = t.Sleeping ? L.T("Iemidzināta cilne") : t.Incognito ? L.T("Inkognito cilne") : L.T("Cilne");
                rows.Add(Row(t.Icon, t.Title, kind, s, w, t));
            }
        foreach (var s in PerfMonitor.Samples.Where(s => !used.Contains(s.Pid)).OrderByDescending(s => s.Mem))
        {
            var (name, kind) = s.Kind switch
            {
                "app" => ("Brauzer", L.T("Lietotne")),
                "Browser" => (L.T("Pārlūka pamatprocess"), "WebView2"),
                "Gpu" => (L.T("Grafikas process"), "GPU"),
                "Renderer" => (s.Urls.FirstOrDefault() is { Length: > 0 } u && !u.StartsWith("about") ? Short(u) : L.T("Lapas apakšrāmji / paplašinājumi"), L.T("Renderētājs")),
                "Utility" => (L.T("Palīgprocess (tīkls, audio u.c.)"), L.T("Palīgprocess")),
                _ => (s.Kind, L.T("Cits")),
            };
            rows.Add(Row(null, name, kind, s, null, null));
        }
        list.ItemsSource = rows;
        total.Text = L.T("Kopā: CPU {0} % · RAM {1}", PerfMonitor.TotalCpu.ToString("0"), Fmt.Size(PerfMonitor.TotalMem));
    }

    static string Short(string u) => Uri.TryCreate(u, UriKind.Absolute, out var x) ? x.Host : u;

    UIElement Row(ImageSource? icon, string name, string kind, ProcSample? s, MainWindow? w, BrowserTab? t)
    {
        var g = Cols();
        g.MinHeight = 22;
        var n = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (icon != null) n.Children.Add(new Image { Source = icon, Width = 16, Height = 16, Margin = new Thickness(0, 0, 10, 0) });
        else { var i = UI.Icon(t == null ? "" : "", 14, "Dim"); i.Margin = new Thickness(0, 0, 10, 0); i.Width = 16; n.Children.Add(i); }
        n.Children.Add(UI.Text(name, 13));
        g.Children.Add(n);
        void Cell(string text, int col, string brush = "Text")
        {
            var c = UI.Text(text, 13, brush);
            c.VerticalAlignment = VerticalAlignment.Center;
            if (col is 2 or 3 or 4) c.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(c, col); g.Children.Add(c);
        }
        Cell(kind, 1, "Dim");
        Cell(s == null ? "—" : s.Cpu.ToString("0.0") + " %", 2, s?.Cpu > 50 ? "Danger" : "Text");
        Cell(s == null ? "—" : Fmt.Size(s.Mem), 3, s?.Mem > 1_000_000_000 ? "Danger" : "Text");
        Cell(s == null ? "" : s.Pid.ToString(), 4, "Dim");
        if (w != null && t != null)
        {
            var acts = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, -6, 0, -6) };
            if (!t.Sleeping && !t.Active) acts.Children.Add(UI.IconButton("", () => { w.SleepTab(t); }, L.T("Iemidzināt"), 13));
            acts.Children.Add(UI.IconButton("", () => w.CloseTab(t), L.T("Aizvērt cilni"), 10));
            Grid.SetColumn(acts, 5); g.Children.Add(acts);
            g.Cursor = System.Windows.Input.Cursors.Hand;
            g.MouseLeftButtonUp += (_, e) => { if (Downloads.FindParent<Button>(e.OriginalSource as DependencyObject) == null) { w.Activate(); w.Activate(t); } };
        }
        g.MouseEnter += (_, _) => g.SetResourceReference(Panel.BackgroundProperty, "Hover");
        g.MouseLeave += (_, _) => g.Background = Brushes.Transparent;
        g.Margin = new Thickness(4, 0, 4, 0);
        var b = new Border { Child = g, CornerRadius = new CornerRadius(6) };
        return b;
    }

    public void Dispose()
    {
        PerfMonitor.Sampled -= Refresh;
        PerfMonitor.Release();
        Open = Math.Max(0, Open - 1);
    }
}
