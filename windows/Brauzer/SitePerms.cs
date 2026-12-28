using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Web.WebView2.Core;

namespace Brauzer;

/// <summary>Vietņu atļaujas: jautā, atceras un ļauj mainīt vietnes panelī (slēdzene adreses joslā)</summary>
public partial class MainWindow
{
    static readonly (CoreWebView2PermissionKind Kind, string Id, string Title, bool Always)[] PermKinds =
    {
        (CoreWebView2PermissionKind.Geolocation, "geo", "Atrašanās vieta", true),
        (CoreWebView2PermissionKind.Camera, "cam", "Kamera", true),
        (CoreWebView2PermissionKind.Microphone, "mic", "Mikrofons", true),
        (CoreWebView2PermissionKind.Notifications, "notif", "Paziņojumi", false),
        (CoreWebView2PermissionKind.ClipboardRead, "clip", "Starpliktuves lasīšana", false),
        (CoreWebView2PermissionKind.MultipleAutomaticDownloads, "dls", "Vairāku failu lejupielāde", false),
        (CoreWebView2PermissionKind.FileReadWrite, "files", "Failu labošana datorā", false),
        (CoreWebView2PermissionKind.OtherSensors, "sens", "Kustību sensori", false),
        (CoreWebView2PermissionKind.LocalFonts, "fonts", "Datora fonti", false),
        (CoreWebView2PermissionKind.MidiSystemExclusiveMessages, "midi", "Mūzikas ierīces (MIDI)", false),
        (CoreWebView2PermissionKind.WindowManagement, "win", "Logu izvietošana ekrānos", false),
    };

    static bool? GetPerm(string site, string id, bool secret) => (secret ? Store.SecretPerms(site) : App.S.SitePerms.GetValueOrDefault(site))?.TryGetValue(id, out var v) == true ? v : null;

    static void SetPerm(string site, string id, bool secret, bool? v)
    {
        var d = (secret ? Store.SecretPerms(site) : App.S.SitePerms.GetValueOrDefault(site)) ?? new();
        if (v is { } b) d[id] = b; else d.Remove(id);
        if (secret) { Store.SetSecretPerms(site, d); return; }
        if (d.Count > 0) App.S.SitePerms[site] = d; else App.S.SitePerms.Remove(site);
        App.S.Save();
    }

    void OnPermission(BrowserTab t, CoreWebView2PermissionRequestedEventArgs e)
    {
        var k = PermKinds.FirstOrDefault(x => x.Kind == e.PermissionKind);
        if (k.Id == null || !Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) || u.Host.Length == 0) return; // pārējām – WebView2 noklusējums
        var site = SiteStats.Key(u.Host);
        e.Handled = true;
        e.SavesInProfile = false; // izvēli glabā pats Brauzer, lai to var redzēt un mainīt
        void Set(bool ok) => e.State = ok ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
        var known = t.Perms.TryGetValue(site + " " + k.Id, out var once) ? once : t.Incognito ? null : GetPerm(site, k.Id, t.Secret);
        if (known is { } v) { Set(v); if (v) _ = CheckWindowsAccess(k.Id); return; }
        var d = e.GetDeferral();
        // WebView2 notikuma laikā logus nerāda – jautā tūlīt pēc tā
        Dispatcher.BeginInvoke(() =>
        {
            void Finish(bool ok) { try { Set(ok); d.Complete(); } catch (Exception ex) { App.Log(ex); } } // lapa pa to laiku var būt aizvērta
            if (t != cur) { Finish(false); return; }
            // kameru un mikrofonu videozvanam vietne prasa reizē – viens jautājums par abiem
            if (permAsk is { } a && a.Tab == t && a.Site == site) a.Items.Add((k.Id, k.Title, Finish));
            else { EndBar(); permAsk = (t, site, new() { (k.Id, k.Title, Finish) }); }
            ShowPermAsk();
        });
    }

    (BrowserTab Tab, string Site, List<(string Id, string Title, Action<bool> Finish)> Items)? permAsk;

    void ShowPermAsk()
    {
        if (permAsk is not { } a) return;
        void Answer(bool ok, bool keep)
        {
            permAsk = null;
            foreach (var x in a.Items)
            {
                if (keep) SetPerm(a.Site, x.Id, a.Tab.Secret, ok); else if (ok) a.Tab.Perms[a.Site + " " + x.Id] = true;
                x.Finish(ok);
                if (ok) _ = CheckWindowsAccess(x.Id);
            }
            if (!ok && keep) Toast(L.T("Bloķēts. To var mainīt, uzklikšķinot uz ikonas adreses joslā."));
        }
        var inc = a.Tab.Incognito;
        var btns = new List<(string, bool, Action)> { (inc ? L.T("Neatļaut") : L.T("Bloķēt"), false, () => Answer(false, !inc)) };
        if (!inc) btns.Add((L.T("Tikai šoreiz"), false, () => Answer(true, false)));
        btns.Add((L.T("Atļaut"), true, () => Answer(true, !inc)));
        barClosed = null; // tas pats jautājums papildināts, nevis atcelts
        ShowBar(a.Items[0].Id switch { "geo" => "\uE81D", "cam" => "\uE722", "mic" => "\uE720", "notif" => "\uEA8F", _ => "\uE8D7" },
            L.T("Vietne {0} lūdz piekļuvi", a.Site) + ": " + string.Join(", ", a.Items.Select(x => L.T(x.Title))), "", btns.ToArray());
        promptTimer?.Stop(); // atbildi gaida, cik vajag
        barClosed = () => Answer(false, false);
    }

    /// <summary>Vietnei atļauts, bet pati Windows to neļauj – pasaka un atver īsto iestatījumu</summary>
    async Task CheckWindowsAccess(string id)
    {
        try
        {
            if (id == "geo")
            {
                if (await Windows.Devices.Geolocation.Geolocator.RequestAccessAsync() == Windows.Devices.Geolocation.GeolocationAccessStatus.Allowed) return;
            }
            else if (id is "cam" or "mic")
            {
                var cls = id == "cam" ? Windows.Devices.Enumeration.DeviceClass.VideoCapture : Windows.Devices.Enumeration.DeviceClass.AudioCapture;
                var st = Windows.Devices.Enumeration.DeviceAccessInformation.CreateFromDeviceClass(cls).CurrentStatus;
                if (st is not (Windows.Devices.Enumeration.DeviceAccessStatus.DeniedByUser or Windows.Devices.Enumeration.DeviceAccessStatus.DeniedBySystem)) return;
            }
            else return;
        }
        catch (Exception ex) { App.Log(ex); return; }
        ShowBar("\uE7BA", L.T("Windows neļauj programmām lietot: {0}", L.T(PermKinds.First(x => x.Id == id).Title)), "",
            (L.T("Atvērt Windows iestatījumus"), true, () =>
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:privacy-" + id switch { "geo" => "location", "cam" => "webcam", _ => "microphone" }) { UseShellExecute = true }); } catch { }
            }));
    }

    /// <summary>Vietnes panelis: atļaujas, saglabātās paroles un dati</summary>
    internal void ShowSitePanel(string host, bool secret, BrowserTab? t, UIElement anchor)
    {
        var site = SiteStats.Key(host);
        var root = PanelRoot(out var p);
        Popup? pop = null;
        void Close() { if (pop != null) pop.IsOpen = false; }
        p.Children.Add(UI.Text(site, 15, "Text", FontWeights.SemiBold));
        void Head(string s) => p.Children.Add(UI.Text(s, 12, "Dim", FontWeights.SemiBold, margin: new Thickness(0, 14, 0, 4)));

        Head(L.T("Atļaujas"));
        foreach (var k in PermKinds)
        {
            var v = GetPerm(site, k.Id, secret);
            if (v == null && !k.Always) continue;
            var g = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var name = UI.Text(L.T(k.Title), 13); name.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(name);
            string Label(bool? x) => x switch { null => L.T("Jautāt"), true => L.T("Atļauts"), _ => L.T("Bloķēts") };
            Button b = null!;
            // klikšķis: Jautāt → Atļauts → Bloķēts
            b = UI.Button(Label(v), () =>
            {
                v = v switch { null => true, true => false, _ => null };
                SetPerm(site, k.Id, secret, v); t?.Perms.Remove(site + " " + k.Id);
                b.Content = Label(v);
            });
            b.Content = Label(v); b.MinWidth = 90; b.ToolTip = L.T("Klikšķini, lai mainītu");
            System.Windows.Automation.AutomationProperties.SetName(b, L.T(k.Title));
            Grid.SetColumn(b, 1); g.Children.Add(b);
            p.Children.Add(g);
        }

        Head(L.T("Paroles"));
        var creds = Store.PasswordsFor(host, secret).Concat(Store.RelatedPasswords(host, secret)).Distinct().ToList();
        if (creds.Count == 0) p.Children.Add(UI.Text(L.T("Šai vietnei paroļu nav"), 13, "Dim"));
        foreach (var c in creds.Take(8))
        {
            var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var n = UI.Text(c.User.Length > 0 ? c.User : L.T("(bez lietotājvārda)"), 13); n.TextTrimming = TextTrimming.CharacterEllipsis; n.VerticalAlignment = VerticalAlignment.Center; n.ToolTip = c.Host;
            g.Children.Add(n);
            var ed = UI.Button(L.T("Labot"), async () => { Close(); await EditCredentialAsync(c); });
            Grid.SetColumn(ed, 1); g.Children.Add(ed);
            p.Children.Add(g);
        }

        if (t?.Web.CoreWebView2 is { } cw)
        {
            Head(L.T("Vietnes dati"));
            var del = UI.HoldButton(L.T("Dzēst sīkdatnes un datus"), async () =>
            {
                Close();
                try
                {
                    foreach (var h in new[] { host, site, "www." + site }.Distinct())
                    {
                        foreach (var ck in await cw.CookieManager.GetCookiesAsync("https://" + h + "/")) cw.CookieManager.DeleteCookie(ck);
                        await cw.CallDevToolsProtocolMethodAsync("Storage.clearDataForOrigin", JsonSerializer.Serialize(new { origin = "https://" + h, storageTypes = "all" }));
                    }
                    Toast(L.T("Vietnes dati izdzēsti")); cw.Reload();
                }
                catch (Exception ex) { App.Log(ex); }
            });
            del.HorizontalAlignment = HorizontalAlignment.Left;
            p.Children.Add(del);
            p.Children.Add(UI.Text(L.T("Tevi šajā vietnē atteiks no konta."), 12, "Dim", margin: new Thickness(0, 4, 0, 0)));
        }
        pop = MakeFlyout(root, anchor);
        pop.HorizontalOffset = -14;
        pop.IsOpen = true;
    }
}
