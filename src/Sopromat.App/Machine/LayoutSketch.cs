using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Sopromat.App.Machine;

/// <summary>
/// Эскиз расположения в плоскости стыка: болты (кружки с номерами) или сварные швы (отрезки),
/// центр группы, точка приложения силы, наиболее нагруженный болт или точка шва — выделены.
/// Координаты — мм, ось y вверх.
/// </summary>
public sealed class LayoutSketch : Control
{
    public IReadOnlyList<(double x, double y)> Points { get; set; } = Array.Empty<(double, double)>();
    public IReadOnlyList<(double x1, double y1, double x2, double y2)> Lines { get; set; } = Array.Empty<(double, double, double, double)>();
    public (double x, double y)? Center { get; set; }
    public (double x, double y)? Force { get; set; }
    public int? Critical { get; set; }
    public (double x, double y)? CriticalPoint { get; set; }

    public override void Render(DrawingContext ctx)
    {
        var c = SchemeColors.Screen;
        ctx.FillRectangle(c.ViewBackground, new Rect(Bounds.Size));
        var xs = Points.Select(p => p.x).Concat(Lines.SelectMany(l => new[] { l.x1, l.x2 })).Concat(Force is { } f ? new[] { f.x } : Array.Empty<double>()).ToList();
        var ys = Points.Select(p => p.y).Concat(Lines.SelectMany(l => new[] { l.y1, l.y2 })).Concat(Force is { } g ? new[] { g.y } : Array.Empty<double>()).ToList();
        if (xs.Count == 0) return;
        double minX = xs.Min(), maxX = xs.Max(), minY = ys.Min(), maxY = ys.Max();
        double w = Math.Max(maxX - minX, 1), h = Math.Max(maxY - minY, 1);
        double s = Math.Min((Bounds.Width - 60) / w, (Bounds.Height - 60) / h);
        double ox = Bounds.Width / 2 - (minX + maxX) / 2 * s, oy = Bounds.Height / 2 + (minY + maxY) / 2 * s;
        Point P(double x, double y) => new(ox + x * s, oy - y * s);
        var typeface = new Typeface(FontFamily.Default);
        void Label(string t, Point at, IBrush b) =>
            ctx.DrawText(new FormattedText(t, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 11, b), at);

        var axis = new Pen(new SolidColorBrush(c.Axis), 1, new DashStyle(new double[] { 6, 3 }, 0));
        if (Center is { } cc)
        {
            ctx.DrawLine(axis, P(cc.x, minY) + new Point(0, 18), P(cc.x, maxY) - new Point(0, 18));
            ctx.DrawLine(axis, P(minX, cc.y) - new Point(18, 0), P(maxX, cc.y) + new Point(18, 0));
        }
        var hot = new SolidColorBrush(c.StressBad);
        for (int i = 0; i < Lines.Count; i++)
        {
            var l = Lines[i];
            ctx.DrawLine(new Pen(new SolidColorBrush(c.DiagramM), 6), P(l.x1, l.y1), P(l.x2, l.y2));
            Label((i + 1).ToString(), (P(l.x1, l.y1) + P(l.x2, l.y2)) / 2 + new Point(6, 4), c.Text);
        }
        for (int i = 0; i < Points.Count; i++)
        {
            var p = P(Points[i].x, Points[i].y);
            bool crit = Critical == i;
            ctx.DrawEllipse(crit ? hot : new SolidColorBrush(c.DiagramM), new Pen(c.Bar, 1.2), p, 8, 8);
            Label((i + 1).ToString(), p + new Point(10, -16), crit ? hot : c.Text);
        }
        if (CriticalPoint is { } cp) ctx.DrawEllipse(null, new Pen(hot, 2), P(cp.x, cp.y), 9, 9);
        if (Force is { } fp)
        {
            var at = P(fp.x, fp.y);
            ctx.DrawLine(new Pen(new SolidColorBrush(c.Load), 2), at + new Point(-8, -8), at + new Point(8, 8));
            ctx.DrawLine(new Pen(new SolidColorBrush(c.Load), 2), at + new Point(-8, 8), at + new Point(8, -8));
            Label("сила", at + new Point(10, 2), new SolidColorBrush(c.Load));
        }
    }
}
