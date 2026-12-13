using System.Windows;
using System.Windows.Controls;

namespace Brauzer;

/// <summary>
/// Ciļņu josla vienā vai vairākās rindās. Pirmā rinda beidzas pirms loga pogām (FirstRowReserve),
/// nākamās rindas iet līdz loga malai. Pēc pēdējās cilnes atstāj vietu "+" pogai (Trailing) un paziņo tās vietu (End).
/// </summary>
public class TabRowsPanel : Panel
{
    public double FirstRowReserve { get; set; } = 150;
    public double Trailing { get; set; } = 40;
    /// <summary>Kur beidzas pēdējā cilne (tur novieto "+")</summary>
    public Point End { get; private set; }
    public double RowHeight { get; private set; } = 40;
    public int Rows { get; private set; } = 1;
    public event Action? Arranged;

    protected override Size MeasureOverride(Size available)
    {
        foreach (UIElement c in InternalChildren) c.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var w = double.IsInfinity(available.Width) ? 4000 : available.Width;
        var (rows, _, rh) = Layout(w, null);
        return new Size(w, rows * rh);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var (rows, end, rh) = Layout(final.Width, (c, r) => c.Arrange(r));
        End = end; RowHeight = rh; Rows = rows;
        Arranged?.Invoke();
        return new Size(final.Width, rows * rh);
    }

    (int Rows, Point End, double RowHeight) Layout(double width, Action<UIElement, Rect>? place)
    {
        double rh = 40;
        foreach (UIElement c in InternalChildren) if (c.DesiredSize.Width > 0.5) rh = Math.Max(rh, c.DesiredSize.Height);
        double x = 0; var row = 0;
        double RowW(int r) => r == 0 ? width - FirstRowReserve : width;
        foreach (UIElement c in InternalChildren)
        {
            var w = c.DesiredSize.Width;
            if (w <= 0.5) { place?.Invoke(c, new Rect(x, row * rh, 0, rh)); continue; }
            if (x > 0 && x + w > RowW(row) + 0.5) { row++; x = 0; }
            place?.Invoke(c, new Rect(x, row * rh, w, rh));
            x += w;
        }
        if (x > 0 && x + Trailing > RowW(row) + 0.5) { row++; x = 0; }
        return (row + 1, new Point(x, row * rh), rh);
    }

    /// <summary>Cik rindu vajag šiem platumiem (tas pats izkārtojums, ko izmanto panelis)</summary>
    public static int CountRows(IEnumerable<double> widths, double width, double firstReserve, double trailing)
    {
        double x = 0; var row = 0;
        double RowW(int r) => r == 0 ? width - firstReserve : width;
        foreach (var w in widths)
        {
            if (w <= 0.5) continue;
            if (x > 0 && x + w > RowW(row) + 0.5) { row++; x = 0; }
            x += w;
        }
        if (x > 0 && x + trailing > RowW(row) + 0.5) row++;
        return row + 1;
    }
}
