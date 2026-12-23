using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Brauzer;

/// <summary>
/// Tēma «Izgriezums»: loga augšmalā virs aktīvās cilnes ir īsts iegriezums (caur to redzama darbvirsma).
/// Logs nav caurspīdīgs (WebView2 to neļauj), tāpēc maina loga reģionu. Maksimizētā logā iegriezuma nav –
/// citādi klikšķis ekrāna augšmalā trāpītu logam aiz pārlūka.
/// </summary>
public partial class MainWindow
{
    Int32Rect notch;                 // pēdējais iegriezums ierīces pikseļos (tukšs – nav)
    (int W, int H) notchSize;        // loga izmērs, kuram tas uzlikts
    bool notchFollow;                // cilne kustas (vilkšana, animācija) – seko katrā kadrā

    void InitNotch()
    {
        SourceInitialized += (_, _) => ((HwndSource)PresentationSource.FromVisual(this)!).AddHook(NotchHook);
        LayoutUpdated += (_, _) => UpdateNotch();
        Closed += (_, _) => Follow(false);
    }

    IntPtr NotchHook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        // WindowChrome, mainoties izmēram, uzliek savu (taisnstūra) reģionu – mūsējais jāuzliek no jauna
        if (msg == 0x47 && (Marshal.PtrToStructure<WindowPos>(l).Flags & 1) == 0 && !notch.IsEmpty)
        {
            notchSize = default;
            Dispatcher.BeginInvoke(UpdateNotch, System.Windows.Threading.DispatcherPriority.Render);
        }
        return IntPtr.Zero;
    }

    void Follow(bool on)
    {
        if (on == notchFollow) return;
        notchFollow = on;
        if (on) CompositionTarget.Rendering += NotchFrame; else CompositionTarget.Rendering -= NotchFrame;
    }
    void NotchFrame(object? s, EventArgs e) => UpdateNotch();

    void UpdateNotch()
    {
        var cut = ThemePacks.Current.Metrics.TabShape == "cut";
        if (!cut && notch.IsEmpty) { Follow(false); return; }
        if (WindowState != WindowState.Normal)
        {
            notch = default; notchSize = default; Follow(false); // reģionu šeit pārvalda WindowChrome
            return;
        }
        if (PresentationSource.FromVisual(this) is not HwndSource { CompositionTarget: { } ct } src || !GetWindowRect(src.Handle, out var r)) return;
        int w = r.R - r.L, h = r.B - r.T;
        var want = cut ? FindNotch(ct.TransformToDevice) : default;
        if (want.Equals(notch) && (want.IsEmpty || notchSize == (w, h))) return;
        notch = want; notchSize = (w, h);
        var rgn = CreateRectRgn(0, 0, w, h);
        if (!want.IsEmpty)
        {
            var hole = CreateRectRgn(want.X, 0, want.X + want.Width, want.Height);
            CombineRgn(rgn, rgn, hole, 4); // RGN_DIFF
            DeleteObject(hole);
        }
        if (SetWindowRgn(src.Handle, rgn, true) == 0) DeleteObject(rgn); // izdevās – reģions pieder Windows
    }

    Int32Rect FindNotch(Matrix dpi)
    {
        if (cur == null || !TopBar.IsVisible || TabStrip.ItemContainerGenerator.ContainerFromItem(cur) is not ContentPresenter c || !c.IsVisible
            || c.ContentTemplate?.FindName("tab", c) is not Border { IsVisible: true, ActualWidth: > 8 } tab)
        { Follow(false); return default; }
        Follow(c.RenderTransform is TranslateTransform t && (t.X != 0 || t.Y != 0));
        var a = dpi.Transform(tab.TranslatePoint(new Point(0, 0), this));
        var b = dpi.Transform(tab.TranslatePoint(new Point(tab.ActualWidth, 0), this));
        var top = (int)Math.Round(a.Y);
        // tikai pirmajā ciļņu rindā (un ne tad, ja cilni velk uz leju)
        if (top < 1 || a.Y > (ThemePacks.Current.Metrics.TabTop + 4) * dpi.M22) return default;
        int x0 = (int)Math.Round(a.X), x1 = (int)Math.Round(b.X);
        return new Int32Rect(x0, 0, x1 - x0, top);
    }

    [StructLayout(LayoutKind.Sequential)] struct WindowPos { public IntPtr Hwnd, After; public int X, Y, Cx, Cy; public uint Flags; }
    [StructLayout(LayoutKind.Sequential)] struct WinRect { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out WinRect r);
    [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool redraw);
    [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
    [DllImport("gdi32.dll")] static extern int CombineRgn(IntPtr dst, IntPtr a, IntPtr b, int mode);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
}
