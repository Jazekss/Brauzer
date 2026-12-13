using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Brauzer;

/// <summary>"Jauna cilne" pogas / izvēlnes vienuma turēšana 3 sekundes atver inkognito cilni.</summary>
public partial class MainWindow
{
    const double HoldSeconds = 3;

    /// <summary>Pievieno elementam turēšanu: īss klikšķis darbojas kā parasti, turot 3 s – atver inkognito cilni.</summary>
    internal void HoldForIncognito(FrameworkElement el)
    {
        DispatcherTimer? timer = null, hint = null;
        bool fired = false;
        void Stop()
        {
            timer?.Stop(); hint?.Stop(); timer = hint = null;
            el.BeginAnimation(OpacityProperty, null);
        }
        el.PreviewMouseLeftButtonDown += (_, _) =>
        {
            Stop(); fired = false;
            hint = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            hint.Tick += (_, _) =>
            {
                hint?.Stop();
                Toast(L.T("Turi, lai atvērtu inkognito cilni"));
                el.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.35, TimeSpan.FromSeconds(HoldSeconds - 0.6)));
            };
            hint.Start();
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(HoldSeconds) };
            timer.Tick += (_, _) =>
            {
                Stop(); fired = true;
                if (el is MenuItem mi) CloseMenus(mi);
                OpenTab("", incognito: true);
            };
            timer.Start();
        };
        el.PreviewMouseLeftButtonUp += (_, e) =>
        {
            Stop();
            if (fired) { e.Handled = true; fired = false; }
        };
        el.MouseLeave += (_, _) => { if (!fired) Stop(); };
    }

    static void CloseMenus(MenuItem mi)
    {
        DependencyObject? p = mi;
        while (p != null)
        {
            if (p is ContextMenu cm) { cm.IsOpen = false; return; }
            p = LogicalTreeHelper.GetParent(p) ?? System.Windows.Media.VisualTreeHelper.GetParent(p);
        }
    }
}
