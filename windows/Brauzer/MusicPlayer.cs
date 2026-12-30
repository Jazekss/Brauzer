using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Brauzer;

/// <summary>Mūzikas atskaņotājs jaunajai cilnei: Spotify / SoundCloud iegultais atskaņotājs savā logā, ko var paslēpt – skan tālāk arī
/// citā cilnē, minimizētā Brauzer un ar bloķētu ekrānu. WebView2 izveido tikai atskaņojot un pilnībā atbrīvo, nospiežot «Beigt».</summary>
static class MusicPlayer
{
    static Window? win;
    static WebView2? web;
    static string id = "", name = "", service = "";
    static bool on, closing;

    /// <summary>Lapas adrese pakalpojumā; null – nederīgs ieraksts</summary>
    internal static string? Page(string service, string id) =>
        service == "spotify" && Regex.IsMatch(id, @"^(playlist|album|track|artist|show|episode)/\w{10,40}$") ? "https://open.spotify.com/" + id :
        service == "soundcloud" && Regex.IsMatch(id, @"^https://((www|m|on)\.)?soundcloud\.com/[\w./%~-]+$") ? id : null;

    /// <summary>Tumšajai tēmai: SoundCloud atskaņotājam sava tumšā izskata nav – apgriež krāsas, vāku attēlus atstājot īstus</summary>
    static readonly string DarkJs = "if(location.hostname==='w.soundcloud.com'){var s=document.createElement('style');s.textContent=" + JsonSerializer.Serialize(DarkCss) + ";(document.head||document.documentElement).appendChild(s)}";
    const string DarkCss = "html{filter:invert(.9) hue-rotate(180deg)!important;background:#fff!important}img,video,[style*='background-image']{filter:invert(1) hue-rotate(180deg)!important}";

    static string Embed(string service, string page) => service == "spotify"
        ? page.Replace("spotify.com/", "spotify.com/embed/") + (Theme.IsDark ? "?theme=0" : "")
        : "https://w.soundcloud.com/player/?url=" + Uri.EscapeDataString(page) + "&auto_play=true&visual=false&show_teaser=false";

    internal static JsonObject? State() => win == null ? null : new JsonObject { ["id"] = id, ["on"] = on };

    static void Changed()
    {
        StartPage.Push(new JsonObject { ["mu"] = State() });
        foreach (var w in App.Windows)
        {
            w.PlayerBtn.Visibility = win != null && !w.SecretMode && !w.IncognitoWindow ? Visibility.Visible : Visibility.Collapsed;
            w.PlayerBtn.ToolTip = L.T("Mūzika") + ": " + name;
        }
    }

    internal static async void Play(MainWindow owner, string svc, string item, string title)
    {
        if (Page(svc, item) is not { } page) return;
        try
        {
            (service, id, name, on) = (svc, item, title, false);
            if (win == null) Create(owner);
            win!.Title = title + " – Brauzer";
            MainWindow.DarkTitle(win, Theme.IsDark);
            Changed();
            var my = web!;
            if (my.CoreWebView2 == null) await my.EnsureCoreWebView2Async(await App.EnvAsync(), await OptionsAsync());
            if (my != web || id != item) return;
            my.CoreWebView2!.Navigate(Embed(svc, page));
        }
        catch (Exception ex) { App.Log(ex); Stop(); }
    }

    static async Task<CoreWebView2ControllerOptions> OptionsAsync()
    {
        var o = (await App.EnvAsync()).CreateCoreWebView2ControllerOptions();
        o.ProfileName = "Default"; // tā pati pieteikšanās Spotify, kas parastajās cilnēs
        return o;
    }

    static void Create(MainWindow owner)
    {
        web = new WebView2 { DefaultBackgroundColor = Theme.IsDark ? System.Drawing.Color.FromArgb(24, 24, 28) : System.Drawing.Color.White };
        web.CoreWebView2InitializationCompleted += (_, e) =>
        {
            if (!e.IsSuccess || web?.CoreWebView2 is not { } cw) return;
            cw.IsMuted = Environment.GetEnvironmentVariable("BRAUZER_DATA") is { Length: > 0 }; // testos klusumā
            cw.IsDocumentPlayingAudioChanged += (_, _) => { on = cw.IsDocumentPlayingAudio; Changed(); };
            cw.NewWindowRequested += (_, n) => { n.Handled = true; if (n.Uri.StartsWith("https://")) (App.LastActive ?? App.Windows.LastOrDefault())?.OpenTab(n.Uri); };
            cw.DOMContentLoaded += (_, _) => { if (Theme.IsDark) _ = cw.ExecuteScriptAsync("(function(){" + DarkJs + "})()"); };
            cw.NavigationCompleted += (_, n) => { if (n.IsSuccess) AutoStart(web!, id); };
        };
        win = new Window
        {
            Width = 420, Height = 440, MinWidth = 320, MinHeight = 200, Content = web, WindowStartupLocation = WindowStartupLocation.Manual,
            Left = owner.Left + Math.Max(0, owner.ActualWidth - 450), Top = owner.Top + Math.Max(0, owner.ActualHeight - 470), Icon = owner.Icon, ShowActivated = false,
        };
        win.SetResourceReference(Control.BackgroundProperty, "Bg");
        // «X» tikai paslēpj – mūzika skan tālāk; pavisam aptur «Beigt» jaunajā cilnē
        win.Closing += (_, e) => { if (closing) return; e.Cancel = true; HideWindow(); };
        win.Show();
    }

    static bool told;
    static void HideWindow()
    {
        if (win == null) return;
        if (!on) { win.Dispatcher.BeginInvoke(Stop); return; } // pēc Closing – loga aizvēršanas laikā to vēlreiz aizvērt nedrīkst
        win.Hide();
        if (told) return;
        told = true;
        (App.LastActive ?? App.Windows.LastOrDefault())?.Toast(L.T("Mūzika skan tālāk. Atskaņotāju atver ar nots pogu augšā."));
    }

    /// <summary>Nospiež atskaņotāja «Play»: lietotājs to jau izdarīja jaunajā cilnē, bet pārlūks prasa klikšķi arī šajā lapā.
    /// Atkārto tikai tad, ja poga pēc nospiešanas nav mainījusies (lapa vēl nebija gatava) – citādi pati nopauzētu.</summary>
    static async void AutoStart(WebView2 w, string item)
    {
        bool Current() => w == web && item == id && !on;
        for (var i = 0; i < 5 && Current(); i++)
        {
            await Task.Delay(900);
            if (!Current()) return;
            var before = await Button(w, click: false);
            if (before.Length == 0) continue;
            await Button(w, click: true);
            await Task.Delay(1500);
            if (!Current() || await Button(w, click: false) != before) return;
        }
    }

    /// <summary>Atskaņošanas pogas stāvoklis (uzraksts un izskats); click – arī nospiež</summary>
    static async Task<string> Button(WebView2 w, bool click)
    {
        var js = "(function(){var b=document.querySelector('[data-testid=play-pause-button],.playButton');if(!b||b.disabled)return '';"
            + (click ? "b.click();" : "") + "return (b.getAttribute('aria-label')||'')+'|'+b.title+'|'+b.className})()";
        try
        {
            var r = await w.CoreWebView2.CallDevToolsProtocolMethodAsync("Runtime.evaluate", JsonSerializer.Serialize(new { expression = js, userGesture = true, returnByValue = true }));
            using var d = JsonDocument.Parse(r);
            return d.RootElement.GetProperty("result").TryGetProperty("value", out var v) ? v.GetString() ?? "" : "";
        }
        catch { return ""; }
    }

    internal static async void Toggle() { if (web?.CoreWebView2 != null) await Button(web, click: true); }

    internal static void ShowWindow(MainWindow owner)
    {
        if (win == null) return;
        if (win.IsVisible && win.WindowState != WindowState.Minimized) { win.Activate(); return; }
        win.Show(); win.WindowState = WindowState.Normal; win.Activate();
    }

    internal static void Stop()
    {
        if (win == null) return;
        var (w, b) = (win, web);
        (win, web, on, id) = (null, null, false, "");
        closing = true;
        try { w.Close(); b?.Dispose(); } catch (Exception ex) { App.Log(ex); }
        closing = false;
        Changed();
    }
}
