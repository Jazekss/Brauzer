using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Brauzer;

/// <summary>Jaunās cilnes saites: pievienošana no izvēlnes un imports no citiem pārlūkiem (pati lapa – StartPage.cs).</summary>
public partial class MainWindow
{
    /// <summary>Chromium pārlūki, no kuriem var paņemt ātrās saites</summary>
    static List<Importer.Source> QuickLinkSources() => Importer.Find()
        .Where(s => !s.Firefox && (File.Exists(Path.Combine(s.Profile, "Top Sites")) || File.Exists(Path.Combine(s.Profile, "Preferences")))).ToList();

    /// <summary>Pievienot (q == null) vai rediģēt ātro saiti. Jaunai piedāvā pašreizējās lapas adresi.</summary>
    internal void EditQuickLink(QuickLink? q, string? url = null, string? title = null)
    {
        var body = new StackPanel();
        body.Children.Add(UI.Text(L.T("Nosaukums"), 12.5, "Dim", margin: new Thickness(0, 0, 0, 4)));
        var tb = UI.Input(q?.Title ?? title ?? "");
        body.Children.Add(tb);
        body.Children.Add(UI.Text(L.T("Adrese"), 12.5, "Dim", margin: new Thickness(0, 10, 0, 4)));
        var ub = UI.Input(q?.Url ?? url ?? "");
        body.Children.Add(ub);
        Dispatcher.BeginInvoke(() => { (ub.Text.Length == 0 ? ub : tb).Focus(); }, System.Windows.Threading.DispatcherPriority.Input);
        if (!Dialog(q == null ? L.T("Pievienot ātro saiti") : L.T("Labot ātro saiti"), body, L.T("Saglabāt"), L.T("Atcelt"))) return;
        var u = ub.Text.Trim();
        if (u.Length == 0) return;
        if (!u.Contains("://")) u = "https://" + u;
        if (!Uri.TryCreate(u, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https")) { Toast(L.T("Nederīga adrese")); return; }
        var t = tb.Text.Trim();
        if (q == null) S.QuickLinks.Add(new QuickLink { Url = uri.ToString(), Title = t });
        else { q.Url = uri.ToString(); q.Title = t; }
        StartPage.PinsChanged(false);
    }

    internal void ImportQuickLinks(Importer.Source src, bool quiet = false)
    {
        try
        {
            var n = Importer.AddQuickLinks(Importer.ChromiumQuickLinks(src.Profile));
            if (n > 0 || !quiet) Toast(n > 0 ? L.T("{0}: pievienotas ātrās saites – {1}", src.Name, n) : L.T("{0}: jaunu ātro saišu nav", src.Name));
        }
        catch (Exception ex) { App.Log(ex); Toast(L.T("Neizdevās importēt: {0}", ex.Message)); }
        RefreshStarts();
    }
}
