using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shell;

namespace Brauzer;

/// <summary>Rinda uzdevumu pārvaldniekā</summary>
public class TaskRow
{
    public ImageSource? Icon { get; init; }
    public string Glyph { get; init; } = "";
    public string Name { get; init; } = "";
    public string Kind { get; init; } = "";
    public string Cpu { get; init; } = "";
    public string Mem { get; init; } = "";
    public string Pid { get; init; } = "";
    public bool Hot { get; init; }
    public object Key { get; init; } = "";
    public MainWindow? Window { get; init; }
    public BrowserTab? Tab { get; init; }
}

/// <summary>Kompakts uzdevumu pārvaldnieks atsevišķā logā (kolonnu platumu var mainīt, velkot virsrakstu malas).</summary>
public class TaskManagerWindow : Window
{
    static TaskManagerWindow? instance;
    public static bool IsOpen => instance != null;

    public static void ShowFor(MainWindow owner)
    {
        if (instance != null) { if (instance.WindowState == WindowState.Minimized) instance.WindowState = WindowState.Normal; instance.Activate(); return; }
        instance = new TaskManagerWindow();
        instance.Left = owner.Left + Math.Max(0, owner.ActualWidth - instance.Width - 40);
        instance.Top = owner.Top + 90;
        instance.Show();
    }

    readonly ObservableCollection<TaskRow> rows = new();
    readonly ListView list;
    readonly TextBlock total;
    readonly Button sleepBtn, endBtn;

    const string Styles = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style TargetType='GridViewColumnHeader'>
    <Setter Property='Foreground' Value='{DynamicResource Dim}'/>
    <Setter Property='FontSize' Value='11.5'/>
    <Setter Property='FontWeight' Value='SemiBold'/>
    <Setter Property='HorizontalContentAlignment' Value='Left'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='GridViewColumnHeader'>
          <Grid Background='Transparent'>
            <Border BorderBrush='{DynamicResource Divider}' BorderThickness='0,0,0,1' Padding='8,6,8,6'>
              <ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'/>
            </Border>
            <Thumb x:Name='PART_HeaderGripper' HorizontalAlignment='Right' Width='8' Margin='0,0,-4,0' Cursor='SizeWE'>
              <Thumb.Template>
                <ControlTemplate TargetType='Thumb'>
                  <Border Background='Transparent'><Border Width='1' Margin='0,6' Background='{DynamicResource Divider}'/></Border>
                </ControlTemplate>
              </Thumb.Template>
            </Thumb>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType='ListViewItem'>
    <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ListViewItem'>
          <Border x:Name='b' Background='Transparent' CornerRadius='5' Padding='0,3'>
            <GridViewRowPresenter VerticalAlignment='Center'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource Hover}'/></Trigger>
            <Trigger Property='IsSelected' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource Selected}'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <DataTemplate x:Key='NameCell'>
    <StackPanel Orientation='Horizontal'>
      <Grid Width='16' Height='16' Margin='0,0,8,0'>
        <TextBlock Text='{Binding Glyph}' FontFamily='Segoe Fluent Icons, Segoe MDL2 Assets' FontSize='13' Foreground='{DynamicResource Dim}' HorizontalAlignment='Center' VerticalAlignment='Center'/>
        <Image Source='{Binding Icon}' Width='16' Height='16'/>
      </Grid>
      <TextBlock Text='{Binding Name}' TextTrimming='CharacterEllipsis' VerticalAlignment='Center'/>
    </StackPanel>
  </DataTemplate>
  <DataTemplate x:Key='CpuCell'><TextBlock x:Name='t' Text='{Binding Cpu}' HorizontalAlignment='Right'/>
    <DataTemplate.Triggers><DataTrigger Binding='{Binding Hot}' Value='True'><Setter TargetName='t' Property='Foreground' Value='{DynamicResource Danger}'/></DataTrigger></DataTemplate.Triggers></DataTemplate>
  <DataTemplate x:Key='MemCell'><TextBlock x:Name='t' Text='{Binding Mem}' HorizontalAlignment='Right'/>
    <DataTemplate.Triggers><DataTrigger Binding='{Binding Hot}' Value='True'><Setter TargetName='t' Property='Foreground' Value='{DynamicResource Danger}'/></DataTrigger></DataTemplate.Triggers></DataTemplate>
  <DataTemplate x:Key='PidCell'><TextBlock Text='{Binding Pid}' HorizontalAlignment='Right' Foreground='{DynamicResource Dim}'/></DataTemplate>
  <DataTemplate x:Key='KindCell'><TextBlock Text='{Binding Kind}' Foreground='{DynamicResource Dim}' TextTrimming='CharacterEllipsis'/></DataTemplate>
</ResourceDictionary>";

    TaskManagerWindow()
    {
        Title = L.T("Uzdevumu pārvaldnieks") + " – Brauzer";
        Width = 660; Height = 430; MinWidth = 420; MinHeight = 240;
        WindowStyle = WindowStyle.None;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 12.5;
        SetResourceReference(BackgroundProperty, "Bg");
        SetResourceReference(ForegroundProperty, "Text");
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 38, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false });
        Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(Styles));

        var root = new DockPanel();
        // Virsraksta josla
        var bar = new DockPanel { Height = 38 };
        bar.SetResourceReference(Panel.BackgroundProperty, "Bar");
        var close = new Button { Content = "", Height = 38 };
        close.SetResourceReference(StyleProperty, "CloseBtn");
        WindowChrome.SetIsHitTestVisibleInChrome(close, true);
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        bar.Children.Add(close);
        var pin = new CheckBox { Content = L.T("Virspusē"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0), FontSize = 12 };
        pin.SetResourceReference(ForegroundProperty, "Dim");
        WindowChrome.SetIsHitTestVisibleInChrome(pin, true);
        pin.Click += (_, _) => Topmost = pin.IsChecked == true;
        DockPanel.SetDock(pin, Dock.Right);
        bar.Children.Add(pin);
        var ic = UI.Icon("", 14, "Accent"); ic.Margin = new Thickness(14, 0, 10, 0);
        bar.Children.Add(ic);
        bar.Children.Add(new TextBlock { Text = L.T("Uzdevumu pārvaldnieks"), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        DockPanel.SetDock(bar, Dock.Top);
        root.Children.Add(bar);

        // Apakšā: kopsumma un pogas
        var foot = new DockPanel { Margin = new Thickness(12, 6, 10, 10) };
        endBtn = UI.Button(L.T("Aizvērt cilni"), EndSelected);
        sleepBtn = UI.Button(L.T("Iemidzināt"), SleepSelected);
        sleepBtn.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(endBtn, Dock.Right); DockPanel.SetDock(sleepBtn, Dock.Right);
        foot.Children.Add(endBtn); foot.Children.Add(sleepBtn);
        total = UI.Text("", 12, "Dim"); total.VerticalAlignment = VerticalAlignment.Center;
        foot.Children.Add(total);
        DockPanel.SetDock(foot, Dock.Bottom);
        root.Children.Add(foot);

        var gv = new GridView { AllowsColumnReorder = true };
        GridViewColumn Col(string head, double w, string tpl)
        {
            var c = new GridViewColumn { Header = head, Width = w, CellTemplate = (DataTemplate)Resources[tpl] };
            gv.Columns.Add(c); return c;
        }
        Col(L.T("Uzdevums"), 250, "NameCell");
        Col(L.T("Veids"), 110, "KindCell");
        Col("CPU", 62, "CpuCell");
        Col(L.T("Atmiņa"), 82, "MemCell");
        Col("PID", 64, "PidCell");
        list = new ListView { View = gv, ItemsSource = rows, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Margin = new Thickness(8, 4, 8, 0) };
        list.SetResourceReference(ForegroundProperty, "Text");
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Auto);
        list.SelectionChanged += (_, _) => UpdateButtons();
        list.MouseDoubleClick += (_, _) => { if (list.SelectedItem is TaskRow { Window: { } w, Tab: { } t }) { w.Activate(); w.Activate(t); } };
        list.KeyDown += (_, e) => { if (e.Key == Key.Delete) EndSelected(); };
        root.Children.Add(list);
        Content = root;

        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        PerfMonitor.Sampled += Refresh;
        PerfMonitor.Use();
        _ = PerfMonitor.SampleAsync();
        Closed += (_, _) => { PerfMonitor.Sampled -= Refresh; PerfMonitor.Release(); instance = null; };
        UpdateButtons();
    }

    void UpdateButtons()
    {
        var t = (list.SelectedItem as TaskRow)?.Tab;
        sleepBtn.IsEnabled = t != null && !t.Sleeping && !t.Active && !t.IsInternal;
        endBtn.IsEnabled = t != null;
    }

    void SleepSelected() { if (list.SelectedItem is TaskRow { Window: { } w, Tab: { } t }) w.SleepTab(t); }
    void EndSelected() { if (list.SelectedItem is TaskRow { Window: { } w, Tab: { } t }) w.CloseTab(t); }

    static string Short(string u) => Uri.TryCreate(u, UriKind.Absolute, out var x) ? x.Host : u;

    void Refresh()
    {
        var sel = (list.SelectedItem as TaskRow)?.Key;
        var fresh = new List<TaskRow>();
        var used = new HashSet<int>();
        foreach (var w in App.Windows)
            foreach (var t in w.Tabs)
            {
                if (t.IsInternal) continue;
                var s = PerfMonitor.ForTab(t);
                if (s != null) used.Add(s.Pid);
                var kind = t.Sleeping ? L.T("Iemidzināta cilne") : t.Secret ? L.T("Slepenā cilne") : t.Incognito ? L.T("Inkognito cilne") : L.T("Cilne");
                fresh.Add(Row(t.Secret ? L.T("Slepenā cilne") : t.Title, kind, s, t.Secret ? null : t.Icon, "", t, w, t));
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
            fresh.Add(Row(name, kind, s, null, "", s.Pid, null, null));
        }
        rows.Clear();
        foreach (var r in fresh) rows.Add(r);
        if (sel != null) list.SelectedItem = rows.FirstOrDefault(r => Equals(r.Key, sel));
        total.Text = L.T("Kopā: CPU {0} % · RAM {1}", (Math.Min(100, PerfMonitor.TotalCpu * Hw.CpuScale)).ToString("0"), Fmt.Size(PerfMonitor.TotalMem));
        UpdateButtons();
    }

    static TaskRow Row(string name, string kind, ProcSample? s, ImageSource? icon, string glyph, object key, MainWindow? w, BrowserTab? t) => new()
    {
        Name = name, Kind = kind, Icon = icon, Glyph = icon == null ? glyph : "", Key = key, Window = w, Tab = t,
        Cpu = s == null ? "—" : (s.Cpu * Hw.CpuScale).ToString("0.0") + " %",
        Mem = s == null ? "—" : Fmt.Size(s.Mem),
        Pid = s?.Pid.ToString() ?? "",
        Hot = s != null && PerfMonitor.HeavyLevel(s) > 0.5,
    };
}
