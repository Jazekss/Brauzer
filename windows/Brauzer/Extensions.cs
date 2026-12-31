using System.ComponentModel;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;

namespace Brauzer;

/// <summary>Paplašinājums sarakstā (iebūvētais vai lietotāja pievienotais Chrome paplašinājums)</summary>
public class ExtInfo : INotifyPropertyChanged
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Short { get; init; } = "";
    public string Long { get; init; } = "";
    public string Glyph { get; init; } = "";
    public Brush Tint { get; init; } = Brushes.Gray;
    public ImageSource? Image { get; init; }
    /// <summary>Vienkāršā ikona: neitrāls fons, ikona teksta krāsā (iestatījums "Krāsainas paplašinājumu ikonas" izslēgts)</summary>
    public bool Plain { get; init; }
    public string Version { get; init; } = "";
    public bool BuiltIn { get; init; }
    public bool Removable => !BuiltIn;
    /// <summary>Glabājas šifrēti (VaultExt), savs slēdzis; iestatījumos netiek ierakstīts</summary>
    public bool Vault { get; init; }
    /// <summary>Lietojamie (ar savu logu) – var piespraust; fona (bloķētājs, sīkdatnes, logi) – ne</summary>
    public bool Pinnable => !Vault && (!BuiltIn || Id == "passwords");
    /// <summary>Lietotāja paplašinājumu var piespraust rīkjoslā</summary>
    public bool Pinned => App.S.PinnedExts.Contains(Id);
    public string PinGlyph => Pinned ? "\uE841" : "\uE718";
    /// <summary>Kurš režīms rādīts (sarakstā pie pogas – tās cilnes režīms)</summary>
    public bool ForIncognito { get; init; }
    /// <summary>Inkognito režīmā nav pieejams (paroles)</summary>
    public bool NoIncognito { get; init; }
    public bool On => Vault ? VaultExt.IsOn(Id) : ForIncognito ? App.S.ExtOn(Id, true) : App.S.ExtOn(Id, false);
    public bool OnNormal => App.S.ExtOn(Id, false);
    public bool OnIncognito => App.S.ExtOn(Id, true);
    public string Badge => BuiltIn ? "   " + L.T("iebūvēts") : Version.Length > 0 ? "   v" + Version : "";
    public void Changed() { PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null)); }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public static class Extensions
{
    static Settings S => App.S;
    public static string Dir => Path.Combine(Settings.Root, "extensions");

    static readonly (string Id, string Name, string Short, string Long, string Glyph, string Tint, bool NoInc)[] BuiltIns =
    {
        ("adblock", "Reklāmu un izsekotāju bloķētājs", "Bloķē reklāmas un izsekotājus",
            "Izmanto EasyList un EasyPrivacy sarakstus (atjaunojas reizi nedēļā). Bloķēto pieprasījumu skaitu rāda adreses joslā. Pašas vietnes saturu neaiztiek.", "", "#1A8CFF", false),
        ("cookies", "Sīkdatņu logu apstiprinātājs", "Sīkdatņu paziņojumos izvēlas «Apstiprināt visu»",
            "Sīkdatņu un privātuma paziņojumus pats apstiprina, lai lapa strādā pareizi. Vecuma apstiprinājuma (18+) logus neaiztiek.", "", "#F2A93B", false),
        ("popups", "Uznirstošo logu aizvērējs", "Aizver logus, kas aizsedz lapu",
            "Paslēpj abonēšanas, reklāmas un «atslēdz bloķētāju» logus, kas aizsedz lielāko lapas daļu. Video un vecuma apstiprinājumus neaiztiek.", "", "#B36BF2", false),
        ("passwords", "Paroļu pārvaldnieks", "Saglabā un aizpilda paroles",
            "Piedāvā saglabāt paroli pēc pieteikšanās un nākamreiz to aizpilda. Paroles glabājas šifrētas ar Windows DPAPI – tās var atšifrēt tikai tavs Windows lietotājs. Inkognito režīmā tikai aizpilda, jaunas nesaglabā.", "", "#3FBF7F", false),
        ("media", "Satura lejupielādētājs", "Atrod lapā audio un video failus",
            "Atrod lapā audio un video failus (arī HLS straumes) un rāda tos adreses joslā, lai varētu lejupielādēt. YouTube un līdzīgu vietņu video atver lejupielādes servisā. DRM aizsargātu saturu (Netflix, Spotify) nelejupielādē.", "", "#E5484D", false),
        ("ytdl", "YouTube lejupielādes poga", "Poga «Lejupielādēt» pie Patīk/Nepatīk",
            "YouTube video lapā blakus Patīk/Nepatīk (YouTube pašas lejupielādes pogas vietā) ieliek pogu «Lejupielādēt»: video izvēlētajā kvalitātē vai MP3 mūzikai. Kad lejupielāde ir pieejama, poga iekrāsojas un dažas reizes pamirgo. Ja YouTube tiešu lejupielādi neļauj, piedāvā lejupielādes servisu jaunā cilnē.", "\uE896", "#FF4E45", false),
    };

    public static List<ExtInfo> All(bool incognito, bool vault = false)
    {
        var list = BuiltIns.Select(b => new ExtInfo
        {
            Id = b.Id, Name = L.T(b.Name), Short = L.T(b.Short), Long = L.T(b.Long), Glyph = b.Glyph,
            Tint = new SolidColorBrush((Color)ColorConverter.ConvertFromString(b.Tint)), BuiltIn = true, ForIncognito = incognito, NoIncognito = b.NoInc, Plain = !S.ExtIconsColor,
        }).ToList();
        foreach (var (id, e) in S.Exts.Where(x => x.Value.Path.Length > 0).OrderBy(x => x.Value.Name))
        {
            var g = S.ExtIconsColor ? "" : GlyphOf(e.Path);
            list.Add(new ExtInfo
            {
                Id = id, Name = e.Name, Short = e.Description, Long = e.Description, Version = e.Version, Glyph = g.Length > 0 ? g : "",
                Tint = new SolidColorBrush(Color.FromRgb(0x5A, 0x5F, 0x6A)), Image = g.Length > 0 ? null : IconFor(e.Path), ForIncognito = incognito, Plain = !S.ExtIconsColor,
            });
        }
        if (vault) foreach (var e in VaultExt.All)
            list.Add(new ExtInfo { Id = e.Id, Name = e.Name, Short = e.Description, Long = e.Description, Version = e.Version, Glyph = e.Glyph.Length == 1 ? e.Glyph : "\uEA86", Tint = new SolidColorBrush(Color.FromRgb(0x5A, 0x5F, 0x6A)), Vault = true, Plain = !S.ExtIconsColor });
        return list;
    }

    /// <summary>Ieslēdz/izslēdz paplašinājumu norādītajā režīmā</summary>
    public static void Set(string id, bool incognito, bool on)
    {
        if (VaultExt.Has(id)) { VaultExt.Set(id, on); return; }
        var e = S.Ext(id);
        if (incognito) e.Incognito = on; else e.Normal = on;
        S.Save();
        if (e.Path.Length > 0) _ = ApplyAsync(id);
        foreach (var w in App.Windows) w.ExtensionsChanged(structural: false);
    }

    // ---------- WebView2 profili (Default / Incognito) ----------

    static readonly Dictionary<string, (CoreWebView2Profile P, bool Inc)> Profiles = new();
    static readonly HashSet<string> Synced = new();

    public static async Task SyncProfileAsync(CoreWebView2Profile p, bool incognito, string? profileName = null)
    {
        var key = profileName ?? (incognito ? "Incognito" : "Default");
        Profiles[key] = (p, incognito);
        if (!Synced.Add(key)) return;
        await SyncAsync(p, incognito);
    }

    static async Task SyncAsync(CoreWebView2Profile p, bool incognito, string? only = null)
    {
        var installed = await p.GetBrowserExtensionsAsync();
        foreach (var (id, e) in S.Exts.Where(x => x.Value.Path.Length > 0).ToList())
        {
            if (only != null && id != only) continue;
            var want = S.ExtOn(id, incognito);
            var x = installed.FirstOrDefault(i => i.Id == e.WvId);
            try
            {
                if (x == null && want && Directory.Exists(e.Path))
                {
                    x = await p.AddBrowserExtensionAsync(e.Path);
                    e.WvId = x.Id;
                    S.Save();
                }
                else if (x != null && x.IsEnabled != want) await x.EnableAsync(want);
            }
            catch { }
        }
    }

    static async Task ApplyAsync(string id)
    {
        foreach (var (p, inc) in Profiles.Values) await SyncAsync(p, inc, id);
    }

    /// <summary>Pievieno Chrome paplašinājumu no mapes, .crx vai .zip faila. Atgriež kļūdas tekstu vai null.</summary>
    public static async Task<string?> InstallAsync(string source, string? fixedId = null, bool vault = false)
    {
        try
        {
            // no veikala: tā paša paplašinājuma vecā versija tiek aizstāta
            if (fixedId != null && S.Exts.ContainsKey(fixedId)) await RemoveAsync(fixedId);
            Directory.CreateDirectory(Dir);
            var name = Path.GetFileNameWithoutExtension(source.TrimEnd('\\', '/'));
            var target = Path.Combine(Dir, MainWindow.MakeFileName(name) + "_" + DateTime.Now.Ticks.ToString()[^6..]);
            if (Directory.Exists(source)) CopyDir(source, target);
            else
            {
                var bytes = await File.ReadAllBytesAsync(source);
                var offset = 0;
                // CRX: "Cr24", versija, galvene – pēc tās parasts ZIP
                if (bytes.Length > 16 && bytes[0] == 'C' && bytes[1] == 'r' && bytes[2] == '2' && bytes[3] == '4')
                {
                    var ver = BitConverter.ToInt32(bytes, 4);
                    offset = ver == 2 ? 16 + BitConverter.ToInt32(bytes, 8) + BitConverter.ToInt32(bytes, 12) : 12 + BitConverter.ToInt32(bytes, 8);
                }
                using var ms = new MemoryStream(bytes, offset, bytes.Length - offset);
                using var zip = new ZipArchive(ms);
                zip.ExtractToDirectory(target);
            }
            // manifest.json var būt apakšmapē
            var manifest = Directory.GetFiles(target, "manifest.json", SearchOption.AllDirectories).OrderBy(f => f.Length).FirstOrDefault();
            if (manifest == null) { TryDelete(target); return L.T("Tas nav paplašinājums: nav atrasts manifest.json"); }
            var root = Path.GetDirectoryName(manifest)!;
            if (VaultExt.IsVault(root))
            {
                try { if (!vault) return L.T("WebView2 neizdevās ielādēt šo paplašinājumu"); VaultExt.Install(root); return null; }
                finally { TryDelete(target); }
            }
            var (n, v, d) = ReadManifest(root);
            var id = fixedId ?? "user:" + Path.GetFileName(target);
            S.Exts[id] = new ExtPref { Path = root, Name = n, Version = v, Description = d, Normal = true, Incognito = true };
            S.Save();
            await ApplyAsync(id);
            if (Profiles.Count > 0 && S.Exts[id].WvId.Length == 0) return L.T("WebView2 neizdevās ielādēt šo paplašinājumu");
            foreach (var w in App.Windows) w.ExtensionsChanged();
            return null;
        }
        catch (Exception ex) { return ex.Message; }
    }

    /// <summary>Paplašinājuma mape nomainīta (jauna versija): vecā WebView2 paplašinājuma vietā ielādē jauno, veco mapi izdzēš</summary>
    public static async Task ReloadAsync(string id, string oldPath)
    {
        if (!S.Exts.TryGetValue(id, out var e)) return;
        foreach (var (p, _) in Profiles.Values)
        {
            try
            {
                var x = (await p.GetBrowserExtensionsAsync()).FirstOrDefault(i => i.Id == e.WvId);
                if (x != null) await x.RemoveAsync();
            }
            catch { }
        }
        e.WvId = ""; S.Save();
        await ApplyAsync(id);
        if (oldPath.StartsWith(Dir, StringComparison.OrdinalIgnoreCase) && oldPath != e.Path) TryDelete(oldPath);
        foreach (var w in App.Windows) w.ExtensionsChanged();
    }

    public static async Task RemoveAsync(string id)
    {
        if (VaultExt.Has(id)) { VaultExt.Remove(id); return; }
        if (!S.Exts.TryGetValue(id, out var e) || e.Path.Length == 0) return;
        if (id == UrlGuard.Id) S.UrlguardRemoved = true;
        foreach (var (p, _) in Profiles.Values)
        {
            try
            {
                var x = (await p.GetBrowserExtensionsAsync()).FirstOrDefault(i => i.Id == e.WvId);
                if (x != null) await x.RemoveAsync();
            }
            catch { }
        }
        S.Exts.Remove(id);
        S.PinnedExts.Remove(id);
        S.Save();
        if (e.Path.StartsWith(Dir, StringComparison.OrdinalIgnoreCase))
        {
            var top = e.Path;
            while (Path.GetDirectoryName(top) is { } parent && !parent.Equals(Dir, StringComparison.OrdinalIgnoreCase)) top = parent;
            TryDelete(top);
        }
        foreach (var w in App.Windows) w.ExtensionsChanged();
    }

    internal static (string Name, string Version, string Desc) ReadManifest(string dir)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "manifest.json")));
        var r = doc.RootElement;
        string P(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        var def = P("default_locale");
        string Msg(string s)
        {
            if (!s.StartsWith("__MSG_")) return s;
            var key = s[6..^2];
            foreach (var loc in new[] { L.Code, def, "en" })
            {
                var f = Path.Combine(dir, "_locales", loc, "messages.json");
                if (loc.Length == 0 || !File.Exists(f)) continue;
                try
                {
                    using var m = JsonDocument.Parse(File.ReadAllText(f));
                    foreach (var p in m.RootElement.EnumerateObject())
                        if (p.Name.Equals(key, StringComparison.OrdinalIgnoreCase) && p.Value.TryGetProperty("message", out var msg)) return msg.GetString() ?? s;
                }
                catch { }
            }
            return s;
        }
        return (Msg(P("name")), P("version"), Msg(P("description")));
    }

    /// <summary>Brauzer veikala paplašinājumu ikonas (Segoe Fluent) – vienkāršajam izskatam; manifestā var būt arī "brauzer_glyph"</summary>
    static readonly Dictionary<string, string> StoreGlyphs = new()
    {
        ["json-viewer"] = "\uE943", ["color-picker"] = "\uE790", ["font-inspector"] = "\uE8D2", ["page-storage"] = "\uE8B7", ["form-filler"] = "\uE70F", ["converter"] = "\uE8AB",
    };

    /// <summary>Vienkāršā ikona (glifs) paplašinājumam, ja tāda zināma; citādi ""</summary>
    internal static string GlyphOf(string dir)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "manifest.json")));
            var r = doc.RootElement;
            if (r.TryGetProperty("brauzer_glyph", out var g) && g.GetString() is { Length: 1 } s) return s;
            if (r.TryGetProperty("brauzer_action", out var a) && a.GetString() is { } id && StoreGlyphs.TryGetValue(id, out var sg)) return sg;
        }
        catch { }
        return "";
    }

    /// <summary>Ikona pēc iestatījuma: krāsainā kā ir, vienkāršajā – pelēktoņos (caurspīdīgums saglabājas)</summary>
    internal static ImageSource? IconFor(string dir)
    {
        var img = LoadIcon(dir);
        if (S.ExtIconsColor || img is not BitmapSource src) return img;
        try
        {
            var b = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            int w = b.PixelWidth, h = b.PixelHeight, stride = w * 4;
            var px = new byte[h * stride];
            b.CopyPixels(px, stride, 0);
            for (int i = 0; i < px.Length; i += 4)
            {
                var y = (byte)(px[i] * 0.114 + px[i + 1] * 0.587 + px[i + 2] * 0.299);
                px[i] = px[i + 1] = px[i + 2] = y;
            }
            var o = BitmapSource.Create(w, h, b.DpiX, b.DpiY, PixelFormats.Bgra32, null, px, stride);
            o.Freeze();
            return o;
        }
        catch { return img; }
    }

    internal static ImageSource? LoadIcon(string dir)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "manifest.json")));
            if (!doc.RootElement.TryGetProperty("icons", out var icons)) return null;
            var best = icons.EnumerateObject().Select(p => (Size: int.TryParse(p.Name, out var n) ? n : 0, File: p.Value.GetString()))
                .Where(x => x.File != null).OrderBy(x => Math.Abs(x.Size - 48)).FirstOrDefault();
            if (best.File == null) return null;
            var f = Path.Combine(dir, best.File.TrimStart('/'));
            return File.Exists(f) ? BrowserTab.ToImage(File.ReadAllBytes(f)) : null;
        }
        catch { return null; }
    }

    static void CopyDir(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
        foreach (var d in Directory.GetDirectories(from)) CopyDir(d, Path.Combine(to, Path.GetFileName(d)));
    }

    static void TryDelete(string dir) { try { Directory.Delete(dir, true); } catch { } }

    /// <summary>Saraksta pogu un slēdžu apstrāde (kopīga logam un iestatījumu lapai)</summary>
    public static void WireList(ItemsControl list, Window owner, Func<bool> incognito)
    {
        list.AddHandler(ToggleButton.ClickEvent, new RoutedEventHandler(async (_, e) =>
        {
            if (e.OriginalSource is CheckBox c && c.DataContext is ExtInfo x && c.Tag as string == "toggle")
            {
                e.Handled = true;
                if (x.NoIncognito && incognito()) { c.IsChecked = false; return; }
                Set(x.Id, incognito(), c.IsChecked == true);
                x.Changed();
            }
            else if (e.OriginalSource is Button pb && pb.DataContext is ExtInfo px && pb.Tag as string == "pin")
            {
                e.Handled = true;
                if (!S.PinnedExts.Remove(px.Id)) S.PinnedExts.Add(px.Id);
                S.Save();
                px.Changed();
                foreach (var w in App.Windows) w.RefreshPinnedExts();
            }
            else if (e.OriginalSource is Button b && b.DataContext is ExtInfo y && b.Tag as string == "remove")
            {
                e.Handled = true;
                if (MessageBox.Show(owner, L.T("Noņemt paplašinājumu «{0}»?", y.Name), "Brauzer", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                await RemoveAsync(y.Id);
            }
        }));
    }

    /// <summary>Jautā, no kurienes pievienot paplašinājumu, un pievieno</summary>
    public static async Task AddInteractiveAsync(MainWindow w, bool folder)
    {
        string? src = null;
        if (folder)
        {
            var d = new Microsoft.Win32.OpenFolderDialog { Title = L.T("Izvēlies paplašinājuma mapi (ar manifest.json)") };
            if (d.ShowDialog(w) == true) src = d.FolderName;
        }
        else
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = L.T("Chrome paplašinājumi") + " (*.crx;*.zip)|*.crx;*.zip", Title = L.T("Izvēlies paplašinājuma failu") };
            if (d.ShowDialog(w) == true) src = d.FileName;
        }
        if (src == null) return;
        var err = await InstallAsync(src, vault: w.SecretMode);
        w.Toast(err == null ? L.T("Paplašinājums pievienots") : L.T("Neizdevās pievienot: {0}", err));
    }
}

public partial class MainWindow
{
    Popup? extPopup;

    /// <summary>structural – paplašinājums pievienots vai noņemts (jāpārzīmē saraksti); citādi tikai ieslēgts/izslēgts</summary>
    internal void ExtensionsChanged(bool structural = true)
    {
        UpdateBlocked();
        foreach (var t in Tabs) _ = UpdateOffScriptAsync(t);
        RefreshPinnedExts();
        if (!structural) return;
        if (extPopup?.IsOpen == true) { extPopup.IsOpen = false; }
        foreach (var t in Tabs) if (t.Page is SettingsPage sp && sp.Top == "extensions") sp.Refresh();
    }

    /// <summary>Piespraustie paplašinājumi – ikonas pirms paplašinājumu pogas</summary>
    internal void RefreshPinnedExts()
    {
        PinnedExtsBar.Children.Clear();
        foreach (var id in S.PinnedExts)
        {
            if (id == "passwords")
            {
                if (!S.ExtOn(id, false)) continue;
                var pb = new Button { ToolTip = L.T("Paroles"), Content = "\uE8D7" };
                pb.SetResourceReference(StyleProperty, "NavBtn");
                System.Windows.Automation.AutomationProperties.SetName(pb, L.T("Paroles"));
                pb.Click += (_, _) => OpenSettings("passwords");
                pb.MouseRightButtonUp += (_, ev) => { ev.Handled = true; PinnedExtMenu(pb, "passwords", false); };
                PinnedExtsBar.Children.Add(pb);
                continue;
            }
            if (!S.Exts.TryGetValue(id, out var e) || e.Path.Length == 0 || !S.ExtOn(id, cur?.Incognito == true)) continue;
            var glyph = S.ExtIconsColor ? "" : Extensions.GlyphOf(e.Path);
            var img = glyph.Length > 0 ? null : Extensions.IconFor(e.Path);
            var b = new Button { ToolTip = e.Name, Content = glyph.Length > 0 ? glyph : img != null ? new Image { Source = img, Width = 18, Height = 18 } : "\uEA86" };
            b.SetResourceReference(StyleProperty, "NavBtn");
            System.Windows.Automation.AutomationProperties.SetName(b, e.Name);
            var key = id;
            b.Click += (_, _) => OpenExtensionPopup(key, b);
            b.MouseRightButtonUp += (_, ev) => { ev.Handled = true; PinnedExtMenu(b, key, true); };
            PinnedExtsBar.Children.Add(b);
        }
        AddVaultButtons();
    }

    /// <summary>Labais klikšķis uz piespraustā paplašinājuma: paslēpt no rīkjoslas, atslēgt, iestatījumi</summary>
    void PinnedExtMenu(Button b, string id, bool hasOptions)
    {
        var inc = cur?.Incognito == true;
        var m = new ContextMenu { PlacementTarget = b, Placement = PlacementMode.Bottom };
        if (hasOptions) MI(m, L.T("Paplašinājuma iestatījumi"), "\uE713", () => OpenExtensionPopup(id, b, options: true));
        else MI(m, L.T("Atvērt"), "\uE8A7", () => OpenSettings(id));
        MI(m, L.T("Paslēpt no rīkjoslas"), "\uE77A", () =>
        {
            S.PinnedExts.Remove(id); S.Save();
            foreach (var w in App.Windows) w.RefreshPinnedExts();
        });
        MI(m, L.T("Atslēgt paplašinājumu"), "\uE7E8", () => { Extensions.Set(id, inc, false); Toast(L.T("Paplašinājums atslēgts")); });
        Sep(m);
        MI(m, L.T("Pārvaldīt paplašinājumus"), "\uEA86", () => OpenSettings("extensions"));
        m.IsOpen = true;
    }

    /// <summary>Atver paplašinājuma uznirstošo lapu (manifest action.default_popup) vai iestatījumus mazā logā zem ikonas</summary>
    async void OpenExtensionPopup(string id, FrameworkElement anchor, bool options = false)
    {
        if (id == Converter.Id && !options) { Converter.Run(this, c => c.Pick(this)); return; }
        if (!S.Exts.TryGetValue(id, out var e) || e.WvId.Length == 0) { Toast(L.T("Paplašinājums vēl nav ielādēts")); return; }
        string page = "";
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(e.Path, "manifest.json")));
            var r = doc.RootElement;
            // veikala paplašinājumi: poga darbojas aktīvajā lapā (WebView2 neatbalsta chrome.action.onClicked)
            if (!options && r.TryGetProperty("brauzer_action", out var ba) && ba.GetString() is { Length: > 0 } act)
            {
                if (act == "color-picker" && cur != null) GrantEyeDropper(cur);
                if (cur?.Web.CoreWebView2 is { } cw) _ = cw.ExecuteScriptAsync("window.postMessage({bzExtAction:" + System.Text.Json.JsonSerializer.Serialize(act) + "},'*')");
                return;
            }
            if (!options) foreach (var k in new[] { "action", "browser_action", "page_action" })
                if (r.TryGetProperty(k, out var a) && a.TryGetProperty("default_popup", out var p) && p.GetString() is { Length: > 0 } pp) { page = pp; break; }
            if (page.Length == 0 && r.TryGetProperty("options_ui", out var ou) && ou.TryGetProperty("page", out var op)) page = op.GetString() ?? "";
            if (page.Length == 0 && r.TryGetProperty("options_page", out var o2)) page = o2.GetString() ?? "";
        }
        catch { }
        if (page.Length == 0) { Toast(L.T(options ? "Šim paplašinājumam nav iestatījumu" : "Šim paplašinājumam nav sava loga")); return; }
        var env = await App.EnvAsync();
        var web = new Microsoft.Web.WebView2.Wpf.WebView2();
        var win = new Window
        {
            Width = 380, Height = 540, WindowStyle = WindowStyle.ToolWindow, ShowInTaskbar = false, Title = e.Name, Content = web, Owner = this,
            WindowStartupLocation = WindowStartupLocation.Manual,
        };
        var pt = anchor.PointToScreen(new Point(anchor.ActualWidth, anchor.ActualHeight));
        var dpi = VisualTreeHelper.GetDpi(this);
        win.Left = pt.X / dpi.DpiScaleX - win.Width; win.Top = pt.Y / dpi.DpiScaleY + 4;
        win.SetResourceReference(BackgroundProperty, "Popup");
        win.Deactivated += (_, _) => { try { win.Close(); } catch { } };
        win.Show();
        var o = env.CreateCoreWebView2ControllerOptions();
        o.ProfileName = "Default";
        await web.EnsureCoreWebView2Async(env, o);
        web.CoreWebView2.Navigate($"chrome-extension://{e.WvId}/{page.TrimStart('/')}");
    }

    void Extensions_Click(object sender, RoutedEventArgs e)
    {
        var inc = cur?.Incognito == true;
        var root = new StackPanel { Width = 400 };
        var head = new DockPanel { Margin = new Thickness(14, 10, 8, 2) };
        var manage = new Button { Style = (Style)FindResource("IconBtn"), Content = "", ToolTip = L.T("Pārvaldīt paplašinājumus") };
        DockPanel.SetDock(manage, Dock.Right);
        head.Children.Add(manage);
        var title = new TextBlock { Text = L.T("Paplašinājumi"), FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        title.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        head.Children.Add(title);
        root.Children.Add(head);
        var mode = new TextBlock
        {
            Text = inc ? L.T("Slēdži attiecas uz inkognito režīmu") : L.T("Slēdži attiecas uz parasto režīmu"),
            FontSize = 12, Margin = new Thickness(14, 0, 14, 6),
        };
        mode.SetResourceReference(TextBlock.ForegroundProperty, inc ? "Incognito" : "Dim");
        root.Children.Add(mode);

        var all = Extensions.All(inc, secret);
        var installed = all.Where(x => !x.BuiltIn).ToList();
        var list = new ItemsControl { ItemTemplate = (DataTemplate)FindResource("ExtRow"), Margin = new Thickness(6, 0, 6, 4) };
        Extensions.WireList(list, this, () => inc);
        // Cilnes: Instalētie (ja tādi ir – pēc noklusējuma) / Iebūvētie
        if (installed.Count > 0)
        {
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 12, 6) };
            RadioButton Tab(string text, List<ExtInfo> items)
            {
                var r = new RadioButton { Content = text, GroupName = "exttabs" + GetHashCode(), Margin = new Thickness(0, 0, 6, 0) };
                r.SetResourceReference(StyleProperty, "Chip");
                r.Checked += (_, _) => list.ItemsSource = items;
                tabs.Children.Add(r);
                return r;
            }
            Tab(L.T("Instalētie") + " (" + installed.Count + ")", installed).IsChecked = true;
            Tab(L.T("Iebūvētie"), all.Where(x => x.BuiltIn).ToList());
            root.Children.Add(tabs);
        }
        else list.ItemsSource = all;
        root.Children.Add(list);

        var foot = new DockPanel { Margin = new Thickness(8, 2, 8, 8) };
        var add = new Button { Style = (Style)FindResource("LinkBtn"), Content = L.T("Pievienot paplašinājumu…") };
        var store = new Button { Style = (Style)FindResource("LinkBtn"), Content = L.T("Paplašinājumu veikals") };
        store.Click += (_, _) => { extPopup.IsOpen = false; OpenTab(ExtStore.Url); };
        DockPanel.SetDock(store, Dock.Right);
        root.Children.Add(foot);
        foot.Children.Add(store);
        foot.Children.Add(add);
        extPopup = MakeFlyout(root, ExtensionsBtn);
        manage.Click += (_, _) => { extPopup.IsOpen = false; OpenSettings("extensions"); };
        add.Click += (_, _) =>
        {
            var m = new ContextMenu { PlacementTarget = add, Placement = PlacementMode.Bottom };
            MI(m, L.T("No .crx vai .zip faila…"), "", () => { extPopup.IsOpen = false; _ = Extensions.AddInteractiveAsync(this, false); });
            MI(m, L.T("No mapes…"), "", () => { extPopup.IsOpen = false; _ = Extensions.AddInteractiveAsync(this, true); });
            m.IsOpen = true;
        };
        extPopup.IsOpen = true;
    }
}
