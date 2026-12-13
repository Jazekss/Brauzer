using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;

namespace Brauzer;

/// <summary>
/// Elementu bloķētājs: lapā izvēlas elementu (pele iezīmē, klikšķis fiksē, ▲/▼ vai ritenis maina lielumu),
/// apstiprinot tas tiek paslēpts šajā vietnē arī turpmāk. Noteikumi – Iestatījumos (Privātums → Paslēptie elementi).
/// </summary>
public partial class MainWindow
{
    internal const string UnlockScroll = "::unlock-scroll";
    BrowserTab? pickerTab;
    readonly Dictionary<BrowserTab, string> hideScripts = new();

    static string? pickerJs;

    internal async void StartPicker()
    {
        var t = cur;
        if (t?.Web.CoreWebView2 == null || t.IsInternal || IsBlank(t.Url)) return;
        pickerJs ??= ReadScript("picker.js");
        if (pickerJs == null) return;
        pickerTab = t;
        ShowPickerBar(null, 0, false);
        await t.Web.CoreWebView2.ExecuteScriptAsync(pickerJs);
        t.Web.Focus();
    }

    internal void StopPicker()
    {
        if (pickerTab?.Web.CoreWebView2 is { } cw) _ = cw.ExecuteScriptAsync("window.__bzPick&&window.__bzPick.stop()");
        pickerTab = null;
        PromptBar.Visibility = Visibility.Collapsed; PromptBar.Child = null;
    }

    /// <summary>Ziņa no lapas: {t:'pick', sel, n, locked} vai {t:'pickx'}</summary>
    void OnPickMessage(BrowserTab t, JsonElement r, string kind)
    {
        if (t != pickerTab) return;
        if (kind == "pickx") { pickerTab = null; PromptBar.Visibility = Visibility.Collapsed; PromptBar.Child = null; return; }
        ShowPickerBar(r.TryGetProperty("sel", out var s) ? s.GetString() : null, r.TryGetProperty("n", out var n) ? n.GetInt32() : 0,
            r.TryGetProperty("locked", out var l) && l.GetBoolean());
    }

    void ShowPickerBar(string? sel, int n, bool locked)
    {
        promptTimer?.Stop();
        var row = new DockPanel { Margin = new Thickness(14, 6, 10, 6), LastChildFill = true };
        var ic = new TextBlock { Text = "\uEA18", FontFamily = (FontFamily)FindResource("Icons"), FontSize = 16, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        ic.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        row.Children.Add(ic);
        void Btn(string text, bool primary, bool enabled, Action a)
        {
            var b = PromptButton(text, primary);
            b.IsEnabled = enabled; b.Opacity = enabled ? 1 : 0.45;
            b.Click += (_, _) => a();
            DockPanel.SetDock(b, Dock.Right);
            row.Children.Add(b);
        }
        var cw = pickerTab?.Web.CoreWebView2;
        Btn(L.T("Paslēpt"), true, sel != null, ConfirmPicker);
        Btn(L.T("Atcelt"), false, true, StopPicker);
        Btn(L.T("▼ Mazāks"), false, sel != null, () => _ = cw?.ExecuteScriptAsync("window.__bzPick&&window.__bzPick.down()"));
        Btn(L.T("▲ Lielāks"), false, sel != null, () => _ = cw?.ExecuteScriptAsync("window.__bzPick&&window.__bzPick.up()"));
        var txt = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        txt.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        if (sel == null) txt.Inlines.Add(new System.Windows.Documents.Run(L.T("Norādi ar peli elementu, ko paslēpt, un uzklikšķini. Esc – atcelt.")));
        else
        {
            txt.Inlines.Add(new System.Windows.Documents.Run(sel) { FontFamily = new FontFamily("Consolas"), FontSize = 12.5 });
            txt.Inlines.Add(new System.Windows.Documents.Run("   " + (n == 1 ? L.T("Atbilst 1 elements") : L.T("Atbilst {0} elementi", n))
                + (locked ? "" : "  ·  " + L.T("klikšķis – izvēlēties"))) { Foreground = (Brush)FindResource("Dim") });
        }
        row.Children.Add(txt);
        PromptBar.Child = row;
        PromptBar.Visibility = Visibility.Visible;
    }

    async void ConfirmPicker()
    {
        var t = pickerTab;
        pickerTab = null;
        PromptBar.Visibility = Visibility.Collapsed; PromptBar.Child = null;
        if (t?.Web.CoreWebView2 is not { } cw) return;
        var res = await cw.ExecuteScriptAsync("window.__bzPick?window.__bzPick.done():''");
        try
        {
            var str = JsonSerializer.Deserialize<string>(res);
            if (string.IsNullOrEmpty(str)) return;
            using var doc = JsonDocument.Parse(str);
            var sel = doc.RootElement.GetProperty("sel").GetString();
            if (string.IsNullOrWhiteSpace(sel)) return;
            var host = t.Host.StartsWith("www.") ? t.Host[4..] : t.Host;
            if (host.Length == 0) return;
            if (!S.HideRules.TryGetValue(host, out var list)) S.HideRules[host] = list = new();
            if (!list.Contains(sel)) list.Add(sel);
            if (doc.RootElement.TryGetProperty("big", out var big) && big.GetBoolean() && !list.Contains(UnlockScroll)) list.Add(UnlockScroll);
            S.Save();
            await RefreshHideScriptsAsync();
            Toast(L.T("Paslēpts vietnē {0}. Noteikumus var dzēst Iestatījumos → Privātums.", host));
        }
        catch (Exception ex) { App.Log(ex); }
    }

    /// <summary>Šīs lapas paslēptie elementi (vietne un tās "vecāki")</summary>
    internal List<(string Host, string Sel)> HiddenHere(BrowserTab t)
    {
        var h = t.Host; var res = new List<(string, string)>();
        if (h.Length == 0) return res;
        foreach (var (k, list) in S.HideRules)
            if (h == k || h.EndsWith("." + k))
                res.AddRange(list.Where(x => x != UnlockScroll).Select(x => (k, x)));
        return res;
    }

    /// <summary>Noņem noteikumu (ja vietnei vairs nav neviena, arī ritināšanas atbloķēšanu) un pārlādē lapu</summary>
    internal static async Task UnhideAsync(string host, string? sel, BrowserTab? reload)
    {
        var S = App.S;
        if (!S.HideRules.TryGetValue(host, out var list)) return;
        if (sel != null) list.Remove(sel);
        if (sel == null || list.All(x => x == UnlockScroll)) S.HideRules.Remove(host);
        S.Save();
        await RefreshHideScriptsAsync();
        reload?.Web.CoreWebView2?.Reload();
    }

    // ---------- Paslēpto elementu labošana lapā ----------
    readonly HashSet<BrowserTab> pendingHideEdit = new();
    static string? blockEditJs;

    /// <summary>Atver vietni jaunā cilnē un, kad tā ielādēta, rāda paslēptos elementus labošanai</summary>
    internal void EditHiddenOnSite(string host)
    {
        var t = OpenTab("https://" + host + "/");
        pendingHideEdit.Add(t);
    }

    internal async Task RunHideEditorAsync(BrowserTab t)
    {
        var cw = t.Web.CoreWebView2;
        if (cw == null) return;
        var rules = HiddenHere(t);
        blockEditJs ??= ReadScript("blockedit.js");
        if (blockEditJs == null) return;
        if (rules.Count == 0) { Toast(L.T("Šajā lapā nav paslēptu elementu")); return; }
        var texts = new Dictionary<string, string>
        {
            ["info"] = L.T("Paslēpti: {0} · atzīmē, kurus rādīt atkal"),
            ["none"] = L.T("Paslēptie elementi šajā lapā neparādās"),
            ["show"] = L.T("Rādīt atzīmētos ({0})"),
            ["close"] = L.T("Gatavs"),
        };
        var json = JsonSerializer.Serialize(rules.Select(r => new { h = r.Host, s = r.Sel }));
        await cw.ExecuteScriptAsync(blockEditJs + ";window.__bzEdit&&window.__bzEdit.start(" + json + "," + JsonSerializer.Serialize(texts) + ")");
    }

    /// <summary>Ziņa no labošanas: {t:'unhide', rules:[{h,s}]}</summary>
    async void OnUnhideMessage(BrowserTab t, JsonElement r)
    {
        if (!r.TryGetProperty("rules", out var arr)) return;
        // JsonDocument tiek atbrīvots pēc pirmā await – nolasa visu uzreiz
        var items = arr.EnumerateArray().Select(x => (H: x.GetProperty("h").GetString(), S: x.GetProperty("s").GetString()))
            .Where(x => x.H != null && x.S != null).ToList();
        var n = 0;
        foreach (var (h, sel) in items) { await UnhideAsync(h!, sel!, null); n++; }
        if (n > 0) { t.Web.CoreWebView2?.Reload(); Toast(L.T("Elements atkal redzams")); }
    }

    static string HideScript()
    {
        var json = JsonSerializer.Serialize(App.S.HideRules);
        return "(function(){var R=" + json + ";var h=location.hostname,c=[];for(var k in R){if(h===k||h.endsWith('.'+k)){R[k].forEach(function(s){c.push(s==='" + UnlockScroll +
               "'?'html,body{overflow:auto!important}':s+'{display:none!important}')})}}if(!c.length)return;" +
               "function add(){var p=document.head||document.documentElement;if(!p){setTimeout(add,0);return}var st=document.createElement('style');st.setAttribute('data-bz-hide','');st.textContent=c.join('\\n');p.appendChild(st)}add()})();";
    }

    internal async Task UpdateHideScriptAsync(BrowserTab t)
    {
        var cw = t.Web.CoreWebView2;
        if (cw == null) return;
        try
        {
            if (hideScripts.TryGetValue(t, out var old)) cw.RemoveScriptToExecuteOnDocumentCreated(old);
            hideScripts[t] = await cw.AddScriptToExecuteOnDocumentCreatedAsync(HideScript());
        }
        catch { }
    }

    internal static async Task RefreshHideScriptsAsync()
    {
        foreach (var w in App.Windows)
            foreach (var t in w.Tabs.Concat(w.otherTabs).ToList())
                await w.UpdateHideScriptAsync(t);
    }
}
