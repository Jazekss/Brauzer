using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Brauzer;

public partial class MainWindow
{
    static readonly Regex HiddenChars = new("[\\u0000-\\u001F\\u007F\\u00A0\\u00AD\\u200B-\\u200F\\u2028-\\u202F\\u2060\\uFEFF]");
    /// <summary>Neredzamas zīmes vai atstarpe malās – vietne tādu paroli var neatzīt, lai gan izskatās pareiza</summary>
    internal static bool OddChars(string s) => HiddenChars.IsMatch(s) || s != s.Trim();
    static string CleanChars(string s) => HiddenChars.Replace(s, "").Trim();

    static string? InputHost(string s)
    {
        s = s.Trim();
        return Uri.TryCreate(s.Contains("://") ? s : "https://" + s, UriKind.Absolute, out var u) && (u.Host == "localhost" || u.Host.Contains('.')) ? u.Host : null;
    }

    /// <summary>Vienā logā lietotājs un parole. host == null – jauna (jāievada arī vietne).</summary>
    internal (string Host, string User, string Pass)? CredentialPrompt(string title, string? host, string user, string pass)
    {
        var w = new Window
        {
            Title = title, Width = 460, SizeToContent = SizeToContent.Height, Owner = this, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, WindowStyle = WindowStyle.None,
            AllowsTransparency = true, Background = Brushes.Transparent, FontFamily = FontFamily, FontSize = 13,
        };
        var card = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Margin = new Thickness(12), Padding = new Thickness(20, 16, 20, 16),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.35 } };
        card.SetResourceReference(Border.BackgroundProperty, "Popup");
        card.SetResourceReference(Border.BorderBrushProperty, "Divider");
        foreach (var (k, br) in winBrushes) w.Resources[k] = new SolidColorBrush(br.Color);
        var p = new StackPanel();
        p.Children.Add(UI.Text(title, 15, "Text", FontWeights.SemiBold));
        TextBox Field(string cap, string val)
        {
            p.Children.Add(UI.Text(cap, 12, "Dim", margin: new Thickness(0, 12, 0, 4)));
            var t = UI.Input(val); System.Windows.Automation.AutomationProperties.SetName(t, cap); return t;
        }
        TextBox? hostIn = null;
        if (host == null) { hostIn = Field(L.T("Vietne"), ""); p.Children.Add(hostIn); }
        var userIn = Field(L.T("Lietotājvārds vai e-pasts"), user); p.Children.Add(userIn);
        // parole: paslēpta (PasswordBox) vai redzama (TextBox) – abi rāda to pašu
        var passIn = Field(L.T("Parole"), pass);
        var dots = new PasswordBox { Password = pass };
        dots.SetResourceReference(Control.BackgroundProperty, "Field"); dots.SetResourceReference(Control.ForegroundProperty, "Text");
        dots.SetResourceReference(PasswordBox.CaretBrushProperty, "Text"); dots.SetResourceReference(Control.BorderBrushProperty, "Divider");
        dots.Padding = new Thickness(8, 6, 8, 6); dots.VerticalContentAlignment = VerticalAlignment.Center;
        System.Windows.Automation.AutomationProperties.SetName(dots, L.T("Parole"));
        passIn.Visibility = Visibility.Collapsed; passIn.FontFamily = new FontFamily("Consolas");
        var sync = false;
        var odd = UI.Button(L.T("Noņemt lieko atstarpi vai neredzamo zīmi"), () => { userIn.Text = CleanChars(userIn.Text); passIn.Text = CleanChars(passIn.Text); });
        odd.HorizontalAlignment = HorizontalAlignment.Left; odd.Margin = new Thickness(0, 10, 0, 0);
        odd.ToolTip = L.T("Vietne tādus datus var neatzīt, lai gan tie izskatās pareizi");
        void Check() => odd.Visibility = OddChars(passIn.Text) || OddChars(userIn.Text) ? Visibility.Visible : Visibility.Collapsed;
        passIn.TextChanged += (_, _) => { if (!sync) { sync = true; dots.Password = passIn.Text; sync = false; } Check(); };
        dots.PasswordChanged += (_, _) => { if (!sync) { sync = true; passIn.Text = dots.Password; sync = false; } Check(); };
        userIn.TextChanged += (_, _) => Check();
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(passIn); g.Children.Add(dots);
        Button eye = null!;
        eye = UI.IconButton("\uE7B3", () =>
        {
            var show = passIn.Visibility != Visibility.Visible;
            passIn.Visibility = show ? Visibility.Visible : Visibility.Collapsed; dots.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
            eye.Content = show ? "\uED1A" : "\uE7B3"; eye.ToolTip = show ? L.T("Paslēpt paroli") : L.T("Rādīt paroli");
        }, L.T("Rādīt paroli"), 14);
        Grid.SetColumn(eye, 1); g.Children.Add(eye);
        p.Children.Add(g); p.Children.Add(odd); Check();

        (string, string, string)? res = null;
        var err = UI.Text("", 12, "Accent", margin: new Thickness(0, 8, 0, 0)); err.Visibility = Visibility.Collapsed; p.Children.Add(err);
        var ok = UI.Button(L.T("Saglabāt"), () =>
        {
            var h = host ?? InputHost(hostIn!.Text);
            var bad = h == null ? L.T("Ievadi vietnes adresi") : passIn.Text.Length == 0 ? L.T("Ievadi paroli") : "";
            if (bad.Length > 0) { err.Text = bad; err.Visibility = Visibility.Visible; return; }
            res = (h!, userIn.Text, passIn.Text); w.Close();
        }, "AccentBtn");
        ok.IsDefault = true;
        var cancel = UI.Button(L.T("Atcelt"), () => w.Close()); cancel.IsCancel = true;
        var btns = UI.HStack(8, cancel, ok); btns.HorizontalAlignment = HorizontalAlignment.Right; btns.Margin = new Thickness(0, 16, 0, 0);
        p.Children.Add(btns);
        card.Child = p; card.MouseLeftButtonDown += (_, e) => { if (e.OriginalSource == card) w.DragMove(); };
        w.Content = card;
        w.Loaded += (_, _) => { var f = hostIn ?? (user.Length == 0 ? userIn : null); if (f != null) f.Focus(); else dots.Focus(); };
        w.ShowDialog();
        return res;
    }

    /// <summary>Labot saglabātu lietotāju un paroli (prasa Windows Hello / PIN / paroli)</summary>
    internal async Task<bool> EditCredentialAsync(Credential c)
    {
        if (!await Verify.UserAsync(this, L.T("Apstiprini, ka tas esi tu, lai labotu paroli"))) return false;
        if (CredentialPrompt(c.Host, c.Host, c.User, c.Pass) is not { } r) return false;
        Store.ReplacePassword(c.Host, c.User, r.User, r.Pass, c.Secret);
        Toast(L.T("Parole saglabāta"));
        if (panelKind == "passwords") RefreshPanel();
        return true;
    }
}
