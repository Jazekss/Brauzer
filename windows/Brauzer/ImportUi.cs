using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Brauzer;

/// <summary>Importa logs (ko un kur importēt) un sinhronizācijas rezultātu paziņojumi.</summary>
public partial class MainWindow
{
    /// <summary>Brauzer stila dialogs ar brīvu saturu. true – nospiesta galvenā poga.</summary>
    internal bool Dialog(string title, UIElement body, string ok, string cancel)
    {
        var w = new Window
        {
            Title = title, Width = 480, SizeToContent = SizeToContent.Height, Owner = this, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, WindowStyle = WindowStyle.None,
            AllowsTransparency = true, Background = Brushes.Transparent, FontFamily = FontFamily, FontSize = 13,
        };
        var card = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Margin = new Thickness(12), Padding = new Thickness(20, 16, 20, 16),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.35 } };
        card.SetResourceReference(Border.BackgroundProperty, "Popup");
        card.SetResourceReference(Border.BorderBrushProperty, "Divider");
        foreach (var (k, b) in winBrushes) card.Resources[k] = new SolidColorBrush(b.Color);
        var p = new StackPanel();
        p.Children.Add(UI.Text(title, 15, "Text", FontWeights.SemiBold, wrap: true, margin: new Thickness(0, 0, 0, 12)));
        p.Children.Add(body);
        var res = false;
        var okb = UI.Button(ok, () => { res = true; w.Close(); }, "AccentBtn");
        okb.IsDefault = true;
        var cb = UI.Button(cancel, () => w.Close());
        cb.IsCancel = true;
        var btns = UI.HStack(8, cb, okb);
        btns.HorizontalAlignment = HorizontalAlignment.Right;
        btns.Margin = new Thickness(0, 18, 0, 0);
        p.Children.Add(btns);
        card.Child = p;
        card.MouseLeftButtonDown += (_, e) => { if (e.OriginalSource == card) w.DragMove(); };
        w.Content = card;
        w.ShowDialog();
        return res;
    }

    static UIElement OptionRow(CheckBox sw, string title, string desc)
    {
        var sp = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(UI.Text(title, 13.5));
        if (desc.Length > 0) sp.Children.Add(UI.Text(desc, 12, "Dim", wrap: true));
        var d = new DockPanel { Margin = new Thickness(0, 6, 0, 6) };
        sw.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(sw, Dock.Left);
        d.Children.Add(sw);
        d.Children.Add(sp);
        return d;
    }

    /// <summary>Jautā, ko importēt un kur likt grāmatzīmes, tad importē</summary>
    internal void ImportDialog(Importer.Source src, Action? done)
    {
        var prev = S.Imports.FirstOrDefault(i => i.Profile.Equals(src.Profile, StringComparison.OrdinalIgnoreCase));
        var barEmpty = Store.BookmarksIn(0).Count == 0 && Store.Folders(0).Count == 0;
        var body = new StackPanel();
        var bm = UI.Switch(prev?.Bookmarks ?? true, _ => { });
        var hi = UI.Switch(prev?.History ?? true, _ => { });
        body.Children.Add(OptionRow(bm, L.T("Grāmatzīmes"), ""));
        body.Children.Add(OptionRow(hi, L.T("Vēsture"), L.T("Pēdējās 30 dienas – ieteikumiem adreses joslā")));
        var ql = UI.Switch(!src.Firefox && S.QuickLinks.Count == 0, _ => { });
        if (src.Firefox) ql.IsEnabled = false;
        body.Children.Add(OptionRow(ql, L.T("Ātrās saites"), src.Firefox ? L.T("No Firefox vēl nevar") : L.T("Jaunās cilnes flīzes – kā pārlūkā {0}", src.Name)));
        var pw = UI.Switch(prev == null && !src.Firefox, _ => { });
        if (src.Firefox) pw.IsEnabled = false;
        body.Children.Add(OptionRow(pw, L.T("Paroles"), src.Firefox
            ? L.T("Firefox paroles: Firefox → Paroles → ⋯ → Eksportēt, tad Brauzer iestatījumos → Paroles → Importēt no CSV")
            : L.T("Vienreiz; esošās Brauzer paroles netiek aizstātas")));
        body.Children.Add(UI.Text(L.T("Kur likt grāmatzīmes"), 12.5, "Dim", margin: new Thickness(0, 12, 0, 6)));
        var modes = new[] { L.T("Atsevišķā mapē «{0}»", src.Name), L.T("Kā pārlūkā {0} – joslā un tā mapēs", src.Name) };
        var mode = prev != null ? (prev.Mode == "bar" ? 1 : 0) : barEmpty ? 1 : 0;
        var combo = UI.Combo(modes, mode, i => mode = i, 400);
        combo.HorizontalAlignment = HorizontalAlignment.Left;
        if (prev != null) { combo.IsEnabled = false; combo.ToolTip = L.T("Vietu var izvēlēties tikai pirmajā importā"); }
        body.Children.Add(combo);
        body.Children.Add(UI.Text(L.T("Vēlāk, sinhronizējot, tavs sakārtojums netiek mainīts: pievienojas tikai jaunās grāmatzīmes, un par izdzēstajām tiks pajautāts."), 12, "Dim", wrap: true, margin: new Thickness(0, 12, 0, 0)));
        if (!Dialog(L.T("Importēt no {0}", src.Name), body, L.T("Importēt"), L.T("Atcelt"))) return;
        if (ql.IsChecked == true) ImportQuickLinks(src, quiet: true);
        if (bm.IsChecked != true && hi.IsChecked != true && pw.IsChecked != true) return;
        RunImports(new List<(Importer.Source, bool, bool, string)> { (src, bm.IsChecked == true, hi.IsChecked == true, mode == 1 ? "bar" : "folder") }, done, false,
            pw.IsChecked == true ? new() { src } : null);
    }

    internal void SyncImports(IEnumerable<BrowserImport> imports, Action? done, bool quietIfNothing = false)
    {
        var sources = Importer.Find();
        var jobs = new List<(Importer.Source, bool, bool, string)>();
        foreach (var imp in imports)
            if (sources.FirstOrDefault(s => s.Profile.Equals(imp.Profile, StringComparison.OrdinalIgnoreCase)) is { } src)
                jobs.Add((src, imp.Bookmarks, imp.History, imp.Mode));
        if (jobs.Count > 0) RunImports(jobs, done, quietIfNothing);
    }

    /// <summary>Iestatīšanas ceļvedī izvēlētais imports (pirmais pārlūks – kā joslā, pārējie – savās mapēs)</summary>
    internal void RunSetupImport(List<Importer.Source> src, bool bm, bool hist, bool pw, bool ql = false)
    {
        if (ql && S.QuickLinks.Count == 0 && src.FirstOrDefault(s => !s.Firefox) is { } qs) ImportQuickLinks(qs, quiet: true);
        var jobs = src.Select((s, i) => (s, bm, hist, i == 0 && Store.BookmarksIn(0).Count == 0 ? "bar" : "folder")).ToList();
        RunImports(jobs, null, false, pw ? src.Where(s => !s.Firefox).ToList() : null);
    }

    async void RunImports(List<(Importer.Source Src, bool Bm, bool Hist, string Mode)> jobs, Action? done, bool quietIfNothing, List<Importer.Source>? passwordsFrom = null)
    {
        if (!quietIfNothing) Toast(L.T("Importē…"));
        var results = new List<Importer.Result>();
        var pwMsgs = new List<string>();
        var pwHelp = new List<string>();   // pārlūki, kuru paroles neizdevās nolasīt – tiem rāda CSV soļus
        foreach (var ps in passwordsFrom ?? new())
        {
            var sec = SecretMode;
            try
            {
                var r = await Task.Run(() => Importer.ChromiumPasswords(ps.Profile, sec));
                pwMsgs.Add(PwMessage(ps.Name, r, false));
                if (r.Locked > 0) pwHelp.Add(ps.Browser);
            }
            catch (Exception ex) { App.Log(ex); pwMsgs.Add(L.T("Neizdevās importēt paroles: {0}", ex.Message)); pwHelp.Add(ps.Browser); }
        }
        foreach (var j in jobs)
        {
            if (!j.Bm && !j.Hist) continue;
            try { results.Add(await Task.Run(() => Importer.Run(j.Src, j.Bm, j.Hist, j.Mode))); }
            catch (Exception ex) { App.Log(ex); Toast(L.T("Neizdevās importēt: {0}", ex.Message)); }
        }
        foreach (var w in App.Windows) w.RefreshBookmarksBar();
        // Paziņojumi
        var msgs = new List<string>();
        foreach (var r in results)
        {
            if (r.First) msgs.Add(L.T("{0}: grāmatzīmes un mapes importētas", r.Browser));
            else if (r.Added.Count > 0)
                msgs.Add(L.T("{0}: pievienotas grāmatzīmes – {1}", r.Browser, string.Join(", ", r.Added.Take(4).Select(a => "«" + Short(a, 30) + "»")) + (r.Added.Count > 4 ? " +" + (r.Added.Count - 4) : "")));
        }
        msgs.AddRange(pwMsgs);
        if (msgs.Count > 0) Toast(string.Join("\n", msgs));
        else if (!quietIfNothing) Toast(L.T("Nekā jauna – viss jau sinhronizēts"));
        // Avotā izdzēstās – jautā
        foreach (var r in results.Where(r => r.Gone.Count > 0))
        {
            var list = new StackPanel();
            foreach (var g in r.Gone.Take(12))
                list.Children.Add(UI.Text((g.Kind == "folder" ? "📁 " : "• ") + (g.Title.Length > 0 ? g.Title : g.Local), 13, "Text", margin: new Thickness(4, 2, 0, 2)));
            if (r.Gone.Count > 12) list.Children.Add(UI.Text(L.T("un vēl {0}", r.Gone.Count - 12), 12.5, "Dim", margin: new Thickness(4, 2, 0, 0)));
            list.Children.Add(UI.Text(L.T("Ja paturēsi, tās paliks Brauzer kā tavas, un vairs netiks jautāts."), 12, "Dim", wrap: true, margin: new Thickness(0, 10, 0, 0)));
            var title = r.Gone.Count == 1 ? L.T("{0}: šī grāmatzīme tur ir izdzēsta. Noņemt arī šeit?", r.Browser) : L.T("{0}: šīs grāmatzīmes tur ir izdzēstas. Noņemt arī šeit?", r.Browser);
            if (Dialog(title, list, L.T("Noņemt"), L.T("Paturēt"))) Importer.RemoveGone(r); else Importer.KeepGone(r);
            foreach (var w in App.Windows) w.RefreshBookmarksBar();
        }
        foreach (var b in pwHelp.Distinct()) PasswordExportHelp(b, done);
        done?.Invoke();
    }

    /// <summary>Paroļu lapas adrese pārlūkā (CSV eksportam)</summary>
    static string? PasswordPage(string browser) => browser switch
    {
        "Chrome" => "chrome://password-manager/settings",
        "Brave" => "brave://password-manager/settings",
        "Edge" => "edge://settings/passwords",
        "Opera" or "Opera GX" => "opera://settings/passwords",
        "Vivaldi" => "vivaldi://settings/passwords",
        _ => null,
    };

    /// <summary>Paskaidro, kāpēc paroles nevarēja nolasīt tieši, un soli pa solim parāda CSV ceļu</summary>
    internal void PasswordExportHelp(string browser, Action? done)
    {
        var body = new StackPanel();
        body.Children.Add(UI.Text(L.T("Kāpēc?"), 13, "Text", FontWeights.SemiBold, margin: new Thickness(0, 0, 0, 4)));
        body.Children.Add(UI.Text(L.T("{0} paroles šifrē ar atslēgu, ko var izmantot tikai pats pārlūks. Tā ir aizsardzība pret programmām, kas mēģina nozagt paroles, tāpēc arī Brauzer tās nevar nolasīt tieši. Pārlūka eksports CSV failā ir oficiālais veids, kā paroles pārnest.", browser), 12.5, "Dim", wrap: true));
        body.Children.Add(UI.Text(L.T("Kā pārnest"), 13, "Text", FontWeights.SemiBold, margin: new Thickness(0, 12, 0, 4)));
        var page = PasswordPage(browser);
        var steps = new List<string>
        {
            page != null ? L.T("Atver {0} un adreses joslā ieraksti: {1}", browser, page) : L.T("Atver {0} → Iestatījumi → Paroles", browser),
            L.T("Pie «Eksportēt paroles» spied «Lejupielādēt failu» un saglabā to, piemēram, darbvirsmā."),
            L.T("Šeit spied «Izvēlēties CSV failu…» un norādi saglabāto failu."),
            L.T("Pēc importa Brauzer piedāvās failu izdzēst – izdzēs to, jo tajā paroles ir atklātā tekstā."),
        };
        for (var i = 0; i < steps.Count; i++)
            body.Children.Add(UI.Text((i + 1) + ". " + steps[i], 12.5, "Text", wrap: true, margin: new Thickness(0, 2, 0, 2)));
        if (page != null)
        {
            var copy = UI.Button(L.T("Kopēt adresi"), () => { try { Clipboard.SetText(page); Toast(L.T("Nokopēts: {0}", page)); } catch (Exception ex) { App.Log(ex); } }, glyph: "\uE8C8");
            copy.HorizontalAlignment = HorizontalAlignment.Left;
            copy.Margin = new Thickness(0, 8, 0, 0);
            body.Children.Add(copy);
        }
        if (Dialog(L.T("{0}: dažas paroles neizdevās nolasīt", browser), body, L.T("Izvēlēties CSV failu…"), L.T("Vēlāk")))
            ImportPasswordsCsv(done);
    }

    internal static string PwMessage(string from, Importer.PwResult r, bool hint = true)
    {
        var m = L.T("{0}: importētas paroles – {1}", from, r.Added);
        if (r.Same > 0) m += " · " + L.T("jau bija: {0}", r.Same);
        if (r.Locked > 0 && !hint) m += " · " + L.T("neizdevās nolasīt: {0}", r.Locked);
        else if (r.Locked > 0) m += "\n" + L.T("{0} paroles {1} aizsargā ar savu šifrēšanu – tur Iestatījumos → Paroles → Eksportēt, tad importē CSV failu šeit.", r.Locked, from);
        return m;
    }

    /// <summary>Paroļu imports no CSV faila (izvēlas lietotājs)</summary>
    internal async void ImportPasswordsCsv(Action? done)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "CSV (*.csv)|*.csv|*.*|*.*", Title = L.T("Importēt paroles no CSV") };
        if (dlg.ShowDialog(this) != true) return;
        var file = dlg.FileName; var sec = SecretMode;
        try
        {
            var r = await Task.Run(() => Importer.CsvPasswords(file, sec));
            Toast(PwMessage(System.IO.Path.GetFileName(file), r));
            // CSV satur paroles atklātā tekstā – piedāvā to izdzēst
            if (Dialog(L.T("Izdzēst CSV failu?"), UI.Text(L.T("Failā «{0}» paroles ir atklātā tekstā. Pēc importa to labāk izdzēst (neatgriezeniski).", System.IO.Path.GetFileName(file)), 13, "Text", wrap: true), L.T("Dzēst"), L.T("Paturēt")))
                try { System.IO.File.Delete(file); } catch (Exception ex) { App.Log(ex); }
        }
        catch (Exception ex) { App.Log(ex); Toast(L.T("Neizdevās importēt paroles: {0}", ex.Message)); }
        done?.Invoke();
    }
}
