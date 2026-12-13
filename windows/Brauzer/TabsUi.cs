using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Brauzer;

/// <summary>Ciļņu konteksta izvēlne, grupas ("salas"), piespraušana, skaņa, sadalītais ekrāns.</summary>
public partial class MainWindow
{
    internal static MenuItem MI(ItemsControl parent, string text, string icon, Action a, bool enabled = true, string keys = "", bool? check = null)
    {
        var mi = new MenuItem { Header = text, Tag = icon, InputGestureText = keys, IsEnabled = enabled };
        if (check != null) { mi.IsCheckable = false; mi.IsChecked = check.Value; }
        mi.Click += (_, _) => a();
        parent.Items.Add(mi);
        return mi;
    }
    internal static MenuItem Sub(ItemsControl parent, string text, string icon)
    {
        var mi = new MenuItem { Header = text, Tag = icon };
        parent.Items.Add(mi);
        return mi;
    }
    internal static void Sep(ItemsControl parent) => parent.Items.Add(new Separator());

    void ShowTabMenu(BrowserTab t)
    {
        var m = new ContextMenu();
        var i = Tabs.IndexOf(t);

        HoldForSecret(MI(m, L.T("Jauna cilne"), "", () => OpenTab("", t.Incognito, index: i + 1)));
        if (t.Group != null)
            MI(m, L.T("Jauna cilne grupā"), "", () => NewTabInGroup(t.Group));
        else
            MI(m, L.T("Jauna cilne jaunā grupā"), "", () => { var g = NewGroup(); t.Group = g; OpenTab("", t.Incognito, index: i + 1, group: g); });
        var add = Sub(m, L.T("Pievienot grupai"), "");
        foreach (var g in Tabs.Select(x => x.Group).Where(g => g != null && g != t.Group).Distinct())
            MI(add, g!.Label, "", () => MoveToGroup(t, g)).Foreground = g.Brush;
        if (add.Items.Count > 0) Sep(add);
        MI(add, L.T("Jauna grupa"), "", () => { var g = NewGroup(); MoveToGroup(t, g); RenameGroup(g); });
        if (t.Group != null) MI(m, L.T("Izņemt no grupas"), "", () => { var g = t.Group; t.Group = null; MoveOutOfGroup(t, g!); });

        // Sadalītais ekrāns
        if (t.SplitWith != null)
            MI(m, L.T("Aizvērt sadalīto ekrānu"), "", () => Unsplit(t));
        else
        {
            var sp = Sub(m, L.T("Sadalītais ekrāns"), "");
            MI(sp, L.T("Ar jaunu cilni"), "", () => SplitWith(t, null));
            var others = Tabs.Where(x => x != t && x.SplitWith == null && !x.Hidden).Take(12).ToList();
            if (others.Count > 0) Sep(sp);
            foreach (var o in others) MI(sp, Short(o.Title, 40), "", () => SplitWith(t, o));
        }
        Sep(m);
        MI(m, L.T("Pārlādēt"), "", () => Reload(t), keys: "Ctrl+R");
        MI(m, L.T("Pārlādēt visas cilnes"), "", () => { foreach (var x in Tabs) Reload(x); });
        MI(m, L.T("Kopēt lapas adresi"), "", () => { try { Clipboard.SetText(t.Url); Toast(L.T("Adrese nokopēta")); } catch { } }, !IsBlank(t.Url));
        Sep(m);
        MI(m, L.T("Dublēt cilni"), "", () => OpenTab(t.Url, t.Incognito, index: i + 1, title: t.Title, group: t.Group), !IsBlank(t.Url));
        MI(m, t.Pinned ? L.T("Atspraust cilni") : L.T("Piespraust cilni"), "", () => SetPinned(t, !t.Pinned));
        Sep(m);
        MI(m, t.Muted ? L.T("Ieslēgt cilnes skaņu") : L.T("Izslēgt cilnes skaņu"), t.Muted ? "" : "", () => SetMuted(t, !t.Muted));
        if (t.Host.Length > 0)
        {
            var siteMuted = S.MutedSites.Contains(t.Host);
            MI(m, siteMuted ? L.T("Ieslēgt vietnes skaņu") : L.T("Izslēgt vietnes skaņu"), siteMuted ? "" : "", () => ToggleSiteMute(t.Host));
        }
        MI(m, L.T("Izslēgt citu ciļņu skaņu"), "", () => { foreach (var x in Tabs) if (x != t) SetMuted(x, true); }, Tabs.Count > 1);
        Sep(m);
        if (t.Incognito)
            MI(m, L.T("Sūtīt uz parasto režīmu"), "", () => SendToMode(t, false), !IsBlank(t.Url) && !t.IsInternal);
        else
            MI(m, L.T("Atvērt inkognito cilnē"), "", () => SendToMode(t, true), !IsBlank(t.Url) && !t.IsInternal);
        MI(m, L.T("Pārvietot uz jaunu logu"), "", () => MoveToNewWindow(t), Tabs.Count > 1 && !t.Secret);
        Sep(m);
        MI(m, L.T("Aizvērt cilni"), "", () => CloseTab(t), keys: "Ctrl+W");
        MI(m, L.T("Aizvērt citas cilnes"), "", () => { foreach (var x in Tabs.Where(x => x != t && !x.Pinned).ToList()) CloseTab(x); }, Tabs.Count > 1);
        MI(m, L.T("Aizvērt cilnes pa labi"), "", () => { foreach (var x in Tabs.Skip(i + 1).ToList()) CloseTab(x); }, i < Tabs.Count - 1);
        var dups = Tabs.GroupBy(x => x.Url).Where(g => !IsBlank(g.Key) && g.Count() > 1).ToList();
        MI(m, L.T("Aizvērt dublikātus"), "", () =>
        {
            foreach (var g in dups) foreach (var x in g.Skip(1).Where(x => x != cur).ToList()) CloseTab(x);
        }, dups.Count > 0);
        Sep(m);
        MI(m, L.T("Atvērt aizvērto cilni"), "", ReopenClosed, CanReopen, "Ctrl+Shift+T");
        m.IsOpen = true;
    }

    static string Short(string s, int n) => s.Length > n ? s[..(n - 1)] + "…" : s;

    void Reload(BrowserTab t)
    {
        if (t.IsInternal) { InternalPages.Show(this, t, t.InternalUrl); LayoutPages(); }
        else t.Web.CoreWebView2?.Reload();
    }

    // ---------- Piespraušana ----------

    void SetPinned(BrowserTab t, bool on)
    {
        t.Pinned = on;
        var from = Tabs.IndexOf(t);
        var pinnedCount = Tabs.Count(x => x.Pinned && x != t);
        if (on) { t.Group = null; Tabs.Move(from, pinnedCount); }
        else Tabs.Move(from, Math.Max(pinnedCount, 0));
        UpdateGroups(); UpdateTabWidth();
    }

    // ---------- Skaņa ----------

    internal void SetMuted(BrowserTab t, bool on)
    {
        t.Muted = on;
        if (t.Web.CoreWebView2 != null) t.Web.CoreWebView2.IsMuted = on;
    }

    void ApplySiteMute(BrowserTab t)
    {
        var host = t.Host;
        if (host.Length == 0) return;
        var site = S.MutedSites.Contains(host);
        if (site && !t.Muted) SetMuted(t, true);
        else if (!site && t.Muted && t.MutedBySite) SetMuted(t, false);
        t.MutedBySite = site;
    }

    void ToggleSiteMute(string host)
    {
        if (!S.MutedSites.Remove(host)) S.MutedSites.Add(host);
        S.Save();
        foreach (var w in App.Windows) foreach (var x in w.Tabs) if (x.Host == host) { x.MutedBySite = !S.MutedSites.Contains(host); w.ApplySiteMute(x); }
        Toast(S.MutedSites.Contains(host) ? L.T("Vietnes {0} skaņa izslēgta", host) : L.T("Vietnes {0} skaņa ieslēgta", host));
    }

    // ---------- Režīmi ----------

    void SendToMode(BrowserTab t, bool incognito)
    {
        var i = Tabs.IndexOf(t);
        var n = OpenTab(t.Url, incognito, index: i + 1, title: t.Title, group: incognito ? null : t.Group);
        // No inkognito uz parasto: veco cilni aizver (tā vairs nav vajadzīga); no parastā uz inkognito – atstāj
        if (!incognito) CloseTab(t);
        Activate(n);
    }

    // ---------- Grupas ----------

    TabGroup NewGroup()
    {
        var used = Tabs.Select(x => x.Group?.Color).ToHashSet();
        var color = TabGroup.Colors.FirstOrDefault(c => !used.Contains(c)) ?? TabGroup.Colors[Tabs.Count % TabGroup.Colors.Length];
        return new TabGroup { Color = color };
    }

    void NewTabInGroup(TabGroup g)
    {
        var last = Tabs.LastOrDefault(x => x.Group == g);
        var idx = last != null ? Tabs.IndexOf(last) + 1 : -1;
        OpenTab("", last?.Incognito ?? false, index: idx, group: g);
    }

    void MoveToGroup(BrowserTab t, TabGroup g)
    {
        if (t.Pinned) t.Pinned = false;
        var members = Tabs.Where(x => x.Group == g && x != t).ToList();
        t.Group = g;
        if (members.Count > 0)
        {
            var from = Tabs.IndexOf(t);
            var to = Tabs.IndexOf(members[^1]);
            if (from > to) to++;
            Tabs.Move(from, Math.Min(to, Tabs.Count - 1));
        }
        UpdateGroups(); UpdateTabWidth();
    }

    void MoveOutOfGroup(BrowserTab t, TabGroup g)
    {
        var members = Tabs.Where(x => x.Group == g).ToList();
        if (members.Count > 0)
        {
            var from = Tabs.IndexOf(t);
            var lastIdx = Tabs.IndexOf(members[^1]);
            if (from < lastIdx) Tabs.Move(from, lastIdx);
        }
        UpdateGroups(); UpdateTabWidth();
    }

    void GroupChip_Click(object sender, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not BrowserTab { Group: { } g } t) return;
        e.Handled = true;
        g.Collapsed = !g.Collapsed;
        // Sakļaujot aktīvo cilni, pārslēdzas uz cilni ārpus grupas
        if (g.Collapsed && cur?.Group == g)
        {
            var other = Tabs.FirstOrDefault(x => x.Group != g);
            if (other != null) Activate(other);
            else g.Collapsed = false;
        }
        foreach (var x in Tabs.Where(x => x.Group == g)) x.Group = g; // atjauno Hidden
        UpdateTabWidth();
    }

    void GroupChip_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not BrowserTab { Group: { } g }) return;
        e.Handled = true;
        var m = new ContextMenu();
        MI(m, L.T("Jauna cilne grupā"), "", () => NewTabInGroup(g));
        MI(m, L.T("Pārdēvēt grupu"), "", () => RenameGroup(g));
        var col = Sub(m, L.T("Krāsa"), "");
        foreach (var c in TabGroup.Colors)
        {
            var mi = MI(col, "●●●●", g.Color == c ? "" : "", () => { g.Color = c; });
            mi.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c));
            mi.MinWidth = 0;
        }
        MI(m, g.Collapsed ? L.T("Izvērst grupu") : L.T("Sakļaut grupu"), "", () => GroupChip_Click(sender, e));
        Sep(m);
        MI(m, L.T("Atgrupēt"), "", () => { foreach (var x in Tabs.Where(x => x.Group == g).ToList()) x.Group = null; g.Collapsed = false; UpdateGroups(); UpdateTabWidth(); });
        MI(m, L.T("Pārvietot grupu uz jaunu logu"), "", () =>
        {
            var members = Tabs.Where(x => x.Group == g).ToList();
            if (members.Count == Tabs.Count) return;
            var w = App.NewWindow(members[0].Incognito, null);
            w.PendingGroup = (g.Name, g.Color, members.Select(x => x.Url).ToList());
            foreach (var x in members) CloseTab(x);
        });
        MI(m, L.T("Aizvērt grupu"), "", () => { foreach (var x in Tabs.Where(x => x.Group == g).ToList()) CloseTab(x); });
        m.IsOpen = true;
    }

    /// <summary>Grupa, ko atvērt jaunā logā (nosaukums, krāsa, adreses)</summary>
    internal (string Name, string Color, List<string> Urls)? PendingGroup { get; set; }

    void RenameGroup(TabGroup g)
    {
        var name = Prompt(L.T("Grupas nosaukums"), g.Name);
        if (name != null) g.Name = name;
        UpdateTabWidth();
    }

    // ---------- Sadalītais ekrāns ----------

    void SplitWith(BrowserTab t, BrowserTab? other)
    {
        if (other == null)
            other = OpenTab("", t.Incognito, activate: false, index: Tabs.IndexOf(t) + 1, group: t.Group);
        else
        {
            // pāris blakus viens otram
            var to = Tabs.IndexOf(t) + 1;
            var from = Tabs.IndexOf(other);
            if (from > to) Tabs.Move(from, to); else if (from < to - 1) Tabs.Move(from, to - 1);
        }
        if (t.SplitWith != null) t.SplitWith.SplitWith = null;
        if (other.SplitWith != null) other.SplitWith.SplitWith = null;
        t.SplitWith = other; other.SplitWith = t;
        if (cur != t) Activate(t); else LayoutPages();
        UpdateGroups();
        if (IsBlank(other.Url)) { Activate(other); FocusAddress(); }
    }

    void Unsplit(BrowserTab t)
    {
        var o = t.SplitWith;
        t.SplitWith = null;
        if (o != null) o.SplitWith = null;
        LayoutPages();
    }
}
