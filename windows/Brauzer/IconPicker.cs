using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Brauzer;

/// <summary>Mapes ikonas izvēle: paša SVG faili un meklēšana simpleicons.org</summary>
public static class IconPicker
{
    /// <summary>Atgriež "svg:&lt;id&gt;" vai null (atcelts)</summary>
    public static string? Show(Window owner, string current, string? title = null)
    {
        var w = new Window
        {
            Title = title ?? L.T("Mapes ikona"), Width = 560, Height = 600, Owner = owner, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, WindowStyle = WindowStyle.None,
            AllowsTransparency = true, Background = Brushes.Transparent, FontFamily = owner.FontFamily, FontSize = 13,
        };
        var card = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Margin = new Thickness(12), Padding = new Thickness(20, 16, 20, 16),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.35 } };
        card.SetResourceReference(Border.BackgroundProperty, "Popup");
        card.SetResourceReference(Border.BorderBrushProperty, "Divider");
        var root = new DockPanel();
        string? result = null;
        var text = (Brush)Application.Current.FindResource("Text");

        var mineTitle = UI.Text(L.T("Manas ikonas"), 12, "Dim", FontWeights.SemiBold, margin: new Thickness(0, 14, 0, 4));
        var mine = new WrapPanel();
        Action FillMine = () => { };
        var head = new StackPanel();
        head.Children.Add(UI.Text(title ?? L.T("Mapes ikona"), 15, "Text", FontWeights.SemiBold, margin: new Thickness(0, 0, 0, 10)));
        var status = UI.Text("", 12, "Dim", wrap: true, margin: new Thickness(0, 6, 0, 0));
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);

        var bottom = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        bottom.Children.Add(UI.Text(L.T("Simple Icons – zīmolu ikonas (CC0), simpleicons.org. Logo ir to īpašnieku preču zīmes."), 11.5, "Dim", wrap: true, margin: new Thickness(0, 0, 0, 10)));
        var btns = UI.HStack(8,
            UI.Button(L.T("Ielādēt SVG failu…"), () =>
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "SVG (*.svg)|*.svg", Multiselect = true };
                if (dlg.ShowDialog(w) != true) return;
                string? last = null;
                foreach (var f in dlg.FileNames)
                {
                    string? g = null;
                    try { g = BmIcons.Import(File.ReadAllText(f), Path.GetFileNameWithoutExtension(f)); } catch { }
                    if (g == null) status.Text = L.T("Neizdevās nolasīt {0}", Path.GetFileName(f)); else last = g;
                }
                if (last != null && dlg.FileNames.Length == 1) { result = last; w.Close(); } else FillMine();
            }, glyph: ""),
            UI.Button(L.T("Atcelt"), () => w.Close()));
        btns.HorizontalAlignment = HorizontalAlignment.Right;
        bottom.Children.Add(btns);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);

        var body = new StackPanel();
        var (searchBox, input) = UI.Search(L.T("Meklēt simpleicons.org (piem., gmail, github)"), _ => { }, double.NaN);
        body.Children.Add(searchBox);
        body.Children.Add(status);
        var results = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        body.Children.Add(results);
        body.Children.Add(mineTitle);
        body.Children.Add(mine);
        var scroll = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        root.Children.Add(scroll);

        Button Tile(ImageSource? src, string tip, Action click)
        {
            var b = new Button { Width = 44, Height = 44, Margin = new Thickness(2), ToolTip = tip, Cursor = Cursors.Hand,
                Content = new Image { Source = src, Width = 22, Height = 22, Stretch = Stretch.Uniform } };
            b.SetResourceReference(FrameworkElement.StyleProperty, "IconBtn");
            b.Click += (_, _) => click();
            return b;
        }

        FillMine = () =>
        {
            mine.Children.Clear();
            var list = BmIcons.Mine();
            mineTitle.Visibility = list.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var g in list)
            {
                var gg = g;
                var t = Tile(BmIcons.Source(g[BmIcons.Prefix.Length..], text), g[BmIcons.Prefix.Length..], () => { result = gg; w.Close(); });
                if (g == current) t.SetResourceReference(Control.BackgroundProperty, "Selected");
                var cm = new ContextMenu();
                MainWindow.MI(cm, L.T("Dzēst"), "", () => { BmIcons.Delete(gg); FillMine(); }, gg != current);
                t.ContextMenu = cm;
                mine.Children.Add(t);
            }
        };
        FillMine();

        var debounce = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        int gen = 0;
        debounce.Tick += async (_, _) =>
        {
            debounce.Stop();
            var q = input.Text.Trim();
            var my = ++gen;
            results.Children.Clear();
            if (q.Length == 0) { status.Text = ""; return; }
            status.Text = L.T("Meklē…");
            List<BmIcons.SiIcon> found;
            try { found = await BmIcons.SearchAsync(q); }
            catch (Exception ex) { if (my == gen) status.Text = L.T("Neizdevās: {0}", ex.Message); return; }
            if (my != gen) return;
            status.Text = found.Count == 0 ? L.T("Nekas nav atrasts") : L.T("Atrastas: {0} – klikšķini, lai izvēlētos", found.Count);
            foreach (var i in found)
            {
                var ii = i;
                var tile = Tile(null, i.Title, async () =>
                {
                    var svg = await BmIcons.SiSvgAsync(ii.Slug);
                    var g = svg == null ? null : BmIcons.Import(svg, "si-" + ii.Slug);
                    if (g == null) { status.Text = L.T("Neizdevās ielādēt {0}", ii.Title); return; }
                    result = g; w.Close();
                });
                results.Children.Add(tile);
                _ = Task.Run(async () =>
                {
                    var svg = await BmIcons.SiSvgAsync(ii.Slug);
                    if (svg == null) return;
                    await w.Dispatcher.InvokeAsync(() => { if (my == gen) ((Image)tile.Content).Source = BmIcons.Preview(svg, text); });
                });
            }
        };
        input.TextChanged += (_, _) => { debounce.Stop(); debounce.Start(); };
        input.KeyDown += (_, e) => { if (e.Key == Key.Escape) w.Close(); };

        card.Child = root;
        card.MouseLeftButtonDown += (_, e) => { if (e.OriginalSource == card) w.DragMove(); };
        w.Content = card;
        w.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) w.Close(); };
        w.Loaded += (_, _) => input.Focus();
        w.ShowDialog();
        return result;
    }
}
