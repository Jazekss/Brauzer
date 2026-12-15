using System;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Brauzer;

/// <summary>
/// Pipete veikala paplašinājumam «Krāsu pipete»: WebView2 iebūvētā EyeDropper uzreiz atceļas, tāpēc Brauzer pats
/// nofotografē lapu, parāda lupu virs tās un lapai atdod tikai izvēlēto krāsu (#RRGGBB) – attēls lapai netiek dots.
/// Pieprasījumu pieņem tikai cilnei, kurā nesen nospiesta paplašinājuma poga.
/// </summary>
public partial class MainWindow
{
    BrowserTab? eyeTab;
    DateTime eyeGrant;
    bool eyeBusy;

    /// <summary>Paplašinājuma poga nospiesta šajā cilnē – 10 minūtes tā drīkst prasīt pipeti</summary>
    internal void GrantEyeDropper(BrowserTab t) { eyeTab = t; eyeGrant = DateTime.Now; }

    async void OnEyeDropMessage(BrowserTab t)
    {
        var cw = t.Web.CoreWebView2;
        if (cw == null) return;
        string? hex = null;
        try
        {
            if (eyeBusy || t != cur || t != eyeTab || (DateTime.Now - eyeGrant).TotalMinutes > 10) return;
            eyeBusy = true;
            _ = cw.ExecuteScriptAsync("window.postMessage({bzEyeAck:1},'*')"); // paplašinājums zina, ka Brauzer pipete ir
            await System.Threading.Tasks.Task.Delay(60); // lai paslēptais panelis vairs nav uzņēmumā
            using var ms = new MemoryStream();
            await cw.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, ms);
            ms.Position = 0;
            var dec = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
            var conv = new FormatConvertedBitmap(dec, PixelFormats.Bgra32, null, 0);
            int w = conv.PixelWidth, h = conv.PixelHeight, stride = w * 4;
            var px = new byte[h * stride];
            conv.CopyPixels(px, stride, 0);
            var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, stride);
            bmp.Freeze();
            hex = PickColor(t.Web, bmp, px, w, h);
        }
        catch { }
        finally
        {
            eyeBusy = false;
            try { await cw.ExecuteScriptAsync("window.postMessage({bzEyeColor:" + JsonSerializer.Serialize(hex) + "},'*')"); } catch { }
        }
    }

    /// <summary>Pārklājums virs lapas ar lupu; atgriež #RRGGBB vai null (Esc / labā poga)</summary>
    string? PickColor(FrameworkElement web, BitmapSource bmp, byte[] px, int pw, int ph)
    {
        var src = PresentationSource.FromVisual(web);
        if (src?.CompositionTarget == null) return null;
        var tl = src.CompositionTarget.TransformFromDevice.Transform(web.PointToScreen(new Point(0, 0)));
        double W = web.ActualWidth, H = web.ActualHeight;
        string? result = null;
        string Hex(Point p)
        {
            int x = Math.Clamp((int)(p.X * pw / W), 0, pw - 1), y = Math.Clamp((int)(p.Y * ph / H), 0, ph - 1), i = y * pw * 4 + x * 4;
            return $"#{px[i + 2]:X2}{px[i + 1]:X2}{px[i]:X2}";
        }
        const double Lz = 140; const int N = 15; // lupa: 15×15 pikseļi
        var brush = new ImageBrush(bmp) { ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.NearestNeighbor);
        var lens = new Grid { Width = Lz, Height = Lz, IsHitTestVisible = false };
        lens.Children.Add(new Ellipse { Fill = brush });
        double cell = Lz / N;
        lens.Children.Add(new Rectangle { Width = cell + 2, Height = cell + 2, Stroke = Brushes.White, StrokeThickness = 1.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        lens.Children.Add(new Ellipse { Stroke = Brushes.White, StrokeThickness = 3, Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Opacity = .6 } });
        var sw = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(4), BorderBrush = Brushes.White, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 6, 0) };
        var txt = new TextBlock { Foreground = Brushes.White, FontFamily = new FontFamily("Consolas"), FontSize = 13 };
        var tag = new Border { Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x20, 0x20, 0x26)), CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 4, 8, 4), IsHitTestVisible = false,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { sw, txt } } };
        var canvas = new Canvas { Background = new ImageBrush(bmp) { Stretch = Stretch.Fill }, Cursor = Cursors.Cross };
        canvas.Children.Add(lens); canvas.Children.Add(tag);
        var hint = new Border { Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x20, 0x20, 0x26)), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 6, 12, 6), IsHitTestVisible = false,
            Child = new TextBlock { Foreground = Brushes.White, FontSize = 13, Text = L.T("Klikšķis paņem krāsu · Esc atceļ") } };
        Canvas.SetTop(hint, 12); canvas.Children.Add(hint);
        var win = new Window
        {
            Owner = this, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true,
            Left = tl.X, Top = tl.Y, Width = W, Height = H, Content = canvas, ShowActivated = true,
        };
        win.Loaded += (_, _) => Canvas.SetLeft(hint, (W - hint.ActualWidth) / 2);
        void Move(Point p)
        {
            double sx = p.X * pw / W, sy = p.Y * ph / H;
            brush.Viewbox = new Rect(Math.Floor(sx) - N / 2, Math.Floor(sy) - N / 2, N, N);
            double lx = p.X + 24, ly = p.Y + 24;
            if (lx + Lz > W) lx = p.X - 24 - Lz;
            if (ly + Lz + 34 > H) ly = p.Y - 24 - Lz - 34;
            Canvas.SetLeft(lens, lx); Canvas.SetTop(lens, ly);
            var hx = Hex(p);
            txt.Text = hx; sw.Background = (Brush)new BrushConverter().ConvertFrom(hx)!;
            Canvas.SetLeft(tag, lx + (Lz - 110) / 2); Canvas.SetTop(tag, ly + Lz + 6);
        }
        Move(Mouse.GetPosition(web) is var mp && mp.X >= 0 && mp.Y >= 0 && mp.X < W && mp.Y < H ? mp : new Point(W / 2, H / 2));
        canvas.MouseMove += (_, e) => Move(e.GetPosition(canvas));
        canvas.MouseLeftButtonUp += (_, e) => { result = Hex(e.GetPosition(canvas)); win.Close(); };
        canvas.MouseRightButtonUp += (_, _) => win.Close();
        win.KeyDown += (_, e) => { if (e.Key == Key.Escape) win.Close(); };
        win.Deactivated += (_, _) => { if (win.IsVisible) win.Close(); };
        win.ShowDialog();
        return result;
    }
}
