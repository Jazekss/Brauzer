using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Brauzer;

/// <summary>
/// Tulkotājs: visa lapa (caur Google tulkotāja starpnieku *.translate.goog) un tulkotāja logs –
/// augšā teksts (iezīmētais ielīmējas pats), valoda, zemāk tulkojums. Teksts tiek sūtīts Google.
/// </summary>
public partial class MainWindow
{
    internal static readonly (string Code, string Name)[] TrLangs =
    {
        ("lv", "Latviešu"), ("en", "English"), ("ru", "Русский"), ("uk", "Українська"), ("lt", "Lietuvių"), ("et", "Eesti"),
        ("de", "Deutsch"), ("pl", "Polski"), ("sv", "Svenska"), ("no", "Norsk"), ("fi", "Suomi"), ("fr", "Français"),
        ("es", "Español"), ("it", "Italiano"), ("pt", "Português"), ("nl", "Nederlands"), ("cs", "Čeština"), ("tr", "Türkçe"),
        ("zh-CN", "中文"), ("ja", "日本語"), ("ko", "한국어"), ("ar", "العربية"),
    };

    static readonly HttpClient TrHttp = new() { Timeout = TimeSpan.FromSeconds(15) };

    string TrTarget => S.TranslateTo.Length > 0 ? S.TranslateTo : (L.Code == "nb" ? "no" : L.Code);

    /// <summary>Visa lapa citā valodā (Google tulkotāja starpnieks); atpakaļ – ar pogu Atpakaļ</summary>
    internal void TranslatePage(BrowserTab t, string? to = null)
    {
        var url = t.Url;
        if (!url.StartsWith("http")) return;
        if (url.Contains(".translate.goog")) { Toast(L.T("Lapa jau ir tulkota")); return; }
        to ??= TrTarget;
        t.Web.CoreWebView2?.Navigate("https://translate.google.com/translate?sl=auto&tl=" + Uri.EscapeDataString(to) + "&u=" + Uri.EscapeDataString(url));
    }

    static async Task<(string Text, string From)?> GoogleTranslateAsync(string text, string to)
    {
        var sb = new System.Text.StringBuilder();
        string from = "";
        // garš teksts – pa gabaliem (GET adreses garums)
        foreach (var part in Chunks(text, 1800))
        {
            var url = "https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl=" + Uri.EscapeDataString(to) + "&dt=t&q=" + Uri.EscapeDataString(part);
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.UserAgent.ParseAdd("Mozilla/5.0");
            using var resp = await TrHttp.SendAsync(req);
            if (!resp.IsSuccessStatusCode) return null;
            var body = await resp.Content.ReadAsStringAsync();
            if (!body.StartsWith("[")) return null;
            using var doc = JsonDocument.Parse(body);
            var r = doc.RootElement;
            if (r[0].ValueKind == JsonValueKind.Array)
                foreach (var seg in r[0].EnumerateArray())
                    if (seg.ValueKind == JsonValueKind.Array && seg[0].ValueKind == JsonValueKind.String) sb.Append(seg[0].GetString());
            if (from.Length == 0 && r.GetArrayLength() > 2 && r[2].ValueKind == JsonValueKind.String) from = r[2].GetString() ?? "";
        }
        return (sb.ToString(), from);
    }

    static IEnumerable<string> Chunks(string s, int max)
    {
        while (s.Length > max)
        {
            var cut = s.LastIndexOfAny(new[] { '\n', '.', '!', '?' }, max - 1);
            if (cut < max / 3) cut = s.LastIndexOf(' ', max - 1);
            if (cut < 1) cut = max - 1;
            yield return s[..(cut + 1)];
            s = s[(cut + 1)..];
        }
        if (s.Length > 0) yield return s;
    }

    Window? trWin;

    /// <summary>Tulkotāja logs; text – iezīmētais teksts (ielīmējas augšā un uzreiz tulkojas)</summary>
    internal void ShowTranslator(string text = "")
    {
        if (trWin != null) { trWin.Close(); trWin = null; }
        var w = new Window
        {
            Title = L.T("Tulkotājs"), Width = 480, Height = 560, Owner = this, ResizeMode = ResizeMode.CanResizeWithGrip,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, WindowStyle = WindowStyle.None,
            AllowsTransparency = true, Background = Brushes.Transparent, FontFamily = FontFamily, FontSize = 13,
        };
        trWin = w;
        w.Closed += (_, _) => { if (trWin == w) trWin = null; };
        var card = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Margin = new Thickness(12),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.35 } };
        card.SetResourceReference(Border.BackgroundProperty, "Popup");
        card.SetResourceReference(Border.BorderBrushProperty, "Divider");
        var g = new Grid { Margin = new Thickness(18, 14, 18, 16) };
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        g.RowDefinitions.Add(new RowDefinition());
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        g.RowDefinitions.Add(new RowDefinition());
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var head = new DockPanel();
        var close = UI.IconButton("\uE711", () => w.Close(), L.T("Aizvērt"));
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        head.Children.Add(UI.Text(L.T("Tulkotājs"), 16, "Text", FontWeights.SemiBold));
        g.Children.Add(head);

        TextBox Box(bool ro)
        {
            var b = UI.Input();
            b.AcceptsReturn = true; b.TextWrapping = TextWrapping.Wrap; b.IsReadOnly = ro;
            b.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; b.VerticalContentAlignment = VerticalAlignment.Top;
            b.Height = double.NaN; b.MinHeight = 90; b.Margin = new Thickness(0, 10, 0, 0);
            return b;
        }
        var input = Box(false);
        input.Text = text;
        Grid.SetRow(input, 1); g.Children.Add(input);
        var output = Box(true);
        int gen = 0;

        var mid = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var from = UI.Text("", 12, "Dim"); from.VerticalAlignment = VerticalAlignment.Center;
        var langs = TrLangs.Select(x => x.Name).ToList();
        var idx = Array.FindIndex(TrLangs, x => x.Code == TrTarget);
        var combo = UI.Combo(langs, idx < 0 ? 0 : idx, i => { S.TranslateTo = TrLangs[i].Code; S.Save(); Run(); }, 170);
        DockPanel.SetDock(combo, Dock.Right);
        var toLbl = UI.Text(L.T("Uz:"), 12.5, "Dim"); toLbl.VerticalAlignment = VerticalAlignment.Center; toLbl.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(toLbl, Dock.Right);
        mid.Children.Add(combo); mid.Children.Add(toLbl); mid.Children.Add(from);
        Grid.SetRow(mid, 2); g.Children.Add(mid);

        Grid.SetRow(output, 3); g.Children.Add(output);

        var foot = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var note = UI.Text(L.T("Teksts tiek sūtīts Google tulkotājam."), 11.5, "Dim"); note.VerticalAlignment = VerticalAlignment.Center;
        var copy = UI.Button(L.T("Kopēt"), () => { if (output.Text.Length > 0) { try { Clipboard.SetText(output.Text); Toast(L.T("Nokopēts")); } catch { } } });
        var open = UI.Button(L.T("Google tulkotājā"), () =>
        {
            OpenTab("https://translate.google.com/?sl=auto&tl=" + Uri.EscapeDataString(TrTarget) + "&op=translate&text=" + Uri.EscapeDataString(input.Text), cur?.Incognito == true);
            w.Close();
        });
        open.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(open, Dock.Right); DockPanel.SetDock(copy, Dock.Right);
        foot.Children.Add(open); foot.Children.Add(copy); foot.Children.Add(note);
        Grid.SetRow(foot, 4); g.Children.Add(foot);

        async void Run()
        {
            var my = ++gen;
            var src = input.Text.Trim();
            if (src.Length == 0) { output.Text = ""; from.Text = ""; return; }
            output.Text = "…";
            (string Text, string From)? r = null;
            try { r = await GoogleTranslateAsync(src, TrTarget); } catch { }
            if (my != gen) return;
            if (r == null) { output.Text = L.T("Neizdevās iztulkot. Mēģini «Google tulkotājā»."); from.Text = ""; return; }
            output.Text = r.Value.Text;
            var fn = TrLangs.FirstOrDefault(x => x.Code.Equals(r.Value.From, StringComparison.OrdinalIgnoreCase)).Name;
            from.Text = r.Value.From.Length > 0 ? L.T("No: {0}", fn ?? r.Value.From) : "";
        }
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        timer.Tick += (_, _) => { timer.Stop(); Run(); };
        input.TextChanged += (_, _) => { timer.Stop(); timer.Start(); };

        card.Child = g;
        card.MouseLeftButtonDown += (_, e) => { if (e.OriginalSource == card) w.DragMove(); };
        w.KeyDown += (_, e) => { if (e.Key == Key.Escape) w.Close(); };
        w.Content = card;
        w.Loaded += (_, _) => { input.Focus(); input.CaretIndex = input.Text.Length; if (input.Text.Length > 0) Run(); };
        w.Show();
    }
}
