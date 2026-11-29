using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Sopromat.Core.Shafts;

namespace Sopromat.App.Shafts;

/// <summary>Эпюра под валом.</summary>
public enum ShaftDiagram { Mv, Mh, M, T, Stress, Deflection, Twist }

/// <summary>
/// Вал «как на чертеже» (ступени, фаски, галтели, пазы, шлицы, ступицы, канавки, опоры, нагрузки)
/// и под ним — эпюры в том же масштабе по длине: Mв, Mг, M, T, σэкв, прогиб.
/// Вертикальная линия курсора показывает значения в сечении; расчётные сечения отмечены запасом S.
/// </summary>
public sealed class ShaftView : Control
{
    private const double mm = 1e-3, MPa = 1e6;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly Typeface Font = new(FontFamily.Default);
    private static readonly Typeface Bold = new(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);

    private ShaftDocument? _doc;
    private Point? _mouse;

    public bool PrintMode { get; set; }
    /// <summary>Какие эпюры показывать (в этом порядке).</summary>
    public HashSet<ShaftDiagram> Diagrams { get; } = new() { ShaftDiagram.Mv, ShaftDiagram.Mh, ShaftDiagram.M, ShaftDiagram.T, ShaftDiagram.Stress };
    /// <summary>Выделенное расчётное сечение (x, м) — подсвечивается.</summary>
    public double? SelectedX { get; set; }
    /// <summary>Выделенный в таблице элемент вала — участок [a; b], м (точка — a = b): подсвечивается на чертеже.</summary>
    public (double a, double b)? Highlight { get; set; }
    /// <summary>Щелчок по валу или эпюре: координата x, м.</summary>
    public event Action<double>? Clicked;

    private SchemeColors C => PrintMode ? SchemeColors.Print : SchemeColors.Screen;

    public ShaftDocument? Document
    {
        get => _doc;
        set
        {
            if (_doc is not null) _doc.Changed -= InvalidateVisual;
            _doc = value;
            if (_doc is not null) _doc.Changed += InvalidateVisual;
            InvalidateVisual();
        }
    }

    public ShaftView()
    {
        ClipToBounds = true;
        Focusable = true;
    }

    // ---- Масштаб: один по длине для вала и эпюр ----
    private double _ox, _s, _axisY;
    private const double LeftMargin = 92, RightMargin = 30;
    private double X(double x) => _ox + x * _s;
    private double WorldX(double px) => (px - _ox) / _s;

    public override void Render(DrawingContext ctx)
    {
        ctx.FillRectangle(C.ViewBackground, new Rect(Bounds.Size));
        var shaft = _doc?.Shaft;
        if (shaft is null || shaft.Steps.Count == 0 || shaft.Length <= 0) return;
        double width = Bounds.Width, height = Bounds.Height;
        double L = shaft.Length, maxD = shaft.Steps.Max(s => s.Diameter);

        var shown = Enum.GetValues<ShaftDiagram>().Where(Diagrams.Contains).ToList();
        if (_doc!.Result is null) shown.Clear();
        const double marksH = 20;   // полоса подписей расчётных сечений внизу
        double geomMax = shown.Count == 0 ? height - 20 : Math.Max(170, (height - marksH) * 0.52);
        // Вал в истинных пропорциях: масштаб по длине ограничен и высотой полосы вала (над валом — подписи нагрузок,
        // под ним — опоры, крутящий момент и размерная цепь).
        const double above = 54, below = 78;
        _s = Math.Min((width - LeftMargin - RightMargin) / L, (geomMax - above - below) / maxD);
        _s = Math.Max(_s, 1e-6);
        _ox = LeftMargin + ((width - LeftMargin - RightMargin) - L * _s) / 2;
        double geomH = Math.Min(geomMax, maxD * _s + above + below);
        _axisY = above + maxD / 2 * _s;

        DrawShaft(ctx, shaft);
        if (!PrintMode && Highlight is { } hl)
        {
            double r0 = maxD / 2 * _s + 14;
            var sel = new SolidColorBrush(Color.FromArgb(50, C.Selection.R, C.Selection.G, C.Selection.B));
            var pen = new Pen(new SolidColorBrush(C.Selection), 1.5);
            double xa = X(Math.Min(hl.a, hl.b)), xb = X(Math.Max(hl.a, hl.b));
            if (xb - xa < 3) { xa -= 2; xb += 2; }
            var rect = new Rect(xa, _axisY - r0, xb - xa, 2 * r0);
            ctx.DrawRectangle(sel, pen, rect);
        }

        var r = _doc.Result;
        if (r is not null && shown.Count > 0)
        {
            double bandH = (height - geomH - 8 - marksH) / shown.Count;
            double y = geomH + 4;
            foreach (var d in shown)
            {
                DrawBand(ctx, d, r, shaft, new Rect(0, y, width, bandH));
                y += bandH;
            }
            DrawSectionMarks(ctx, r, geomH, height - marksH, height);
        }
        else if (_doc.Error is { } err && !PrintMode)
        {
            var ft = Text(err, 12, new SolidColorBrush(C.StressBad), maxWidth: width - 40);
            ctx.DrawText(ft, new Point(20, geomH + 16));
        }

        if (!PrintMode && _mouse is { } m && m.X >= _ox && m.X <= X(L)) DrawCursor(ctx, shaft, r, m.X, height);
    }

    // ================= Вал =================

    /// <summary>Верхний контур вала (x, радиус) с фасками и галтелями; низ — зеркально.</summary>
    private static List<(double x, double y)> Profile(Shaft shaft)
    {
        var p = new List<(double x, double y)>();
        void Arc(double cx, double cy, double r, double a0, double a1)
        {
            const int n = 8;
            for (int k = 0; k <= n; k++)
            {
                double a = (a0 + (a1 - a0) * k / n) * Math.PI / 180;
                p.Add((cx + r * Math.Cos(a), cy + r * Math.Sin(a)));
            }
        }
        var st = shaft.Steps;
        double x0 = 0;
        for (int i = 0; i < st.Count; i++)
        {
            var s = st[i]; double R = s.Diameter / 2, b = x0 + s.Length;
            if (i == 0)
            {
                p.Add((0, 0));
                double c = Math.Min(s.ChamferLeft, Math.Min(R, s.Length / 2));
                p.Add((0, R - c)); if (c > 0) p.Add((c, R));
            }
            if (i + 1 < st.Count)
            {
                var n = st[i + 1]; double Rn = n.Diameter / 2, rf = Math.Min(s.FilletRight, Math.Abs(Rn - R));
                if (Rn > R)
                {
                    double c = Math.Min(n.ChamferLeft, Math.Min(Rn - R - rf, n.Length / 2));
                    if (rf > 0) Arc(b - rf, R + rf, rf, -90, 0); else p.Add((b, R));
                    p.Add((b, Rn - Math.Max(c, 0))); if (c > 0) p.Add((b + c, Rn));
                }
                else if (Rn < R)
                {
                    double c = Math.Min(s.ChamferRight, Math.Min(R - Rn - rf, s.Length / 2));
                    if (c > 0) { p.Add((b - c, R)); p.Add((b, R - c)); } else p.Add((b, R));
                    if (rf > 0) Arc(b + rf, Rn + rf, rf, 180, 270); else p.Add((b, Rn));
                }
                else p.Add((b, R));
            }
            else
            {
                double c = Math.Min(s.ChamferRight, Math.Min(R, s.Length / 2));
                if (c > 0) p.Add((b - c, R));
                p.Add((b, R - c)); p.Add((b, 0));
            }
            x0 = b;
        }
        return p;
    }

    private Point G(double x, double y) => new(X(x), _axisY - y * _s);

    private void DrawShaft(DrawingContext ctx, Shaft shaft)
    {
        var profile = Profile(shaft);
        var steel = PrintMode ? (IBrush)new SolidColorBrush(Color.FromRgb(225, 228, 232)) : new SolidColorBrush(Color.FromRgb(74, 84, 98));
        var outline = new Pen(C.Bar, 1.4);
        var thin = new Pen(C.Symbol, 0.8);
        var cut = C.ViewBackground;

        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(G(profile[0].x, profile[0].y), true);
            foreach (var q in profile.Skip(1)) g.LineTo(G(q.x, q.y));
            for (int k = profile.Count - 1; k >= 0; k--) g.LineTo(G(profile[k].x, -profile[k].y));
            g.EndFigure(true);
        }
        ctx.DrawGeometry(steel, outline, geo);

        // Линии ступеней (видимые рёбра переходов).
        double x0 = 0;
        for (int i = 0; i + 1 < shaft.Steps.Count; i++)
        {
            x0 += shaft.Steps[i].Length;
            double r = Math.Min(shaft.Steps[i].Diameter, shaft.Steps[i + 1].Diameter) / 2;
            ctx.DrawLine(thin, G(x0, r), G(x0, -r));
        }
        // Отверстия — штриховыми.
        var hidden = new Pen(C.Symbol, 0.8, new DashStyle(new double[] { 4, 3 }, 0));
        x0 = 0;
        foreach (var s in shaft.Steps)
        {
            if (s.Bore > 0)
            {
                ctx.DrawLine(hidden, G(x0, s.Bore / 2), G(x0 + s.Length, s.Bore / 2));
                ctx.DrawLine(hidden, G(x0, -s.Bore / 2), G(x0 + s.Length, -s.Bore / 2));
            }
            x0 += s.Length;
        }

        foreach (var j in shaft.Joints) DrawJoint(ctx, shaft, j, steel, outline, cut);

        // Осевая линия.
        var axis = new Pen(new SolidColorBrush(C.Load), 0.8, new DashStyle(new double[] { 14, 3, 2, 3 }, 0));
        ctx.DrawLine(axis, new Point(X(0) - 12, _axisY), new Point(X(shaft.Length) + 12, _axisY));

        // Диаметры над ступенями и длины — цепочкой под валом.
        double maxR = shaft.Steps.Max(s => s.Diameter) / 2;
        x0 = 0;
        double dimY = _axisY + maxR * _s + 66;
        var dimPen = new Pen(C.NodeId, 0.8);
        ctx.DrawLine(dimPen, new Point(X(0), dimY), new Point(X(shaft.Length), dimY));
        for (int i = 0; i < shaft.Steps.Count; i++)
        {
            var s = shaft.Steps[i];
            double w = s.Length * _s, cx = X(x0 + s.Length / 2);
            var dl = Text($"⌀{s.Diameter / mm:0.#}", 11, C.Text);
            if (dl.Width < w - 2) ctx.DrawText(dl, new Point(cx - dl.Width / 2, _axisY - s.Diameter / 2 * _s - dl.Height - 1));
            var ll = Text($"{s.Length / mm:0.#}", 10, C.NodeId);
            if (ll.Width < w - 2) ctx.DrawText(ll, new Point(cx - ll.Width / 2, dimY - ll.Height - 1));
            ctx.DrawLine(dimPen, new Point(X(x0), dimY - 4), new Point(X(x0), dimY + 4));
            x0 += s.Length;
        }
        ctx.DrawLine(dimPen, new Point(X(x0), dimY - 4), new Point(X(x0), dimY + 4));

        foreach (var (b, i) in shaft.Bearings.Select((b, i) => (b, i))) DrawBearing(ctx, shaft, b, i);
        foreach (var l in shaft.Loads) DrawLoad(ctx, shaft, l);
    }

    private void DrawJoint(DrawingContext ctx, Shaft shaft, ShaftJoint j, IBrush steel, IPen outline, IBrush cut)
    {
        double R = shaft.DiameterAt(Math.Min(j.Start + j.Length / 2, shaft.Length - 1e-9)) / 2;
        switch (j.Kind)
        {
            case JointKind.Keyway:
            {
                var rect = new Rect(G(j.Start, R), G(j.End, R - j.Depth));
                ctx.DrawRectangle(cut, outline, rect);
                break;
            }
            case JointKind.StraightSpline or JointKind.InvoluteSpline:
            {
                var pen = new Pen(C.Bar, 0.7);
                double step = Math.Max(4 / _s, j.Length / 40);
                for (double x = j.Start; x <= j.End + 1e-12; x += step)
                {
                    ctx.DrawLine(pen, G(x, R), G(x, R - j.Depth));
                    ctx.DrawLine(pen, G(x, -R), G(x, -R + j.Depth));
                }
                var dash = new Pen(C.Bar, 0.7, new DashStyle(new double[] { 3, 2 }, 0));
                ctx.DrawLine(dash, G(j.Start, R - j.Depth), G(j.End, R - j.Depth));
                ctx.DrawLine(dash, G(j.Start, -R + j.Depth), G(j.End, -R + j.Depth));
                break;
            }
            case JointKind.PressFit:
            {
                double h = Math.Max(R * 0.45, 4 / _s);
                var hub = new SolidColorBrush(Color.FromArgb(PrintMode ? (byte)60 : (byte)70, C.Preview.R, C.Preview.G, C.Preview.B));
                var pen = new Pen(new SolidColorBrush(C.Preview), 1);
                ctx.DrawRectangle(hub, pen, new Rect(G(j.Start, R + h), G(j.End, R)));
                ctx.DrawRectangle(hub, pen, new Rect(G(j.Start, -R), G(j.End, -R - h)));
                if (j.Note.Length > 0)
                {
                    var t = Text(j.Note, 10, new SolidColorBrush(C.Preview));
                    var p = G(j.Start + j.Length / 2, R + h);
                    if (t.Width < j.Length * _s + 30) ctx.DrawText(t, new Point(p.X - t.Width / 2, p.Y - t.Height - 1));
                }
                return;
            }
            default:
            {
                double w = Math.Max(j.Width, 1.5 / _s);
                ctx.DrawRectangle(cut, outline, new Rect(G(j.Start, R + 0.2 / _s), G(j.Start + w, R - j.Depth)));
                ctx.DrawRectangle(cut, outline, new Rect(G(j.Start, -R + j.Depth), G(j.Start + w, -R - 0.2 / _s)));
                break;
            }
        }
    }

    private void DrawBearing(DrawingContext ctx, Shaft shaft, ShaftBearing b, int index)
    {
        double R = shaft.DiameterAt(Math.Min(b.X, shaft.Length - 1e-9)) / 2;
        var top = G(b.X, -R);
        var pen = new Pen(C.Symbol, 1.3);
        // Схематично: треугольник опоры; осевая — с штриховкой основания, плавающая — с катками.
        var tri = new StreamGeometry();
        using (var g = tri.Open())
        {
            g.BeginFigure(top + new Point(0, 2), true);
            g.LineTo(top + new Point(-8, 16)); g.LineTo(top + new Point(8, 16));
            g.EndFigure(true);
        }
        ctx.DrawGeometry(C.SymbolFill, pen, tri);
        if (b.Axial)
        {
            ctx.DrawLine(pen, top + new Point(-12, 18), top + new Point(12, 18));
            for (int k = -12; k < 12; k += 4) ctx.DrawLine(new Pen(C.Symbol, 0.8), top + new Point(k, 22), top + new Point(k + 4, 18));
        }
        else
        {
            ctx.DrawEllipse(null, pen, top + new Point(-4, 19), 2.3, 2.3);
            ctx.DrawEllipse(null, pen, top + new Point(4, 19), 2.3, 2.3);
            ctx.DrawLine(pen, top + new Point(-12, 22.5), top + new Point(12, 22.5));
        }
        var t = Text((index == 0 ? "A" : index == 1 ? "B" : $"{(char)('A' + index)}") + (b.Axial ? " (фикс.)" : ""), 10, new SolidColorBrush(C.Reaction));
        ctx.DrawText(t, top + new Point(12, 2));
    }

    private void DrawLoad(DrawingContext ctx, Shaft shaft, ShaftLoad l)
    {
        double R = shaft.DiameterAt(Math.Min(l.X, shaft.Length - 1e-9)) / 2;
        var brush = new SolidColorBrush(C.Load);
        var pen = new Pen(brush, 1.6);
        var surf = G(l.X, R);
        var lines = new List<string>();
        if (l.Fv != 0)
        {
            // Стрелка к поверхности вала (Fv < 0 — вниз).
            bool down = l.Fv < 0;
            var tip = down ? surf : G(l.X, -R);
            var tail = tip + new Point(0, down ? -34 : 34);
            Arrow(ctx, pen, tail, tip);
            lines.Add($"Fв {Num(l.Fv)} Н");
        }
        if (l.Fh != 0)
        {
            // Сила из плоскости чертежа: ⊙ — на нас, ⊗ — от нас.
            var c = G(l.X, 0);
            ctx.DrawEllipse(null, pen, c, 6, 6);
            if (l.Fh > 0) ctx.DrawEllipse(brush, null, c, 2, 2);
            else { ctx.DrawLine(pen, c + new Point(-4, -4), c + new Point(4, 4)); ctx.DrawLine(pen, c + new Point(-4, 4), c + new Point(4, -4)); }
            lines.Add($"Fг {Num(l.Fh)} Н");
        }
        if (l.Fa != 0)
        {
            var a = surf + new Point(0, -6);
            Arrow(ctx, pen, a + new Point(l.Fa > 0 ? -26 : 26, 0), a);
            lines.Add($"Fa {Num(l.Fa)} Н");
        }
        if (l.T != 0)
        {
            // Крутящий момент — дуга со стрелкой у правого края метки.
            var c = G(l.X, -R) + new Point(0, 30);
            var arc = new StreamGeometry();
            using (var g = arc.Open())
            {
                g.BeginFigure(c + new Point(-9, 0), false);
                g.ArcTo(c + new Point(9, 0), new Size(9, 5), 0, false, SweepDirection.CounterClockwise);
            }
            ctx.DrawGeometry(null, pen, arc);
            Arrow(ctx, pen, c + new Point(6, 3.5), c + new Point(9, 0), head: 5);
            var tt = Text($"T {Num(l.T)} Н·м", 10, brush);
            ctx.DrawText(tt, c + new Point(-tt.Width / 2, 6));
        }
        if (l.Mv != 0 || l.Mh != 0) lines.Add($"M {Num(l.Mv)}/{Num(l.Mh)} Н·м");
        if (lines.Count > 0)
        {
            var ft = Text((l.Note.Length > 0 ? l.Note + ": " : "") + string.Join(", ", lines), 10, brush);
            var at = new Point(Math.Clamp(X(l.X) + 4, 2, Math.Max(2, Bounds.Width - ft.Width - 4)), _axisY - shaft.Steps.Max(s => s.Diameter) / 2 * _s - 52);
            ctx.DrawRectangle(C.LabelBack, null, new Rect(at, new Size(ft.Width, ft.Height)).Inflate(1));
            ctx.DrawText(ft, at);
        }
    }

    private static void Arrow(DrawingContext ctx, IPen pen, Point from, Point to, double head = 7)
    {
        ctx.DrawLine(pen, from, to);
        var d = to - from; double len = Math.Sqrt(d.X * d.X + d.Y * d.Y);
        if (len < 1e-9) return;
        var u = new Point(d.X / len, d.Y / len); var n = new Point(-u.Y, u.X);
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(to, true);
            c.LineTo(to - u * head + n * head * 0.45);
            c.LineTo(to - u * head - n * head * 0.45);
            c.EndFigure(true);
        }
        ctx.DrawGeometry(pen.Brush, null, g);
    }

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

    // ================= Курсор =================

    private void DrawCursor(DrawingContext ctx, Shaft shaft, ShaftResult? r, double px, double height)
    {
        double x = Math.Clamp(WorldX(px), 0, shaft.Length);
        ctx.DrawLine(new Pen(new SolidColorBrush(C.Hover), 1), new Point(px, 0), new Point(px, height));
        var st = shaft.Steps[shaft.StepAt(Math.Min(x, shaft.Length - 1e-12))];
        var lines = new List<string> { $"x = {x / mm:0.0} мм,  ⌀{st.Diameter / mm:0.#}" };
        if (r is not null)
        {
            var s = r.Stations.MinBy(q => Math.Abs(q.X - x));
            lines.Add($"Mв {Num(s.Mv)}  Mг {Num(s.Mh)}  M {Num(s.M)} Н·м");
            lines.Add($"T {Num(s.T)} Н·м   σэкв {NominalStress(s, shaft) / MPa:0.0} МПа   f {s.W / mm:0.000} мм");
        }
        var t = Text(string.Join("\n", lines), 11, C.Text);
        double bx = px + 12 + t.Width + 10 > Bounds.Width ? px - t.Width - 22 : px + 12;
        var rect = new Rect(bx, (_mouse?.Y ?? 20) + 14, t.Width + 10, t.Height + 6);
        if (rect.Bottom > Bounds.Height) rect = rect.Translate(new Vector(0, Bounds.Height - rect.Bottom - 4));
        ctx.DrawRectangle(C.LabelBack, new Pen(new SolidColorBrush(C.Hover), 1), rect);
        ctx.DrawText(t, rect.TopLeft + new Point(5, 3));
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _mouse = e.GetPosition(this);
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _mouse = null;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_doc?.Shaft is not { } shaft || _s <= 0) return;
        double x = WorldX(e.GetPosition(this).X);
        if (x >= -1e-3 && x <= shaft.Length + 1e-3) Clicked?.Invoke(Math.Clamp(x, 0, shaft.Length));
    }

    // ================= Текст =================

    private static string Num(double v)
    {
        double a = Math.Abs(v);
        if (a < 5e-7) return "0";
        string f = a >= 1000 ? "0" : a >= 100 ? "0.#" : a >= 10 ? "0.##" : "0.###";
        return v.ToString(f, Inv);
    }

    private static FormattedText Text(string s, double size, IBrush brush, bool bold = false, double maxWidth = 0)
    {
        var ft = new FormattedText(s, Inv, FlowDirection.LeftToRight, bold ? Bold : Font, size, brush);
        if (maxWidth > 0) ft.MaxTextWidth = maxWidth;
        return ft;
    }
}
