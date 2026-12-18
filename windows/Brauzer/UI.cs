using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Brauzer;

/// <summary>Īsi palīgi kodā veidotām lapām (iestatījumi, uzdevumu pārvaldnieks, ceļvedis) – visur vienāds izskats.</summary>
public static class UI
{
    public static TextBlock Text(string s, double size = 13, string brush = "Text", FontWeight? weight = null, bool wrap = false, Thickness? margin = null)
    {
        var t = new TextBlock { Text = s, FontSize = size, FontWeight = weight ?? FontWeights.Normal, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis };
        if (margin != null) t.Margin = margin.Value;
        t.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return t;
    }

    public static TextBlock Icon(string glyph, double size = 16, string brush = "Text")
    {
        var t = new TextBlock { Text = glyph, FontSize = size, VerticalAlignment = VerticalAlignment.Center };
        t.SetResourceReference(TextBlock.FontFamilyProperty, "Icons");
        t.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return t;
    }

    public static Button Button(string text, Action click, string style = "Btn", string? glyph = null)
    {
        object content = text;
        if (glyph != null)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var i = Icon(glyph, 13); i.Margin = new Thickness(0, 0, 8, 0); i.Foreground = null;
            i.SetResourceReference(TextBlock.ForegroundProperty, style == "AccentBtn" ? "AccentFg" : style == "LinkBtn" ? "Accent" : "Text");
            sp.Children.Add(i);
            sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            content = sp;
        }
        var b = new Button { Content = content };
        System.Windows.Automation.AutomationProperties.SetName(b, text);
        b.SetResourceReference(FrameworkElement.StyleProperty, style);
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>«Turi, lai dzēstu»: darbība notiek tikai, ja pogu notur ~0,7 s (poga pildās sarkana); īss klikšķis parāda padomu.
    /// Aizstāj apstiprinājuma logus dzēšanas pogām.</summary>
    public static Button Hold(Button b, Action act, int ms = 700)
    {
        var hint = L.T("Turi, lai dzēstu");
        b.ToolTip = b.ToolTip is string t0 && t0.Length > 0 ? t0 + " · " + hint : hint;
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(15) };
        DateTime start = default; bool fired = false; HoldAdorner? ad = null;
        void Stop()
        {
            timer.Stop(); start = default;
            if (ad != null) { System.Windows.Documents.AdornerLayer.GetAdornerLayer(b)?.Remove(ad); ad = null; }
        }
        void Start()
        {
            if (start != default || !b.IsEnabled) return;
            fired = false; start = DateTime.UtcNow; timer.Start();
            if (System.Windows.Documents.AdornerLayer.GetAdornerLayer(b) is { } layer) layer.Add(ad = new HoldAdorner(b));
        }
        timer.Tick += (_, _) =>
        {
            var p = (DateTime.UtcNow - start).TotalMilliseconds / ms;
            if (p >= 1) { Stop(); fired = true; act(); return; }
            if (ad != null) { ad.Progress = p; ad.InvalidateVisual(); }
        };
        b.PreviewMouseLeftButtonDown += (_, _) => Start();
        b.PreviewMouseLeftButtonUp += (_, _) => Stop();
        b.MouseLeave += (_, _) => Stop();
        b.LostKeyboardFocus += (_, _) => Stop();
        b.PreviewKeyDown += (_, e) => { if ((e.Key is System.Windows.Input.Key.Space or System.Windows.Input.Key.Enter) && !e.IsRepeat) { e.Handled = true; Start(); } };
        b.PreviewKeyUp += (_, e) => { if (e.Key is System.Windows.Input.Key.Space or System.Windows.Input.Key.Enter) { e.Handled = true; Stop(); } };
        b.Click += (_, _) =>
        {
            if (fired) { fired = false; return; }
            if (b.ToolTip is ToolTip tt) { tt.IsOpen = true; return; }
            var tip = new ToolTip { Content = hint, PlacementTarget = b, IsOpen = true };
            var close = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.4) };
            close.Tick += (_, _) => { close.Stop(); tip.IsOpen = false; };
            close.Start();
        };
        return b;
    }
    /// <summary>Sarkans aizpildījums pāri pogai, kamēr to tur (pogas veidne virs peles pati maina fonu, tāpēc atsevišķā slānī)</summary>
    sealed class HoldAdorner : System.Windows.Documents.Adorner
    {
        public double Progress;
        static readonly Brush Fill = Frozen(new SolidColorBrush(Color.FromArgb(140, 232, 72, 85)));
        static Brush Frozen(Brush b) { b.Freeze(); return b; }
        public HoldAdorner(UIElement e) : base(e) { IsHitTestVisible = false; }
        protected override void OnRender(DrawingContext dc)
        {
            var sz = AdornedElement.RenderSize;
            dc.PushClip(new RectangleGeometry(new Rect(sz), 6, 6));
            dc.DrawRectangle(Fill, null, new Rect(0, 0, sz.Width * Math.Clamp(Progress, 0, 1), sz.Height));
            dc.Pop();
        }
    }
    public static Button HoldButton(string text, Action act, string? glyph = null, string style = "Btn") => Hold(Button(text, () => { }, style, glyph), act);
    public static Button HoldIconButton(string glyph, Action act, string tip = "", double size = 14) => Hold(IconButton(glyph, () => { }, tip, size), act);

    public static Button IconButton(string glyph, Action click, string tip = "", double size = 14)
    {
        var b = new Button { Content = glyph, FontSize = size, ToolTip = tip.Length > 0 ? tip : null };
        b.SetResourceReference(FrameworkElement.StyleProperty, "IconBtn");
        System.Windows.Automation.AutomationProperties.SetName(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

    public static CheckBox Switch(bool on, Action<bool> changed)
    {
        var c = new CheckBox { IsChecked = on };
        c.SetResourceReference(FrameworkElement.StyleProperty, "Switch");
        c.Click += (_, _) => changed(c.IsChecked == true);
        return c;
    }

    public static ComboBox Combo(IEnumerable<string> items, int selected, Action<int> changed, double width = 240)
    {
        var c = new ComboBox { ItemsSource = items.ToList(), SelectedIndex = selected, Width = width };
        c.SelectionChanged += (_, _) => { if (c.SelectedIndex >= 0) changed(c.SelectedIndex); };
        return c;
    }

    public static TextBox Input(string text = "", double width = double.NaN)
    {
        var t = new TextBox { Text = text, Width = width };
        t.SetResourceReference(FrameworkElement.StyleProperty, "InputBox");
        return t;
    }

    /// <summary>Meklēšanas lauks ar ikonu un tekstu, kad tukšs</summary>
    public static (Border Box, TextBox Input) Search(string hint, Action<string> changed, double width = double.NaN)
    {
        var tb = new TextBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), VerticalContentAlignment = VerticalAlignment.Center, FontSize = 13 };
        tb.SetResourceReference(Control.ForegroundProperty, "Text");
        tb.SetResourceReference(TextBox.CaretBrushProperty, "Text");
        tb.SetResourceReference(TextBox.SelectionBrushProperty, "Accent");
        var h = Text(hint, 13, "Dim"); h.IsHitTestVisible = false; h.VerticalAlignment = VerticalAlignment.Center; h.Margin = new Thickness(2, 0, 0, 0);
        tb.TextChanged += (_, _) => { h.Visibility = tb.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; changed(tb.Text.Trim()); };
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        var ic = Icon("", 13, "Dim"); ic.Margin = new Thickness(0, 0, 10, 0);
        g.Children.Add(ic);
        var inner = new Grid(); inner.Children.Add(tb); inner.Children.Add(h);
        Grid.SetColumn(inner, 1); g.Children.Add(inner);
        var b = new Border { Child = g, CornerRadius = new CornerRadius(8), Height = 36, Padding = new Thickness(12, 0, 12, 0), BorderThickness = new Thickness(1), Width = width };
        b.SetResourceReference(Border.BackgroundProperty, "Field");
        b.SetResourceReference(Border.BorderBrushProperty, "Divider");
        return (b, tb);
    }

    /// <summary>Iestatījuma rinda: virsraksts + paskaidrojums kreisajā pusē, vadīkla labajā</summary>
    public static Grid Row(string title, string desc, UIElement? control, string? glyph = null)
    {
        var g = new Grid { Margin = new Thickness(14, 10, 14, 10), Background = Brushes.Transparent };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (glyph != null)
        {
            var ic = Icon(glyph, 16, "Dim"); ic.Margin = new Thickness(2, 0, 14, 0); ic.Width = 20;
            g.Children.Add(ic);
        }
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        sp.Children.Add(Text(title, 13.5, "Text", FontWeights.SemiBold));
        if (desc.Length > 0) sp.Children.Add(Text(desc, 12, "Dim", wrap: true, margin: new Thickness(0, 2, 0, 0)));
        Grid.SetColumn(sp, 1); g.Children.Add(sp);
        if (control is FrameworkElement fe)
        {
            fe.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(fe, 2); g.Children.Add(fe);
        }
        return g;
    }

    /// <summary>Karte ar rindām, starp tām plānas līnijas</summary>
    public static Border Card(params UIElement[] rows)
    {
        var sp = new StackPanel();
        for (int i = 0; i < rows.Length; i++)
        {
            if (i > 0)
            {
                var line = new Border { Height = 1, Margin = new Thickness(14, 0, 14, 0) };
                line.SetResourceReference(Border.BackgroundProperty, "Divider");
                sp.Children.Add(line);
            }
            sp.Children.Add(rows[i]);
        }
        var b = new Border { Child = sp };
        b.SetResourceReference(FrameworkElement.StyleProperty, "Card");
        return b;
    }

    public static StackPanel HStack(double gap, params UIElement[] items)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < items.Length; i++)
        {
            if (i > 0 && items[i] is FrameworkElement fe) fe.Margin = new Thickness(gap, fe.Margin.Top, fe.Margin.Right, fe.Margin.Bottom);
            sp.Children.Add(items[i]);
        }
        return sp;
    }

    /// <summary>Izvēles "čipi" (vienu no vairākiem)</summary>
    public static WrapPanel Chips(string[] items, int selected, Action<int> changed)
    {
        var w = new WrapPanel();
        var group = Guid.NewGuid().ToString();
        for (int i = 0; i < items.Length; i++)
        {
            var k = i;
            var r = new RadioButton { Content = items[i], GroupName = group, IsChecked = i == selected };
            r.SetResourceReference(FrameworkElement.StyleProperty, "Chip");
            r.Checked += (_, _) => changed(k);
            w.Children.Add(r);
        }
        return w;
    }
}

/// <summary>Cilnes nosaukuma izgaisums pikseļos no labās malas (nevis % no teksta, kas pārplūst): parametrs "sākums,beigas" – cik px no labās malas sāk izgaist un kur jau neredzams.</summary>
/// <summary>Cilnes fona krāsa → gradients no caurspīdīga uz šo krāsu (fons zem X, kas aizsedz teksta galu)</summary>
public sealed class FadeBgConverter : System.Windows.Data.IValueConverter
{
    public object Convert(object value, System.Type t, object p, System.Globalization.CultureInfo c)
    {
        var col = value is SolidColorBrush s && s.Color.A > 0 ? s.Color
            : (Application.Current.TryFindResource("Hover") as SolidColorBrush)?.Color ?? Colors.Gray;
        var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0, col.R, col.G, col.B), 0));
        b.GradientStops.Add(new GradientStop(col, 0.5));
        b.GradientStops.Add(new GradientStop(col, 1));
        b.Freeze();
        return b;
    }
    public object ConvertBack(object v, System.Type t, object p, System.Globalization.CultureInfo c) => throw new System.NotSupportedException();
}

public sealed class FadeRightConverter : System.Windows.Data.IValueConverter
{
    public object Convert(object value, System.Type t, object p, System.Globalization.CultureInfo c)
    {
        var w = value is double d && d > 0 ? d : 0;
        var a = (p as string ?? "18,0").Split(',');
        double from = double.Parse(a[0], System.Globalization.CultureInfo.InvariantCulture), to = double.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture);
        if (w <= from) return Brushes.Black;
        var b = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0), EndPoint = new Point(w, 0) };
        b.GradientStops.Add(new GradientStop(Colors.Black, (w - from) / w));
        b.GradientStops.Add(new GradientStop(Colors.Transparent, System.Math.Max(0, w - to) / w));
        b.Freeze();
        return b;
    }
    public object ConvertBack(object v, System.Type t, object p, System.Globalization.CultureInfo c) => throw new System.NotSupportedException();
}
