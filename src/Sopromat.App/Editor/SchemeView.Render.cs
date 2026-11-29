using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Sopromat.Core.Editing;
using Sopromat.Core.Model;
using Sopromat.Core.Results;

namespace Sopromat.App.Editor;
/// <summary>Холст схемы: отрисовка модели — сетка, стержни, узлы, опоры, шарниры, нагрузки, легенда.</summary>
public sealed partial class SchemeView
{
    // ================= Отрисовка =================

    public override void Render(DrawingContext ctx)
    {
        ctx.FillRectangle(Back, new Rect(Bounds.Size));
        if (_doc is null) return;
        var m = _doc.Model;
        _loadAnchors.Clear();

        if (ShowGrid) DrawGrid(ctx);
        // Подписи не должны ложиться на узлы и их номера.
        _occupied.Clear(); _valueLabels.Clear();
        foreach (var n in m.Nodes)
        {
            var np = ToScreen(n.X, n.Y);
            _occupied.Add(new Rect(np.X - 7, np.Y - 7, 14, 14));
            if (ShowNodeIds) _occupied.Add(new Rect(np.X + 4, np.Y - 17, 8 + 6 * n.Id.ToString(CultureInfo.InvariantCulture).Length, 13));
        }
        // Опоры: символ (со стороны опорной поверхности) и дуга реактивного момента у заделки.
        foreach (var sp in m.Supports)
        {
            if (!Ix.Nodes.TryGetValue(sp.NodeId, out var sn)) continue;
            var p0 = ToScreen(sn.X, sn.Y);
            double ang = sp.Angle * Math.PI / 180;
            var down = new Point(Math.Sin(ang), Math.Cos(ang));   // от узла к основанию опоры
            var c0 = p0 + down * 18;
            _occupied.Add(new Rect(c0.X - 17, c0.Y - 16, 34, 32));
            if (sp.FixRz && ReactionsVisible && ActiveResult is not null) _occupied.Add(new Rect(p0.X - 26, p0.Y - 26, 52, 52));
        }

        var result = ActiveResult;
        if (result is not null && View is ResultView.N or ResultView.Q or ResultView.M)
        {
            if (ShowEnvelope && _doc.Result is { } all) DrawEnvelope(ctx, all);
            else DrawDiagrams(ctx, result);
        }
        if (View == ResultView.Stress) DrawStrength(ctx);
        if (View == ResultView.Buckling) DrawBuckling(ctx);

        // Подсветка под курсором для активного инструмента
        var hover = PrintMode ? null : Settings.Tool switch
        {
            Tool.Select or Tool.Delete => HitTest(_mouse),
            Tool.Hinge or Tool.PointLoad or Tool.DistributedLoad or Tool.Temperature => NearestBar(_mouse, 8) is { } hb ? new Selection.BarSel(hb.bar.Id) : null,
            Tool.Support or Tool.NodalLoad or Tool.Settlement => NearestNode(_mouse, 10) is { } hn ? new Selection.NodeSel(hn.Id) : null,
            _ => null,
        };

        var bars = m.Bars.Where(Drawable).ToList();
        foreach (var bar in bars)
        {
            var (a, b) = BarScreen(bar);
            if (!PrintMode && _doc.IsBarSelected(bar.Id)) ctx.DrawLine(SelPen, a, b);
            else if (hover is Selection.BarSel hbar && hbar.Id == bar.Id) ctx.DrawLine(HoverPen, a, b);
            ctx.DrawLine(View == ResultView.Sections ? SectionPen(bar.SectionId) : BarPen, a, b);
        }

        if (result is not null && View == ResultView.Deformed) DrawDeformed(ctx, result);

        foreach (var bar in bars) DrawHinges(ctx, bar);
        foreach (var s in m.Supports)
            if (Ix.Nodes.ContainsKey(s.NodeId)) DrawSupport(ctx, s);

        foreach (var n in m.Nodes)
        {
            var p = ToScreen(n.X, n.Y);
            bool sel = !PrintMode && _doc.IsNodeSelected(n.Id);
            bool hov = hover is Selection.NodeSel hn2 && hn2.Id == n.Id;
            if (sel || hov) ctx.DrawEllipse(null, sel ? SelPen : HoverPen, p, 7, 7);
            ctx.FillRectangle(C.Bar, new Rect(p.X - 2.5, p.Y - 2.5, 5, 5));
            if (ShowNodeIds) Text(ctx, n.Id.ToString(CultureInfo.InvariantCulture), p + new Point(5, -16), 10, C.NodeId);
        }

        if (ShowBarIds)
            foreach (var bar in bars)
            {
                var (a, b) = BarScreen(bar);
                var mid = (a + b) / 2;
                var label = Measure(bar.Id.ToString(CultureInfo.InvariantCulture), 10);
                var r = new Rect(mid.X - label.Width / 2 - 3, mid.Y - label.Height / 2 - 1, label.Width + 6, label.Height + 2);
                ctx.DrawRectangle(C.SymbolFill, ThinPen, r);
                ctx.DrawText(label, new Point(r.X + 3, r.Y + 1));
            }

        // На виде «Сечения» — только конструкция, без нагрузок и реакций.
        if (ShowLoads && LoadsInContext && View != ResultView.Sections) DrawLoads(ctx);
        if (result is not null && ReactionsVisible) DrawReactions(ctx, result);

        // Предпросмотр стержня и маркер привязки
        if (Settings.Tool is Tool.Bar or Tool.Node && _panStart is null)
        {
            var (sx, sy) = Snap(_mouse);
            var sp = ToScreen(sx, sy);
            if (Settings.Tool == Tool.Bar && _chainStart is { } cs)
            {
                var a = ToScreen(cs.x, cs.y);
                ctx.DrawLine(PreviewPen, a, sp);
                double len = Math.Sqrt((sx - cs.x) * (sx - cs.x) + (sy - cs.y) * (sy - cs.y));
                Text(ctx, $"L = {Units.Short(Units.L.From(len))} {Units.L.Label}", sp + new Point(10, 6), 11, PreviewPen.Brush!);
            }
            ctx.DrawRectangle(null, PreviewPen, new Rect(sp.X - 4, sp.Y - 4, 8, 8));
        }
        if (_dragNode is not null && _dragTarget is { } dt)
            ctx.DrawRectangle(null, PreviewPen, new Rect(ToScreen(dt.x, dt.y) - new Point(5, 5), new Size(10, 10)));

        if (_boxStart is { } bs && _panStart is null)
        {
            bool crossing = _mouse.X < bs.X;
            var color = crossing ? C.Reaction : C.Preview;
            var pen = new Pen(new SolidColorBrush(color), 1, crossing ? new DashStyle(new double[] { 4, 3 }, 0) : null);
            ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(30, color.R, color.G, color.B)), pen, new Rect(bs, _mouse).Normalize());
        }

        // Изменяемая система: узел, которому не хватает связи.
        if (!PrintMode && _doc.MechanismNode is { } mn && Ix.Nodes.TryGetValue(mn, out var mech))
        {
            var mp = ToScreen(mech.X, mech.Y);
            var pen = new Pen(new SolidColorBrush(C.StressBad), 2, new DashStyle(new double[] { 3, 2 }, 0));
            ctx.DrawEllipse(null, pen, mp, 14, 14);
            Text(ctx, "не закреплён", mp + new Point(16, 4), 11, new SolidColorBrush(C.StressBad));
        }

        DrawLegend(ctx, result);
        if (!PrintMode) DrawBanner(ctx);
    }

    // ================= Подсказка «что дальше» и раскраска по сечениям =================

    /// <summary>Текст подсказки следующего шага (только на экране).</summary>
    public string? Banner { get; set; }

    private static readonly Color[] SectionColors =
    {
        Color.FromRgb(86, 156, 214), Color.FromRgb(214, 157, 86), Color.FromRgb(110, 180, 110), Color.FromRgb(190, 110, 190),
        Color.FromRgb(200, 90, 90), Color.FromRgb(90, 190, 190), Color.FromRgb(190, 190, 90), Color.FromRgb(150, 150, 220),
    };
    private readonly Dictionary<int, IPen> _sectionPens = new();

    private Color SectionColor(int sectionId)
    {
        int i = _doc is null ? 0 : _doc.Model.Sections.FindIndex(s => s.Id == sectionId);
        return SectionColors[(i < 0 ? 0 : i) % SectionColors.Length];
    }

    private IPen SectionPen(int sectionId)
    {
        var c = SectionColor(sectionId);
        int key = (int)c.ToUInt32();
        if (!_sectionPens.TryGetValue(key, out var pen)) _sectionPens[key] = pen = new Pen(new SolidColorBrush(c), 4);
        return pen;
    }

    private void DrawBanner(DrawingContext ctx)
    {
        if (string.IsNullOrEmpty(Banner) || _doc is null) return;
        bool empty = _doc.Model.Nodes.Count == 0;
        var ft = Measure(Banner, empty ? 15 : 12);
        ft.MaxTextWidth = Math.Max(200, Math.Min(empty ? 560 : 900, Bounds.Width - 60));
        if (empty) ft.TextAlignment = TextAlignment.Center;
        double w = (empty ? ft.MaxTextWidth : ft.Width) + 24, h = ft.Height + 12;
        var r = empty
            ? new Rect((Bounds.Width - w) / 2, (Bounds.Height - h) / 2, w, h)
            : new Rect((Bounds.Width - w) / 2, Bounds.Height - h - 10, w, h);
        ctx.DrawRectangle(C.LabelBack, new Pen(new SolidColorBrush(C.Preview), 1), r);
        ctx.DrawText(ft, new Point(r.X + 12, r.Y + 6));
    }

    private void DrawGrid(DrawingContext ctx)
    {
        double step = Settings.GridStep > 0 ? Settings.GridStep : 0.5;
        while (step * _scale < 12) step *= 2;
        var (x0, y1) = ToWorld(new Point(0, 0));
        var (x1, y0) = ToWorld(new Point(Bounds.Width, Bounds.Height));
        for (double x = Math.Floor(x0 / step) * step; x <= x1; x += step)
        {
            var p = ToScreen(x, 0);
            ctx.DrawLine(Math.Abs(x) < step / 2 ? AxisPen : GridPen, new Point(p.X, 0), new Point(p.X, Bounds.Height));
        }
        for (double y = Math.Floor(y0 / step) * step; y <= y1; y += step)
        {
            var p = ToScreen(0, y);
            ctx.DrawLine(Math.Abs(y) < step / 2 ? AxisPen : GridPen, new Point(0, p.Y), new Point(Bounds.Width, p.Y));
        }
    }

    private void DrawHinges(DrawingContext ctx, Bar bar)
    {
        var (a, b) = BarScreen(bar);
        double len = Dist(a, b);
        if (len < 1) return;
        var dir = (b - a) / len;
        if (bar.StartHinge) ctx.DrawEllipse(C.SymbolFill, ThinPen, a + dir * 8, 3.5, 3.5);
        if (bar.EndHinge) ctx.DrawEllipse(C.SymbolFill, ThinPen, b - dir * 8, 3.5, 3.5);
    }

    private void DrawSupport(DrawingContext ctx, Support s)
    {
        var n = NodeById(s.NodeId);
        var p = ToScreen(n.X, n.Y);
        double a = s.Angle * Math.PI / 180;
        // Оси опоры на экране: xs вдоль опорной поверхности, down — в сторону основания (−ys).
        var xs = new Point(Math.Cos(a), -Math.Sin(a));
        var down = new Point(Math.Sin(a), Math.Cos(a));
        Point P(double u, double v) => p + xs * u + down * v;

        void Ground(double v, double half)
        {
            ctx.DrawLine(ThinPen, P(-half, v), P(half, v));
            for (double u = -half + 3; u <= half; u += 5) ctx.DrawLine(ThinPen, P(u, v), P(u - 5, v + 5));
        }

        bool pinned = s.FixX && s.FixY && !s.FixRz, roller = !s.FixX && s.FixY && !s.FixRz;
        bool fixedSup = s.FixX && s.FixY && s.FixRz, slider = !s.FixX && s.FixY && s.FixRz;

        if (pinned || roller)
        {
            // Шарнир опоры — кружок под стержнем: стержень проходит над ним сплошным (не разрезан) и может поворачиваться.
            var tri = Poly(true, P(0, 7), P(-8, 19), P(8, 19));
            ctx.DrawGeometry(C.SymbolFill, ThinPen, tri);
            ctx.DrawEllipse(C.SymbolFill, ThinPen, P(0, 4), 3.5, 3.5);
            if (roller)
            {
                // Подвижная — на двух катках по опорной плоскости.
                ctx.DrawEllipse(C.SymbolFill, ThinPen, P(-4.5, 21.5), 2.5, 2.5);
                ctx.DrawEllipse(C.SymbolFill, ThinPen, P(4.5, 21.5), 2.5, 2.5);
                Ground(24, 11);
            }
            else Ground(19, 11);
        }
        else if (fixedSup)
        {
            ctx.DrawLine(ThickPen, P(-12, 0), P(12, 0));
            Ground(0, 12);
        }
        else if (slider)
        {
            ctx.DrawLine(ThickPen, P(-10, 0), P(10, 0));
            ctx.DrawEllipse(C.SymbolFill, ThinPen, P(-5, 4), 3, 3);
            ctx.DrawEllipse(C.SymbolFill, ThinPen, P(5, 4), 3, 3);
            Ground(7, 11);
        }
        else
        {
            // Нестандартный набор связей: отдельные опорные стержни.
            if (s.FixY) { ctx.DrawLine(ThinPen, P(0, 0), P(0, 16)); ctx.DrawEllipse(C.SymbolFill, ThinPen, P(0, 16), 2.5, 2.5); }
            if (s.FixX) { ctx.DrawLine(ThinPen, P(0, 0), P(-16, 0)); ctx.DrawEllipse(C.SymbolFill, ThinPen, P(-16, 0), 2.5, 2.5); }
            if (s.FixRz) ctx.DrawRectangle(null, ThinPen, new Rect(p.X - 5, p.Y - 5, 10, 10));
        }

        // Пружины — зигзаг по направлению связи.
        void Spring(Point dir)
        {
            var nrm = new Point(-dir.Y, dir.X);
            var pts = new List<Point> { p };
            for (int i = 1; i <= 6; i++) pts.Add(p + dir * (4 + i * 3) + nrm * (i % 2 == 0 ? 4 : -4));
            pts.Add(p + dir * 26);
            ctx.DrawGeometry(null, ThinPen, Poly(false, pts.ToArray()));
            ctx.DrawLine(ThinPen, p + dir * 26 + nrm * 7, p + dir * 26 - nrm * 7);
        }
        if (s.SpringY > 0 && !s.FixY) Spring(down);
        if (s.SpringX > 0 && !s.FixX) Spring(xs * -1);
        if (s.SpringRz > 0 && !s.FixRz) ctx.DrawEllipse(null, ThinPen, p, 9, 9);
    }

    private void DrawLoads(DrawingContext ctx)
    {
        var lc = ActiveLoadCase;
        if (lc is null || _doc is null) return;
        var m = _doc.Model;
        double qMax = lc.Loads.OfType<BarDistributedLoad>().Select(d => Math.Max(Math.Abs(d.Q1), Math.Abs(d.Q2))).DefaultIfEmpty(1).Max();
        if (qMax == 0) qMax = 1;

        for (int i = 0; i < lc.Loads.Count; i++)
        {
            bool sel = _doc.Selected is Selection.LoadSel ls && ls.CaseId == lc.Id && ls.Index == i;
            var pen = sel ? new Pen(SelPen.Brush, 2.5) : LoadPen;
            var brush = sel ? SelPen.Brush! : LoadBrush;
            switch (lc.Loads[i])
            {
                case NodalLoad nl when Ix.Nodes.ContainsKey(nl.NodeId):
                {
                    var node = NodeById(nl.NodeId);
                    var p = ToScreen(node.X, node.Y);
                    var anchor = ForceArrow(ctx, p, nl.Fx, nl.Fy, pen, brush);
                    if (nl.Mz != 0) anchor ??= MomentArc(ctx, p, nl.Mz, pen, brush);
                    if (anchor is { } an) _loadAnchors.Add((an, lc.Id, i));
                    break;
                }
                case BarPointLoad bp when Ix.Bars.GetValueOrDefault(bp.BarId) is { } bar && Drawable(bar):
                {
                    Ix.TryGeometry(bar, out var g);
                    var (x1, y1, x2, y2) = g;
                    double len = Ix.Length(bar), c = (x2 - x1) / len, s = (y2 - y1) / len;
                    var p = ToScreen(x1 + c * bp.Position, y1 + s * bp.Position);
                    var (fx, fy) = LoadGeometry.GlobalForce(bp, c, s);
                    var anchor = ForceArrow(ctx, p, fx, fy, pen, brush);
                    if (bp.Mz != 0) anchor ??= MomentArc(ctx, p, bp.Mz, pen, brush);
                    if (anchor is { } an) _loadAnchors.Add((an, lc.Id, i));
                    break;
                }
                case BarDistributedLoad dl when Ix.Bars.GetValueOrDefault(dl.BarId) is { } bar && Drawable(bar):
                {
                    var anchor = DistributedArrows(ctx, bar, dl, qMax, pen, brush);
                    if (anchor is { } an) _loadAnchors.Add((an, lc.Id, i));
                    break;
                }
                case BarTemperatureLoad tl when Ix.Bars.GetValueOrDefault(tl.BarId) is { } bar && Drawable(bar):
                {
                    // Подпись у середины стержня со стороны −y местных осей (сверху обычно рисуются нагрузки).
                    var (a, b) = BarScreen(bar);
                    var d = b - a; double len = Math.Max(1, Math.Sqrt(d.X * d.X + d.Y * d.Y));
                    var normal = new Point(d.Y / len, -d.X / len);   // +y местной оси на экране
                    var label = $"t {tl.DeltaT:+0.#;−0.#;0}°" + (tl.Gradient != 0 ? $"  Δ {tl.Gradient:+0.#;−0.#}°" : "");
                    var ft = Measure(label, 11, sel ? SelPen.Brush : new SolidColorBrush(C.StressBad));
                    var at = (a + b) / 2 - normal * 16 - new Point(ft.Width / 2, ft.Height / 2);
                    ctx.FillRectangle(C.LabelBack, new Rect(at, new Size(ft.Width, ft.Height)).Inflate(2));
                    ctx.DrawText(ft, at);
                    _loadAnchors.Add((at + new Point(ft.Width / 2, ft.Height / 2), lc.Id, i));
                    break;
                }
                case SupportDisplacement sd when Ix.Nodes.ContainsKey(sd.NodeId):
                {
                    var node = NodeById(sd.NodeId);
                    var p = ToScreen(node.X, node.Y);
                    double dl = Math.Sqrt(sd.Dx * sd.Dx + sd.Dy * sd.Dy);
                    var dash = new Pen(brush, 1.4, new DashStyle(new double[] { 3, 2 }, 0));
                    Point anchor = p + new Point(-30, 10);
                    if (dl > 0)
                    {
                        var dir = new Point(sd.Dx / dl, -sd.Dy / dl);
                        var from = p + dir * 8; var to = p + dir * 36;
                        ctx.DrawLine(dash, from, to);
                        Arrow(ctx, to - dir * 6, to, pen, brush);
                        anchor = to;
                    }
                    var text = (dl > 0 ? $"Δ {dl / Units.mm:0.##} мм" : "") + (sd.Rz != 0 ? $" φ {sd.Rz * 1e3:0.##} мрад" : "");
                    Text(ctx, text.Trim(), anchor + new Point(4, -6), 11, brush);
                    _loadAnchors.Add((anchor, lc.Id, i));
                    break;
                }
            }
        }
    }

    /// <summary>Стрелка силы с остриём в точке p. Возвращает точку для выделения (хвост).</summary>
    private Point? ForceArrow(DrawingContext ctx, Point p, double fx, double fy, IPen pen, IBrush brush, double length = 42)
    {
        double f = Math.Sqrt(fx * fx + fy * fy);
        if (f < 1e-9) return null;
        var dir = new Point(fx / f, -fy / f); // экранное направление
        var tip = p - dir * 3;
        var tail = tip - dir * length;
        Arrow(ctx, tail, tip, pen, brush);
        Text(ctx, $"{Units.Short(Units.F.From(f))} {Units.F.Label}", tail + new Point(4, -14), 11, brush);
        return tail;
    }

    private Point MomentArc(DrawingContext ctx, Point p, double mz, IPen pen, IBrush brush)
    {
        const double r = 18;
        // Дуга 270°, стрелка по направлению момента (против часовой — положительный).
        double sign = Math.Sign(mz);
        var pts = new List<Point>();
        for (int k = 0; k <= 24; k++)
        {
            double t = (-135 + 270.0 * k / 24) * Math.PI / 180 * sign;
            pts.Add(p + new Point(Math.Cos(t) * r, -Math.Sin(t) * r));
        }
        ctx.DrawGeometry(null, pen, Poly(false, pts.ToArray()));
        Arrow(ctx, pts[^2], pts[^1], pen, brush, 0);
        Text(ctx, $"{Units.Short(Units.Mo.From(Math.Abs(mz)))} {Units.Mo.Label}", p + new Point(r + 2, -r - 12), 11, brush);
        return pts[0];
    }

    private Point? DistributedArrows(DrawingContext ctx, Bar bar, BarDistributedLoad d, double qMax, IPen pen, IBrush brush)
    {
        Ix.TryGeometry(bar, out var g);
        var (x1, y1, x2, y2) = g;
        double len = Ix.Length(bar), c = (x2 - x1) / len, s = (y2 - y1) / len;
        double a = d.Start, b = d.End ?? len;
        (double dx, double dy) dir = LoadGeometry.Direction(d.Direction, c, s);
        var sdir = new Point(dir.dx, -dir.dy);
        int count = Math.Clamp((int)((b - a) * _scale / 18) + 1, 2, 300);
        Point? first = null;
        var tails = new List<Point>();
        for (int k = 0; k < count; k++)
        {
            double pos = a + (b - a) * k / (count - 1);
            double q = d.Q1 + (d.Q2 - d.Q1) * (pos - a) / Math.Max(b - a, 1e-12);
            var basePt = ToScreen(x1 + c * pos, y1 + s * pos);
            double l = 8 + 22 * Math.Abs(q) / qMax;
            // Стрелки приходят к стержню с той стороны, откуда действует нагрузка.
            double sg = q >= 0 ? 1 : -1;
            var tail = basePt - sdir * (sg * l);
            tails.Add(tail);
            if (Math.Abs(q) > 1e-9) Arrow(ctx, tail, basePt - sdir * (sg * 2), pen, brush, 5);
            first ??= tail;
        }
        ctx.DrawGeometry(null, pen, Poly(false, tails.ToArray()));
        string label = Math.Abs(d.Q1 - d.Q2) < 1e-9
            ? $"q = {Units.Short(Units.Q.From(d.Q1))} {Units.Q.Label}"
            : $"q = {Units.Short(Units.Q.From(d.Q1))}…{Units.Short(Units.Q.From(d.Q2))} {Units.Q.Label}";
        if (d.Projected) label += " (на проекцию)";
        Text(ctx, label, tails[tails.Count / 2] + new Point(4, -16), 11, brush);
        return tails[tails.Count / 2];
    }

    // ---- Примитивы ----

    private static void Arrow(DrawingContext ctx, Point tail, Point tip, IPen pen, IBrush brush, double headLength = 8)
    {
        if (headLength > 0) ctx.DrawLine(pen, tail, tip);
        var d = tip - tail;
        double len = Math.Sqrt(d.X * d.X + d.Y * d.Y);
        if (len < 1e-6) return;
        var u = d / len;
        var nrm = new Point(-u.Y, u.X);
        double h = headLength > 0 ? headLength : 8;
        var head = Poly(true, tip, tip - u * h + nrm * (h * 0.4), tip - u * h - nrm * (h * 0.4));
        ctx.DrawGeometry(brush, null, head);
    }

    private static StreamGeometry Poly(bool closed, params Point[] pts)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(pts[0], closed);
        for (int i = 1; i < pts.Length; i++) c.LineTo(pts[i]);
        c.EndFigure(closed);
        return g;
    }

    private FormattedText Measure(string text, double size, IBrush? brush = null) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, size, brush ?? C.Text);

    private void Text(DrawingContext ctx, string text, Point at, double size, IBrush brush) =>
        ctx.DrawText(Measure(text, size, brush), at);
}
