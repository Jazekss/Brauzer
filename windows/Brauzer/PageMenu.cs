using Microsoft.Web.WebView2.Core;

namespace Brauzer;

public partial class MainWindow
{
    /// <summary>
    /// Lapas labā klikšķa izvēlne: noņem "Copy link to highlight" un "More tools", pievieno Brauzer punktus
    /// (Note+ / AniSprite – tikai ja tās ir datorā), "Inspect" – pašās beigās.
    /// </summary>
    void BuildPageMenu(BrowserTab t, CoreWebView2 cw, CoreWebView2ContextMenuRequestedEventArgs e)
    {
        var env = cw.Environment;
        var items = e.MenuItems;
        CoreWebView2ContextMenuItem? inspect = null;
        for (int i = items.Count - 1; i >= 0; i--)
        {
            var n = items[i].Name;
            if (n is "copyLinkToHighlight" or "moreTools") items.RemoveAt(i);
            else if (n == "inspectElement") { inspect = items[i]; items.RemoveAt(i); }
        }
        CoreWebView2ContextMenuItem Cmd(string text, Action a)
        {
            var it = env.CreateContextMenuItem(text, null, CoreWebView2ContextMenuItemKind.Command);
            it.CustomItemSelected += (_, _) => Dispatcher.BeginInvoke(a);
            return it;
        }
        void Sep() { if (items.Count > 0 && items[^1].Kind != CoreWebView2ContextMenuItemKind.Separator) items.Add(env.CreateContextMenuItem("", null, CoreWebView2ContextMenuItemKind.Separator)); }

        var tg = e.ContextMenuTarget;
        var page = tg.PageUri ?? t.Url;
        var title = t.Title;

        // Sūtīt uz manām lietotnēm
        var send = new List<CoreWebView2ContextMenuItem>();
        if (Inbox.Has(Inbox.NotePlus))
        {
            if (tg.HasSelection && tg.SelectionText.Trim().Length > 0)
            {
                var txt = tg.SelectionText;
                send.Add(Cmd(L.T("Nosūtīt uz Note+"), () => SendNote(title, txt, page)));
            }
            else if (tg.HasLinkUri)
            {
                var link = tg.LinkUri; var lt = tg.HasLinkText ? tg.LinkText : link;
                send.Add(Cmd(L.T("Nosūtīt saiti uz Note+"), () => SendNote(lt, link, link)));
            }
            else if (tg.Kind == CoreWebView2ContextMenuTargetKind.Page)
                send.Add(Cmd(L.T("Nosūtīt lapu uz Note+"), () => SendNote(title, page, page)));
        }
        if (tg.Kind == CoreWebView2ContextMenuTargetKind.Image && tg.HasSourceUri && Inbox.Has(Inbox.AniSprite))
        {
            var src = tg.SourceUri;
            send.Add(Cmd(L.T("Nosūtīt attēlu uz AniSprite"), async () =>
            {
                try { await Inbox.SendImageAsync(Inbox.AniSprite, src, page, title); Toast(L.T("Attēls nosūtīts uz {0}", "AniSprite")); }
                catch (Exception ex) { App.Log(ex); Toast(L.T("Neizdevās nosūtīt: {0}", ex.Message)); }
            }));
        }
        if (Sync.On && !t.Secret && !t.Incognito)
        {
            if (tg.HasLinkUri)
            {
                var link = tg.LinkUri; var lt = tg.HasLinkText ? tg.LinkText : link;
                send.Add(Cmd(L.T("Sūtīt saiti uz telefonu"), () => SendToPhone("tab", lt, "", link)));
            }
            else if (tg.Kind == CoreWebView2ContextMenuTargetKind.Page && !tg.HasSelection)
                send.Add(Cmd(L.T("Sūtīt lapu uz telefonu"), () => SendToPhone("tab", title, "", page)));
        }
        if (send.Count > 0) { Sep(); foreach (var s in send) items.Add(s); }

        Sep();
        items.Add(Cmd(L.T("Bloķēt elementu"), () => { if (cur == t) StartPicker(); }));
        items.Add(Cmd(L.T("Kopīgot ar QR kodu"), () => { if (cur == t) ShareQr(t); }));
        items.Add(Cmd(L.T("Izstrādātāja rīki"), () => { if (cur == t) _ = ToggleDevBoxAsync(t); }));
        if (inspect != null) { Sep(); items.Add(inspect); }
    }

    async void SendToPhone(string app, string title, string text, string url)
    {
        var ok = await Sync.SendAsync("android", app, title, text, url);
        Toast(ok ? L.T("Nosūtīts uz telefonu") : L.T("Neizdevās nosūtīt: {0}", Sync.LastError));
    }

    void SendNote(string title, string text, string url)
    {
        try { Inbox.SendText(Inbox.NotePlus, title, text, url); Toast(L.T("Pievienots lietotnē {0}", "Note+")); }
        catch (Exception ex) { App.Log(ex); Toast(L.T("Neizdevās nosūtīt: {0}", ex.Message)); }
    }
}
