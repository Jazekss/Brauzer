using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Brauzer;

/// <summary>Iestatījumu cilnes "Paroles" un "Bloķētie elementi"</summary>
public partial class SettingsPage
{
    string pwQuery = "";
    readonly HashSet<string> pwShown = new();

    static FrameworkElement SiteIcon(string host, bool secret)
    {
        var png = Store.IconFor(host, secret);
        var img = BrowserTab.ToImage(png);
        if (img != null) return new Image { Source = img, Width = 20, Height = 20, VerticalAlignment = VerticalAlignment.Center };
        var t = UI.Icon("", 16, "Dim"); t.VerticalAlignment = VerticalAlignment.Center; return t;
    }

    static Border Card(UIElement child) { var c = new Border { Child = child }; c.SetResourceReference(StyleProperty, "Card"); return c; }

    // ================================================================
    //  Paroles
    // ================================================================

    UIElement BuildPasswords()
    {
        var secret = win.SecretMode;
        var list = new StackPanel();

        async Task<bool> Ok(string why) => await Verify.UserAsync(win, why);

        void Load()
        {
            list.Children.Clear();
            List<Credential> all;
            try { all = Store.AllPasswords(pwQuery, secret); } catch { all = new(); }
            if (all.Count == 0)
            {
                list.Children.Add(UI.Text(pwQuery.Length > 0 ? L.T("Nekas netika atrasts") : L.T("Saglabātu paroļu nav.\nTās tiek piedāvātas saglabāt, kad piesakies vietnē."), 13, "Dim", wrap: true, margin: new Thickness(4, 10, 0, 0)));
                return;
            }
            var box = new StackPanel();
            foreach (var c in all) box.Children.Add(PwRow(c));
            list.Children.Add(Card(box));
        }

        UIElement PwRow(Credential c)
        {
            var key = c.Host + "\n" + c.User;
            var g = new Grid { Margin = new Thickness(14, 8, 8, 8) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(SiteIcon(c.Host, secret));
            var site = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            site.Children.Add(UI.Text(c.Host, 13.5, "Text", FontWeights.SemiBold));
            Grid.SetColumn(site, 1); g.Children.Add(site);
            var user = UI.Text(c.User.Length > 0 ? c.User : L.T("(bez lietotājvārda)"), 13, c.User.Length > 0 ? "Text" : "Dim");
            user.VerticalAlignment = VerticalAlignment.Center; user.TextTrimming = TextTrimming.CharacterEllipsis; user.Margin = new Thickness(8, 0, 8, 0);
            Grid.SetColumn(user, 2); g.Children.Add(user);
            var shown = pwShown.Contains(key);
            var pass = UI.Text(shown ? c.Pass : new string('•', 10), 13, "Text");
            pass.VerticalAlignment = VerticalAlignment.Center; pass.TextTrimming = TextTrimming.CharacterEllipsis;
            if (shown) pass.FontFamily = new FontFamily("Consolas");
            var eye = UI.IconButton(shown ? "" : "", async () =>
            {
                if (pwShown.Contains(key)) { pwShown.Remove(key); Load(); return; }
                if (!await Ok(L.T("Apstiprini, ka tas esi tu, lai redzētu paroli"))) return;
                pwShown.Add(key); Load();
            }, shown ? L.T("Paslēpt paroli") : L.T("Rādīt paroli"), 13);
            var pw = UI.HStack(4, pass, eye);
            Grid.SetColumn(pw, 3); g.Children.Add(pw);
            var acts = UI.HStack(2,
                UI.IconButton("", () => { try { Clipboard.SetText(c.User); win.Toast(L.T("Lietotājvārds nokopēts")); } catch { } }, L.T("Kopēt lietotājvārdu"), 13),
                UI.IconButton("", async () =>
                {
                    if (!await Ok(L.T("Apstiprini, ka tas esi tu, lai kopētu paroli"))) return;
                    try { Clipboard.SetText(c.Pass); win.Toast(L.T("Parole nokopēta")); } catch { }
                }, L.T("Kopēt paroli"), 13),
                UI.IconButton("", async () =>
                {
                    if (!await Ok(L.T("Apstiprini, ka tas esi tu, lai labotu paroli"))) return;
                    var nu = win.Prompt(L.T("Lietotājvārds"), c.User);
                    if (nu == null) return;
                    var np = win.Prompt(L.T("Parole vietnei {0}", c.Host), c.Pass);
                    if (np == null || np.Length == 0) return;
                    if (nu != c.User) Store.DeletePassword(c.Host, c.User, secret);
                    Store.SavePassword(c.Host, nu, np, secret);
                    win.Toast(L.T("Parole saglabāta")); Load();
                }, L.T("Labot"), 13),
                UI.IconButton("", () =>
                {
                    if (MessageBox.Show(win, L.T("Dzēst paroli vietnei {0}?", c.Host), "Brauzer", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                    Store.DeletePassword(c.Host, c.User, secret); pwShown.Remove(key); Load();
                }, L.T("Dzēst"), 13));
            Grid.SetColumn(acts, 4); g.Children.Add(acts);
            var b = new Border { Child = g };
            b.MouseEnter += (_, _) => b.SetResourceReference(Border.BackgroundProperty, "Hover");
            b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
            return b;
        }

        var (search, _) = UI.Search(L.T("Meklēt pēc vietnes vai lietotāja"), q => { pwQuery = q; Load(); }, 360);
        var toolbar = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        toolbar.Children.Add(search);
        Load();
        return Page(Header(L.T("Paroles"), L.T("Paroles ir šifrētas. Lai tās redzētu, kopētu vai labotu, Windows jautās tavu seju, pirkstu, PIN vai paroli."),
                UI.Button(L.T("Pievienot…"), async () =>
                {
                    var h = win.Prompt(L.T("Vietne"), "", L.T("piem. example.com"));
                    if (string.IsNullOrWhiteSpace(h)) return;
                    h = h.Trim().Replace("https://", "").Replace("http://", "").Split('/')[0];
                    var u = win.Prompt(L.T("Lietotājvārds"), "");
                    if (u == null) return;
                    var p = win.Prompt(L.T("Parole vietnei {0}", h), "");
                    if (string.IsNullOrEmpty(p)) return;
                    Store.SavePassword(h, u, p, secret); Load();
                    await Task.CompletedTask;
                }, glyph: ""),
                UI.Button(L.T("Importēt CSV…"), () => win.ImportPasswordsCsv(Refresh), glyph: "")),
            toolbar, Scroll(new Border { Child = list, Padding = new Thickness(0, 0, 0, 30) }));
    }

    // ================================================================
    //  Bloķētie elementi
    // ================================================================

    string blkQuery = "";

    UIElement BuildBlocked()
    {
        var list = new WrapPanel();

        void Load()
        {
            list.Children.Clear();
            var hosts = S.HideRules.Where(k => k.Value.Any(r => r != MainWindow.UnlockScroll))
                .Where(k => blkQuery.Length == 0 || k.Key.Contains(blkQuery, StringComparison.OrdinalIgnoreCase) || k.Value.Any(r => r.Contains(blkQuery, StringComparison.OrdinalIgnoreCase)))
                .OrderBy(k => k.Key).ToList();
            if (hosts.Count == 0)
            {
                list.Children.Add(UI.Text(blkQuery.Length > 0 ? L.T("Nekas netika atrasts") : L.T("Paslēptu elementu vēl nav. Lapā: izvēlne vai labais klikšķis → «Bloķēt elementu»."), 13, "Dim", wrap: true, margin: new Thickness(4, 10, 0, 0)));
                return;
            }
            foreach (var (host, rules) in hosts) list.Children.Add(SiteCard(host, rules.Where(r => r != MainWindow.UnlockScroll).ToList()));
        }

        UIElement SiteCard(string host, List<string> rules)
        {
            var p = new StackPanel { Margin = new Thickness(16, 14, 16, 12) };
            var head = new DockPanel();
            var ic = SiteIcon(host, false); ic.Margin = new Thickness(0, 0, 10, 0);
            head.Children.Add(ic);
            var t = new StackPanel();
            t.Children.Add(UI.Text(host, 14, "Text", FontWeights.SemiBold));
            t.Children.Add(UI.Text(L.T("Paslēpti: {0}", rules.Count), 12, "Dim"));
            head.Children.Add(t);
            p.Children.Add(head);
            var rs = new StackPanel { Margin = new Thickness(0, 10, 0, 10) };
            foreach (var sel in rules)
            {
                var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                var x = UI.IconButton("", async () => { await MainWindow.UnhideAsync(host, sel, null); Load(); }, L.T("Rādīt atkal"), 12);
                DockPanel.SetDock(x, Dock.Right);
                row.Children.Add(x);
                var st = UI.Text(sel, 12, "Dim"); st.FontFamily = new FontFamily("Consolas"); st.TextTrimming = TextTrimming.CharacterEllipsis;
                st.VerticalAlignment = VerticalAlignment.Center; st.ToolTip = sel;
                row.Children.Add(st);
                rs.Children.Add(row);
            }
            p.Children.Add(rs);
            p.Children.Add(UI.HStack(8,
                UI.Button(L.T("Labot lapā…"), () => win.EditHiddenOnSite(host), "AccentBtn", ""),
                UI.Button(L.T("Dzēst visus"), async () =>
                {
                    if (MessageBox.Show(win, L.T("Rādīt atkal visus paslēptos elementus vietnē {0}?", host), "Brauzer", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                    await MainWindow.UnhideAsync(host, null, null); Load();
                }, glyph: "")));
            var c = Card(p);
            c.Width = 340; c.Margin = new Thickness(0, 0, 14, 14); c.VerticalAlignment = VerticalAlignment.Top;
            return c;
        }

        var (search, _) = UI.Search(L.T("Meklēt vietni vai elementu"), q => { blkQuery = q; Load(); }, 360);
        var toolbar = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        toolbar.Children.Add(search);
        Load();
        return Page(Header(L.T("Bloķētie elementi"), L.T("Elementi, ko esi paslēpis lapās. «Labot lapā» atver vietni, kur paslēptie elementi ir apvilkti – atzīmē tos, kurus rādīt atkal.")),
            toolbar, Scroll(new Border { Child = list, Padding = new Thickness(0, 0, 0, 30) }));
    }
}
