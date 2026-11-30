using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Sopromat.Core.Shafts;

namespace Sopromat.App.Shafts;

/// <summary>Эпюры под чертежом вала: Mв, Mг, M, T, напряжения, прогиб, угол закручивания; подписи значений и расчётные сечения.</summary>
public sealed partial class ShaftView
{
    // ================= Эпюры =================

    private static (string title, string unit, double scale) BandInfo(ShaftDiagram d) => d switch
    {
        ShaftDiagram.Mv => ("Mв", "Н·м", 1),
        ShaftDiagram.Mh => ("Mг", "Н·м", 1),
        ShaftDiagram.M => ("M", "Н·м", 1),
        ShaftDiagram.T => ("T", "Н·м", 1),
        ShaftDiagram.Stress => ("σэкв", "МПа", 1 / MPa),
        ShaftDiagram.Twist => ("φ", "°", 180 / Math.PI),
        _ => ("f", "мм", 1 / mm),
    };

    /// <summary>Значение эпюры в точке (номинальное σэкв — по диаметру ступени, без пазов и концентраторов).</summary>
    private static double Value(ShaftDiagram d, ShaftStation s, Shaft shaft) => d switch
    {
        ShaftDiagram.Mv => s.Mv,
        ShaftDiagram.Mh => s.Mh,
        ShaftDiagram.M => s.M,
        ShaftDiagram.T => s.T,
        ShaftDiagram.Stress => NominalStress(s, shaft),
        ShaftDiagram.Twist => s.Phi,
        _ => s.W,
    };

    public static double NominalStress(ShaftStation s, Shaft shaft)
    {
        var st = shaft.Steps[shaft.StepAt(Math.Min(s.X, shaft.Length - 1e-12))];
        double d = st.Diameter, di = st.Bore;
        double a = Math.PI * (d * d - di * di) / 4, w = Math.PI * (Math.Pow(d, 4) - Math.Pow(di, 4)) / (32 * d);
        double sigma = s.M / w + Math.Abs(s.N) / a, tau = Math.Abs(s.T) / (2 * w);
        return Math.Sqrt(sigma * sigma + 4 * tau * tau);
    }

    private Color BandColor(ShaftDiagram d) => d switch
    {
        ShaftDiagram.Mv => C.DiagramM,
        ShaftDiagram.Mh => C.DiagramQ,
        ShaftDiagram.M => C.DiagramN,
        ShaftDiagram.T => C.Load,
        ShaftDiagram.Stress => C.StressBad,
        ShaftDiagram.Twist => C.Load,
        _ => C.Deformed,
    };

    private void DrawBand(DrawingContext ctx, ShaftDiagram d, ShaftResult r, Shaft shaft, Rect band)
    {
        var (title, unit, scale) = BandInfo(d);
        var color = BandColor(d);
        ctx.DrawLine(new Pen(C.GridPen.Brush, 1), new Point(0, band.Top), new Point(band.Right, band.Top));
        var pts = r.Stations.Select(s => (s.X, v: Value(d, s, shaft) * scale)).ToList();
        double max = pts.Select(p => Math.Abs(p.v)).DefaultIfEmpty(0).Max();
        double half = band.Height / 2 - 12;
        bool signed = d is ShaftDiagram.Mv or ShaftDiagram.Mh or ShaftDiagram.T or ShaftDiagram.Twist;
        // Знакопостоянные эпюры (M суммарный, σ, f) — от оси вниз на всю высоту полосы.
        double zero = signed ? band.Top + band.Height / 2 : band.Top + 10;
        double k = max > 0 ? (signed ? half : band.Height - 22) / max : 0;
        Point P(double x, double v) => new(X(x), zero + v * k);

        var fill = new SolidColorBrush(Color.FromArgb(PrintMode ? (byte)50 : (byte)60, color.R, color.G, color.B));
        var pen = new Pen(new SolidColorBrush(color), 1.4);
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(X(pts[0].X), zero), true);
            foreach (var p in pts) c.LineTo(P(p.X, p.v));
            c.LineTo(new Point(X(pts[^1].X), zero));
            c.EndFigure(true);
        }
        ctx.DrawGeometry(fill, null, g);
        var line = new StreamGeometry();
        using (var c = line.Open())
        {
            c.BeginFigure(P(pts[0].X, pts[0].v), false);
            foreach (var p in pts.Skip(1)) c.LineTo(P(p.X, p.v));
        }
        ctx.DrawGeometry(null, pen, line);
        ctx.DrawLine(new Pen(C.Bar, 1), new Point(X(0), zero), new Point(X(shaft.Length), zero));

        // Допускаемое напряжение — линией на эпюре σэкв.
        if (d == ShaftDiagram.Stress && r.AllowableStress > 0 && max > 0)
        {
            double ya = zero + r.AllowableStress / MPa * k;
            if (ya < band.Bottom - 2)
            {
                ctx.DrawLine(new Pen(new SolidColorBrush(C.StressBad), 1, new DashStyle(new double[] { 5, 3 }, 0)), new Point(X(0), ya), new Point(X(shaft.Length), ya));
                var t = Text($"[σ] = {r.AllowableStress / MPa:0}", 10, new SolidColorBrush(C.StressBad));
                ctx.DrawText(t, new Point(X(shaft.Length) - t.Width, ya - t.Height));
            }
        }

        // Подпись полосы и значения в характерных сечениях.
        var head = Text($"{title}, {unit}", 12, C.Text, bold: true);
        ctx.DrawRectangle(C.LabelBack, null, new Rect(6, band.Top + 4, head.Width + 8, head.Height + 2));
        ctx.DrawText(head, new Point(10, band.Top + 5));
        var ext = Text($"max {Num(pts.Max(p => p.v))}" + (signed ? $"\nmin {Num(pts.Min(p => p.v))}" : ""), 10, C.NodeId);
        ctx.DrawText(ext, new Point(10, band.Top + head.Height + 8));
        LabelValues(ctx, pts, P, color, max);
    }

    /// <summary>Подписи в изломах и экстремумах эпюры, без наложений.</summary>
    private void LabelValues(DrawingContext ctx, List<(double X, double v)> pts, Func<double, double, Point> P, Color color, double max)
    {
        if (max <= 0) return;
        var keys = new List<(double x, double v)>();
        for (int i = 0; i < pts.Count; i++)
        {
            double eps = 0.005 * max, a = Math.Abs(pts[i].v);
            // Скачок — значения слева и справа различаются; излом-экстремум — строго больше соседей с одной стороны.
            bool jump = i > 0 && Math.Abs(pts[i].X - pts[i - 1].X) < 1e-12 && Math.Abs(pts[i].v - pts[i - 1].v) > eps;
            bool jumpLeft = i + 1 < pts.Count && Math.Abs(pts[i + 1].X - pts[i].X) < 1e-12 && Math.Abs(pts[i + 1].v - pts[i].v) > eps;
            bool peak = i > 0 && i + 1 < pts.Count && a >= Math.Abs(pts[i - 1].v) && a >= Math.Abs(pts[i + 1].v) &&
                        (a > Math.Abs(pts[i - 1].v) + eps || a > Math.Abs(pts[i + 1].v) + eps);
            if ((peak || jump || jumpLeft) && a > 0.15 * max) keys.Add(pts[i]);
        }
        var brush = new SolidColorBrush(PrintMode ? color : Color.FromRgb((byte)Math.Min(255, color.R + 40), (byte)Math.Min(255, color.G + 40), (byte)Math.Min(255, color.B + 40)));
        var placed = new List<Rect>();
        var labelled = new List<double>();
        foreach (var (x, v) in keys.OrderByDescending(k => Math.Abs(k.v)))
        {
            if (labelled.Any(q => Math.Abs(q - v) <= 0.005 * max)) continue;   // одно значение — одна подпись
            var t = Text(Num(v), 10, brush);
            var p = P(x, v);
            var rect = new Rect(p.X - t.Width / 2, v >= 0 ? p.Y + 1 : p.Y - t.Height - 1, t.Width, t.Height);
            if (placed.Any(q => q.Inflate(3).Intersects(rect))) continue;
            placed.Add(rect);
            labelled.Add(v);
            ctx.DrawRectangle(C.LabelBack, null, rect.Inflate(1));
            ctx.DrawText(t, rect.TopLeft);
        }
    }

    /// <summary>Расчётные сечения: вертикальная пунктирная линия и запас S (красный — меньше требуемого).</summary>
    private void DrawSectionMarks(DrawingContext ctx, ShaftResult r, double geomH, double bottom, double height)
    {
        var placed = new List<Rect>();
        ctx.DrawLine(new Pen(C.GridPen.Brush, 1), new Point(0, bottom), new Point(Bounds.Width, bottom));
        var cap = Text("Запас S:", 10, C.NodeId);
        ctx.DrawText(cap, new Point(10, bottom + 3));
        placed.Add(new Rect(0, bottom, cap.Width + 14, height - bottom));
        foreach (var s in r.Sections.OrderBy(s => s.S))
        {
            bool bad = s.S < r.RequiredFatigueSafety || s.SigmaEq > r.AllowableStress;
            bool sel = SelectedX is { } sx && Math.Abs(sx - s.X) < 1e-7;
            var color = bad ? C.StressBad : sel ? C.Selection : C.StressOk;
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(sel ? (byte)255 : (byte)150, color.R, color.G, color.B)), sel ? 1.6 : 1,
                new DashStyle(new double[] { 3, 3 }, 0));
            ctx.DrawLine(pen, new Point(X(s.X), _axisY - 10), new Point(X(s.X), bottom));
            var t = Text(double.IsFinite(s.S) ? $"{s.S:0.0#}" : "—", 10, new SolidColorBrush(color), bold: sel || bad);
            var rect = new Rect(X(s.X) - t.Width / 2 - 2, bottom + 2, t.Width + 4, t.Height + 1);
            // Наименьшие запасы подписываются первыми; не помещающиеся рядом — пропускаются.
            if (placed.Any(q => q.Inflate(1).Intersects(rect))) continue;
            placed.Add(rect);
            ctx.DrawRectangle(C.LabelBack, null, rect);
            ctx.DrawText(t, rect.TopLeft + new Point(2, 0));
        }
    }
}
