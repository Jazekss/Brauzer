using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Brauzer;

/// <summary>Grāmatzīmju josla zem adreses joslas: mapes ar savu ikonu un krāsu, lapas ar favicon; var rādīt tikai ikonas.</summary>
public partial class MainWindow
{
    internal void RefreshBookmarksBar()
    {
        BookmarksBarBox.Visibility = S.BookmarksBar && !fullScreen ? Visibility.Visible : Visibility.Collapsed;
        if (!S.BookmarksBar) { BookmarksBar.ItemsSource = null; return; }
        var items = new List<UIElement>();
        try
        {
            var entries = Store.Folders(0).Cast<object>().Concat(Store.BookmarksIn(0)).OrderBy(x => x is BmFolder f ? f.Pos : ((Bookmark)x).Pos).ToList();
            foreach (var e in entries) items.Add(BarItem(e));
            if (entries.Count == 0)
            {
                var hint = UI.Text(L.T("Pievieno lapas grāmatzīmēm ar ☆ – tās parādīsies šeit"), 12, "Dim", margin: new Thickness(8, 4, 0, 2));
                items.Add(hint);
            }
        }
        catch { }
        BookmarksBar.ItemsSource = items;
    }

    UIElement BarItem(object e)
    {
        var icons = S.BookmarksIconsOnly;
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        string name, tip;
        if (e is BmFolder f)
        {
            var i = UI.Icon(f.Glyph.Length > 0 ? f.Glyph : "", 14, "Dim");
            if (f.Color.Length > 0) i.Foreground = BookmarkColors.Brush(f.Color);
            sp.Children.Add(i);
            name = f.Name; tip = f.Label; // tukšs nosaukums – tikai ikona
        }
        else
        {
            var b = (Bookmark)e;
            sp.Children.Add(BrowserTab.ToImage(b.Icon) is { } img
                ? new Image { Source = img, Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center }
                : UI.Icon("", 14, "Dim"));
            name = b.Title.Length > 0 ? b.Title : b.Orig.Length > 0 ? "" : b.Url; // nosaukums izdzēsts – tikai ikona
            tip = b.Name + "\n" + b.Url;
        }
        if (!icons && name.Length > 0)
        {
            var t = UI.Text(name, 12.5);
            t.MaxWidth = 150; t.Margin = new Thickness(7, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(t);
        }
        var iconOnly = icons || name.Length == 0;
        var btn = new Button { Content = sp, ToolTip = tip, Height = 28, Width = double.NaN, Padding = new Thickness(iconOnly ? 7 : 9, 0, iconOnly ? 7 : 10, 0), Margin = new Thickness(0, 0, 2, 0) };
        btn.SetResourceReference(StyleProperty, "IconBtn");
        btn.FontFamily = FontFamily;
        btn.Width = double.NaN;
        System.Windows.Automation.AutomationProperties.SetName(btn, tip.Split('\n')[0]);
        btn.Click += (_, _) =>
        {
            if (e is BmFolder fo)
            {
                var m = new ContextMenu { PlacementTarget = btn, Placement = PlacementMode.Bottom };
                FillBookmarksMenu(m, fo.Id);
                if (m.Items.Count == 0) MI(m, L.T("(tukša)"), "", () => { }, false);
                Sep(m);
                MI(m, L.T("Atvērt visas cilnēs"), "", () => { foreach (var b in Store.BookmarksIn(fo.Id)) OpenTab(b.Url, cur?.Incognito == true, activate: false); });
                m.IsOpen = true;
            }
            else if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) OpenTab(((Bookmark)e).Url, cur?.Incognito == true, activate: false);
            else Navigate(((Bookmark)e).Url);
        };
        btn.PreviewMouseUp += (_, ev) =>
        {
            if (ev.ChangedButton == MouseButton.Middle && e is Bookmark b) { OpenTab(b.Url, cur?.Incognito == true, activate: false); ev.Handled = true; }
            if (ev.ChangedButton == MouseButton.Right)
            {
                ev.Handled = true;
                var m = new ContextMenu { PlacementTarget = btn, Placement = PlacementMode.Bottom };
                if (e is Bookmark bm)
                {
                    MI(m, L.T("Atvērt jaunā cilnē"), "", () => OpenTab(bm.Url));
                    MI(m, L.T("Atvērt inkognito cilnē"), "", () => OpenTab(bm.Url, incognito: true));
                    MI(m, L.T("Pārdēvēt"), "", () => { var n = Prompt(L.T("Nosaukums"), bm.Title, L.T("Atstāj tukšu – joslā būs tikai ikona, sākotnējais nosaukums saglabāsies")); if (n != null) { Store.RenameBookmark(bm.Url, n); SettingsChanged(); } });
                    MI(m, L.T("Dzēst"), "", () => { Store.DeleteBookmark(bm.Url); SettingsChanged(); });
                }
                Sep(m);
                MI(m, L.T("Pārvaldīt grāmatzīmes"), "", () => OpenSettings("bookmarks"));
                MI(m, L.T("Tikai ikonas"), "", () => { S.BookmarksIconsOnly = !S.BookmarksIconsOnly; SettingsChanged(); }, check: S.BookmarksIconsOnly);
                MI(m, L.T("Paslēpt grāmatzīmju joslu"), "", () => { S.BookmarksBar = false; SettingsChanged(); }, keys: "Ctrl+Shift+B");
                m.IsOpen = true;
            }
        };
        return btn;
    }
}
