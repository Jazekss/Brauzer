using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Core;

namespace Brauzer;

/// <summary>
/// Lodziņi, ko lapa atver pati (window.open) un ar kuriem pēc tam sarunājas: «Pieteikties ar Google / Facebook» u.c.
/// Tie saglabā saikni ar lapu (window.opener), citādi pieteikšanās beidzas ar tukšu cilni.
/// </summary>
public partial class MainWindow
{
    static readonly Regex LoginUrl = new(@"(^|[/._?&=-])(o?auth2?|login|log-in|signin|sign-in|sso|connect|authorize|gsi|openid|saml)([/._?&=-]|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex FileUrl = new(@"\.(jpe?g|png|gif|webp|avif|bmp|svg|pdf)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>true – jauno logu apkalpo šeit; false – parasta cilne (saites, attēlu logi)</summary>
    bool OpenLinked(BrowserTab t, CoreWebView2NewWindowRequestedEventArgs e)
    {
        if (!e.IsUserInitiated) return false;
        var blank = IsBlank(e.Uri);
        var sized = e.WindowFeatures.HasSize;
        if (!blank)
        {
            if (!sized || !Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https") || FileUrl.IsMatch(u.AbsolutePath)) return false;
            var other = !Store.Site(u.Host).Equals(Store.Site(t.Host), StringComparison.OrdinalIgnoreCase);
            if (!other && !LoginUrl.IsMatch(u.PathAndQuery) && !LoginUrl.IsMatch(u.Host)) return false; // tās pašas vietnes logi (piem., attēli) – cilnē, kā līdz šim
        }
        e.Handled = true;
        _ = LinkAsync(t, e, e.GetDeferral(), sized);
        return true;
    }

    async Task LinkAsync(BrowserTab opener, CoreWebView2NewWindowRequestedEventArgs e, CoreWebView2Deferral def, bool window)
    {
        BrowserTab? n = null;
        try
        {
            if (window)
            {
                var f = e.WindowFeatures;
                n = new BrowserTab(opener.Incognito, "") { Secret = opener.Secret, Linked = true };
                ShowPopup(n, f.Width, f.Height);
            }
            else
            {
                n = OpenTab("", opener.Incognito, activate: false, index: Tabs.IndexOf(opener) is >= 0 and var i ? i + 1 : -1, group: opener.Group);
                n.Linked = true;
            }
            var ready = InitTabAsync(n);
            // WebView2 pabeidz ielādi tikai redzamā logā; Activate pats otrreiz nesāk
            if (!window) Activate(n, focus: false);
            await ready;
            if (n.Web.CoreWebView2 is not { } cw) throw new InvalidOperationException("WebView2");
            e.NewWindow = cw;
            if (n == cur || window) n.Web.Focus();
        }
        catch (Exception ex) { App.Log(ex); if (n != null) CloseTab(n); }
        finally { def.Complete(); }
    }

    /// <summary>Lodziņš ar vietnes adresi augšā – lai redzams, kur tiek ievadīta parole</summary>
    void ShowPopup(BrowserTab t, uint width, uint height)
    {
        var area = SystemParameters.WorkArea;
        var host = new TextBlock { FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(12, 8, 12, 8) };
        host.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        var box = new DockPanel();
        DockPanel.SetDock(host, Dock.Top);
        box.Children.Add(host);
        box.Children.Add(t.Frame);
        var w = new Window
        {
            Owner = this, Icon = Icon, Content = box, ShowInTaskbar = false, Title = "Brauzer", WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Width = Math.Clamp(width + 16.0, 420, Math.Max(420, area.Width - 40)), Height = Math.Clamp(height + 76.0, 460, Math.Max(460, area.Height - 40)), MinWidth = 320, MinHeight = 320,
        };
        w.SetResourceReference(Control.BackgroundProperty, "Bg");
        DarkTitle(w, Theme.IsDark || t.Incognito);
        void Show()
        {
            var u = t.Web.CoreWebView2?.Source ?? "";
            host.Text = Uri.TryCreate(u, UriKind.Absolute, out var x) && x.Host.Length > 0 ? (x.Scheme == "https" ? "🔒 " : L.T("Nav drošs savienojums") + " · ") + x.Host : L.T("Ielādē…");
            host.ToolTip = u;
        }
        Show();
        t.Web.CoreWebView2InitializationCompleted += (_, e) =>
        {
            if (!e.IsSuccess || t.Web.CoreWebView2 is not { } cw) return;
            cw.SourceChanged += (_, _) => Show();
            cw.DocumentTitleChanged += (_, _) => w.Title = cw.DocumentTitle.Length > 0 ? cw.DocumentTitle : "Brauzer";
        };
        t.Popup = w;
        w.Closed += (_, _) =>
        {
            offScripts.Remove(t);
            // pēc notikuma apstrādes: lodziņu bieži aizver pati lapa (window.close)
            Dispatcher.BeginInvoke(() => { try { t.Web.Dispose(); } catch (Exception ex) { App.Log(ex); } });
            if (IsLoaded) Activate();
        };
        w.Show();
    }

    /// <summary>
    /// WPF WebView2 vadīkla uz lapas window.close() pati aizver visu logu, kurā atrodas (Window.Close) – cilnē tas aizvērtu visu pārlūku.
    /// Noņem šo tās iekšējo apstrādātāju; cilni aizver CloseTab.
    /// </summary>
    static void KeepWindowOnClose(Microsoft.Web.WebView2.Wpf.WebView2 web, CoreWebView2 cw)
    {
        const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
        // apstrādātājs ir vadīklas iekšējā objektā (WebView2Base) vai pašā vadīklā
        for (var c = web.GetType(); c != null && c != typeof(object); c = c.BaseType)
            foreach (var o in c.GetFields(F).Where(f => f.FieldType.Name == "WebView2Base").Select(f => f.GetValue(web)).Append(web))
                if (o?.GetType().GetMethod("CoreWebView2_WindowCloseRequested", F) is { } m)
                {
                    cw.WindowCloseRequested -= (EventHandler<object>)Delegate.CreateDelegate(typeof(EventHandler<object>), o, m);
                    return;
                }
        App.Log(new MissingMethodException("WebView2.CoreWebView2_WindowCloseRequested")); // mainījusies WebView2 pakotne
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    /// <summary>Windows loga virsraksta josla tumšā krāsā</summary>
    internal static void DarkTitle(Window w, bool dark)
    {
        var h = new WindowInteropHelper(w).EnsureHandle();
        var v = dark ? 1 : 0;
        try { DwmSetWindowAttribute(h, 20, ref v, 4); } catch { }
    }

    // ---------- Kopēšana no paroles lauka ----------
    bool pwAtMenu;
    /// <summary>Iezīmētā (vai visa) aktīvā paroles lauka vērtība; citos laukos null – tajos kopē pats WebView2</summary>
    const string PwFieldJs = "(function(){var e=document.activeElement;if(!e||e.type!=='password'||!e.value)return null;var a=e.selectionStart,b=e.selectionEnd;return b>a?e.value.slice(a,b):e.value})()";

    async Task CopyPasswordFieldAsync(CoreWebView2 cw)
    {
        try
        {
            var s = System.Text.Json.JsonSerializer.Deserialize<string?>(await cw.ExecuteScriptAsync(PwFieldJs));
            if (string.IsNullOrEmpty(s)) return;
            var d = new DataObject();
            d.SetText(s);
            d.SetData("ExcludeClipboardContentFromMonitorProcessing", new System.IO.MemoryStream(new byte[4])); // nenonāk starpliktuves vēsturē (Win+V)
            Clipboard.SetDataObject(d, true);
            Toast(L.T("Parole nokopēta"));
        }
        catch (Exception ex) { App.Log(ex); }
    }
}
