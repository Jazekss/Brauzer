using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Shell;

namespace Brauzer;

/// <summary>
/// Viena Brauzer instance katrai datu mapei: atkārtota palaišana (saite no citas lietotnes, uzdevumjoslas saraksts)
/// nodod argumentus jau strādājošajam Brauzer, kas atver cilni vai logu. Kanāls pieejams tikai pašreizējam lietotājam.
/// </summary>
public static class SingleInstance
{
    static readonly string Name = "JKapps.Brauzer." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Settings.Root.ToLowerInvariant())))[..16];
    static Mutex? mutex;

    /// <summary>true – šī ir pirmā instance; false – argumenti nodoti strādājošajai, šai jābeidz darbs</summary>
    public static bool Claim(string[] args)
    {
        mutex = new Mutex(true, Name, out var first);
        if (first) return true;
        if (args.Contains("--after-update"))
        {
            // atjauninātājs palaiž jauno versiju, kamēr vecā vēl aizveras – sagaida to, nevis nodod tai argumentus
            try { mutex.WaitOne(TimeSpan.FromSeconds(30)); } catch (AbandonedMutexException) { }
            return true;
        }
        try
        {
            using var c = new NamedPipeClientStream(".", Name, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            c.Connect(3000);
            var data = Encoding.UTF8.GetBytes(string.Join("\n", args.Length > 0 ? args : new[] { "--new-window" }));
            c.Write(data, 0, data.Length);
            return false;
        }
        catch { return true; } // vecāka versija bez kanāla vai tā neatbild – darbojas kā līdz šim
    }

    public static void Listen()
    {
        new Thread(() =>
        {
            while (true)
            {
                try
                {
                    using var s = new NamedPipeServerStream(Name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly);
                    s.WaitForConnection();
                    using var ms = new MemoryStream();
                    s.CopyTo(ms);
                    var args = Encoding.UTF8.GetString(ms.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries);
                    Application.Current.Dispatcher.BeginInvoke(() => Handle(args));
                }
                catch (Exception ex) { App.Log(ex); Thread.Sleep(500); }
            }
        }) { IsBackground = true, Name = "SingleInstance" }.Start();
    }

    public static bool IsUrl(string a) => a.StartsWith("http", StringComparison.OrdinalIgnoreCase) || a.StartsWith("brauzer:", StringComparison.OrdinalIgnoreCase);

    static void Handle(string[] args)
    {
        var urls = args.Where(IsUrl).ToList();
        if (args.Contains("--incognito")) { var iw = App.NewWindow(true, urls.FirstOrDefault()); foreach (var u in urls.Skip(1)) iw.OpenTab(u, true); Front(iw); return; }
        if (urls.Count == 0) { Front(App.NewWindow()); return; }
        var w = App.LastActive is { IncognitoWindow: false } la ? la : App.Windows.LastOrDefault(x => !x.IncognitoWindow);
        if (w == null) { w = App.NewWindow(false, urls[0]); urls.RemoveAt(0); }
        foreach (var u in urls) w.OpenTab(u);
        Front(w);
    }

    static void Front(Window w)
    {
        if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
        w.Activate(); w.Topmost = true; w.Topmost = false; w.Focus();
    }

    /// <summary>Uzdevumjoslas ikonas labā klikšķa saraksts: jauns logs, jauns inkognito logs</summary>
    public static void ApplyJumpList()
    {
        try
        {
            var exe = Environment.ProcessPath ?? "";
            var jl = new JumpList { ShowFrequentCategory = false, ShowRecentCategory = false };
            jl.JumpItems.Add(new JumpTask { Title = L.T("Jauns logs"), ApplicationPath = exe, Arguments = "--new-window", IconResourcePath = exe });
            jl.JumpItems.Add(new JumpTask { Title = L.T("Jauns inkognito logs"), ApplicationPath = exe, Arguments = "--incognito", IconResourcePath = exe });
            JumpList.SetJumpList(Application.Current, jl);
            jl.Apply();
        }
        catch (Exception ex) { App.Log(ex); }
    }
}
