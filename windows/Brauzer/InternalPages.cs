using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Brauzer;

/// <summary>Brauzer iekšējās lapas (brauzer://settings, brauzer://debug) – WPF lapas cilnes vietā, nevis atsevišķi logi.</summary>
public static class InternalPages
{
    public static bool IsInternal(string url) => url.StartsWith("brauzer://", StringComparison.OrdinalIgnoreCase);

    public static void Show(MainWindow w, BrowserTab t, string url)
    {
        url = url.TrimEnd('/').ToLowerInvariant();
        // Uzdevumu pārvaldnieks tagad ir atsevišķs logs
        if (url == "brauzer://tasks") { w.Dispatcher.BeginInvoke(w.OpenTaskManager); url = "brauzer://settings/saver"; }
        if (url == "brauzer://debug")
        {
            if (t.Page is not DebugPage) { (t.Page as IDisposable)?.Dispose(); t.Page = new DebugPage(w); }
            t.Title = L.T("Testēšanas rīki");
            t.Glyph = "\uEBE8";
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

