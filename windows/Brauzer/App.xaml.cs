using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Brauzer;

public partial class App : Application
{
    public static Settings S { get; private set; } = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        S = Settings.Load();
        L.Init(S.Lang);
        Theme.Apply(S.Theme);
        AdBlock.Load();
        var w = new MainWindow();
        w.StartupUrls.AddRange(e.Args.Where(a => a.StartsWith("http", StringComparison.OrdinalIgnoreCase)));
        MainWindow = w;
        w.Show();
    }
}

public static class Theme
{
    public static bool IsDark { get; private set; } = true;

    public static bool SystemDark()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch { return true; }
    }

    public static void Apply(int mode)
    {
        IsDark = mode switch { 1 => false, 2 => true, _ => SystemDark() };
        var r = Application.Current.Resources;
        void Set(string k, string c) => r[k] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c));
        if (IsDark)
        {
            Set("Bg", "#1C1C20"); Set("Bar", "#232328"); Set("TabActive", "#303037"); Set("Hover", "#2E2E35");
            Set("Field", "#2B2B31"); Set("Text", "#E8E8EE"); Set("Dim", "#9A9AA6"); Set("Divider", "#36363E");
            Set("Accent", "#1A8CFF");
        }
        else
        {
            Set("Bg", "#F3F3F6"); Set("Bar", "#E6E6EC"); Set("TabActive", "#FFFFFF"); Set("Hover", "#D8D8E0");
            Set("Field", "#FFFFFF"); Set("Text", "#1D1D22"); Set("Dim", "#61616E"); Set("Divider", "#D2D2DA");
            Set("Accent", "#0C64F0");
        }
    }
}
