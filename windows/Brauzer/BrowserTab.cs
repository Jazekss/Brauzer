using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Brauzer;

/// <summary>Viena cilne: WebView2 + tas, ko rāda ciļņu joslā.</summary>
public class BrowserTab : INotifyPropertyChanged
{
    public WebView2 Web { get; } = new() { DefaultBackgroundColor = System.Drawing.Color.Transparent };
    public bool Incognito { get; }
    /// <summary>Adrese, kas jāatver, kad WebView2 ir gatavs</summary>
    public string PendingUrl { get; set; }

    public BrowserTab(bool incognito, string url, string title = "")
    {
        Incognito = incognito;
        PendingUrl = url;
        this.title = title;
    }

    string title = "";
    public string Title { get => string.IsNullOrWhiteSpace(title) ? L.T("Jauna cilne") : title; set { title = value; On(); } }

    ImageSource? icon;
    public ImageSource? Icon { get => icon; set { icon = value; On(); On(nameof(HasIcon)); } }
    public bool HasIcon => icon != null;

    bool active;
    public bool Active { get => active; set { active = value; On(); } }

    bool loading;
    public bool Loading { get => loading; set { loading = value; On(); } }

    public int Blocked { get; set; }

    public string Url => Web.CoreWebView2?.Source ?? PendingUrl;
    public string Host => Uri.TryCreate(Url, UriKind.Absolute, out var u) ? u.Host : "";

    public async Task LoadFaviconAsync()
    {
        try
        {
            var cw = Web.CoreWebView2;
            if (cw == null || string.IsNullOrEmpty(cw.FaviconUri)) { Icon = null; return; }
            using var s = await cw.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png);
            if (s == null || s.Length == 0) { Icon = null; return; }
            var ms = new MemoryStream();
            await s.CopyToAsync(ms);
            ms.Position = 0;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            Icon = bmp;
        }
        catch { Icon = null; }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    void On([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}
