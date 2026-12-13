using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Brauzer;

/// <summary>Iestatījumu logs (veidots kodā).</summary>
public class SettingsWindow : Window
{
    public bool LanguageChanged { get; private set; }
    public bool ThemeChanged { get; private set; }
    Settings S => App.S;

    public SettingsWindow()
    {
        Title = L.T("Iestatījumi");
        Width = 460; SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "Bar");
        SetResourceReference(ForegroundProperty, "Text");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 13.5;
        ShowInTaskbar = false;

        var p = new StackPanel { Margin = new Thickness(22, 16, 22, 20) };
        Content = p;

        TextBlock Section(string t)
        {
            var tb = new TextBlock { Text = t, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 6) };
            tb.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            p.Children.Add(tb);
            return tb;
        }
        ComboBox Combo(IEnumerable<string> items, int sel, Action<int> on)
        {
            var c = new ComboBox { ItemsSource = items.ToList(), SelectedIndex = sel, Height = 30, VerticalContentAlignment = VerticalAlignment.Center };
            c.SelectionChanged += (_, _) => { if (c.SelectedIndex >= 0) on(c.SelectedIndex); };
            p.Children.Add(c);
            return c;
        }
        CheckBox Check(string t, bool v, Action<bool> on)
        {
            var c = new CheckBox { Content = t, IsChecked = v, Margin = new Thickness(0, 4, 0, 4), VerticalContentAlignment = VerticalAlignment.Center };
            c.SetResourceReference(ForegroundProperty, "Text");
            c.Checked += (_, _) => on(true);
            c.Unchecked += (_, _) => on(false);
            p.Children.Add(c);
            return c;
        }

        Section(L.T("Valoda"));
        var codes = new List<string> { "" };
        codes.AddRange(L.Langs.Select(l => l.Code));
        var names = new List<string> { L.T("Pēc sistēmas") };
        names.AddRange(L.Langs.Select(l => l.Name));
        Combo(names, Math.Max(0, codes.IndexOf(S.Lang)), i => { S.Lang = codes[i]; LanguageChanged = true; });

        Section(L.T("Tēma"));
        Combo(new[] { L.T("Sistēma"), L.T("Gaišā"), L.T("Tumšā") }, S.Theme, i => { S.Theme = i; ThemeChanged = true; Theme.Apply(i); });

        Section(L.T("Meklētājs"));
        Combo(new[] { "Google", "DuckDuckGo", "Bing" }, S.Engine, i => S.Engine = i);

        Section(L.T("Bloķētājs"));
        Check(L.T("Reklāmu un izsekotāju bloķētājs"), S.AdBlock, v => S.AdBlock = v);
        Check(L.T("Aizvērt uznirstošos logus automātiski"), S.ClosePopups, v => S.ClosePopups = v);
        var info = new TextBlock { FontSize = 12, Margin = new Thickness(0, 2, 0, 6), TextWrapping = TextWrapping.Wrap };
        info.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
        void Info() => info.Text = L.T("Noteikumi: {0} · atjaunināts: ", AdBlock.RuleCount.ToString("N0")) +
            (S.FiltersUpdated == default ? L.T("vēl nav") : S.FiltersUpdated.ToLocalTime().ToString("g"));
        Info();
        p.Children.Add(info);
        var upd = new Button { Content = L.T("Atjaunināt sarakstus tagad"), HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 4, 12, 4) };
        upd.Click += async (_, _) =>
        {
            upd.IsEnabled = false;
            await AdBlock.UpdateAsync(S, force: true);
            Info();
            upd.IsEnabled = true;
        };
        p.Children.Add(upd);

        Section(L.T("Paroles"));
        Check(L.T("Piedāvāt saglabāt paroles"), S.SavePasswords, v => S.SavePasswords = v);

        var close = new Button { Content = L.T("Aizvērt"), HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(18, 5, 18, 5), Margin = new Thickness(0, 22, 0, 0), IsDefault = true, IsCancel = true };
        close.Click += (_, _) => Close();
        p.Children.Add(close);
    }
}
