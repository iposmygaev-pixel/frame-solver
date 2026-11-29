using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Sopromat.Core.Editing;
using Sopromat.Core.Model;
using Sopromat.Core.Results;

namespace Sopromat.App.Editor;
/// <summary>Холст схемы: отрисовка результатов — эпюры, деформированная схема, реакции, проверка прочности.</summary>
public sealed partial class SchemeView
{
    // ---- Эпюры ----

    private void DrawDiagrams(DrawingContext ctx, LoadCaseResult result)
    {
        var quantity = View switch { ResultView.N => Quantity.N, ResultView.Q => Quantity.Q, _ => Quantity.M };
        var (color, unit) = DiagramStyle(View);
        var fill = new SolidColorBrush(Color.FromArgb(55, color.R, color.G, color.B));
        var outline = new Pen(new SolidColorBrush(color), 1.4);
        var hatch = new Pen(new SolidColorBrush(Color.FromArgb(110, color.R, color.G, color.B)), 0.8);
        var textBrush = new SolidColorBrush(color);

        if (!ReferenceEquals(_diagramKey.result, result) || _diagramKey.quantity != quantity)
        {
            // Экстремумы M берём из готовых сводок; для N и Q (линейны или параболичны на участках) хватает точек эпюры.
            var summaries = quantity == Quantity.M ? _doc!.SummaryFor(result).ToDictionary(x => x.BarId) : null;
            _diagramData = result.Bars.Values.AsParallel().AsOrdered().Select(b =>
            {
                var pts = b.Sample(quantity, 25);
                var ext = summaries is not null ? summaries[b.BarId].M : FromSamples(pts);
                return (b, pts, ext);
            }).ToList();
            _diagramKey = (result, quantity);
        }
        var data = _diagramData;
        double max = data.Select(d => Math.Max(Math.Abs(d.ext.Max), Math.Abs(d.ext.Min))).DefaultIfEmpty(0).Max();
        if (max < 1e-9) return;
        double k = 55 * DiagramScale / max;
        // M откладывается на растянутом волокне (−y местной оси), N и Q — по +y.
        double sign = quantity == Quantity.M ? -1 : 1;

        foreach (var (br, pts, ext) in data)
        {
            var bar = Ix.Bars.GetValueOrDefault(br.BarId);
            if (bar is null) continue;
            var (a, b2) = BarScreen(bar);
            if (quantity == Quantity.N && bar.IsTruss)
            {
                // Ферменный стержень: цвет по знаку (синий — растяжение, красный — сжатие) и значение.
                double n = br.Evaluate(Quantity.N, br.Length / 2);
                if (Math.Abs(n) < 1e-6 * max) continue;
                var c = n > 0 ? C.Tension : C.Compression;
                ctx.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(170, c.R, c.G, c.B)), 6), a, b2);
                double lenN = Dist(a, b2);
                var dirN = lenN > 0 ? (b2 - a) / lenN : new Point(1, 0);
                var mid = (a + b2) / 2 + new Point(-br.Sin, -br.Cos) * 12 + dirN * Math.Min(28, lenN / 4);
                var ftN = Measure(Units.Short(Units.F.From(n)), 11, new SolidColorBrush(c));
                var posN = mid - new Point(ftN.Width / 2, ftN.Height / 2);
                ctx.FillRectangle(C.LabelBack, new Rect(posN, new Size(ftN.Width, ftN.Height)));
                ctx.DrawText(ftN, posN);
                continue;
            }
            var along = new Point(br.Cos * _scale, -br.Sin * _scale);
            var ey = new Point(-br.Sin, -br.Cos);
            Point Base(double x) => a + along * x;
            Point Ord(double x, double v) => Base(x) + ey * (v * k * sign);

            var poly = new List<Point> { Base(0) };
            poly.AddRange(pts.Select(pt => Ord(pt.X, pt.Value)));
            poly.Add(Base(br.Length));
            ctx.DrawGeometry(fill, null, Poly(true, poly.ToArray()));
            foreach (var pt in pts) ctx.DrawLine(hatch, Base(pt.X), Ord(pt.X, pt.Value));
            ctx.DrawGeometry(null, outline, Poly(false, pts.Select(pt => Ord(pt.X, pt.Value)).ToArray()));

            // Подписи: концы и внутренние экстремумы.
            var labels = new List<(double x, double v)> { (0, pts[0].Value), (br.Length, pts[^1].Value) };
            foreach (var (x, v) in new[] { (ext.XMax, ext.Max), (ext.XMin, ext.Min) })
                if (x > 1e-3 * br.Length && x < br.Length * (1 - 1e-3)) labels.Add((x, v));
            // Скачки в точках разрыва
            foreach (double bx in br.Breakpoints.Skip(1).SkipLast(1))
            {
                double l = br.Evaluate(quantity, bx, Side.Left), r = br.Evaluate(quantity, bx, Side.Right);
                labels.Add((bx, l));
                if (Math.Abs(l - r) > 1e-6 * max) labels.Add((bx, r));
            }
            foreach (var (x, v) in labels)
            {
                if (Math.Abs(v) < 1e-4 * max) continue;
                string text = Units.Short(unit.From(v));
                var o = Ord(x, v);
                // То же значение в той же точке уже подписано соседним стержнем (угол рамы) — не повторяем.
                if (_valueLabels.Any(q => q.text == text && Dist(q.at, o) < 24)) continue;
                var ft = Measure(text, 11, textBrush);
                var dirOut = ey * (Math.Sign(v * sign) == 0 ? 1 : Math.Sign(v * sign));
                var along1 = along / Math.Max(_scale, 1e-12);
                // Кандидаты: снаружи эпюры, дальше наружу, со сдвигом вдоль стержня.
                var candidates = new[]
                {
                    o + dirOut * 8, o + dirOut * 22, o + along1 * (ft.Width * 0.6 + 6) + dirOut * 8,
                    o - along1 * (ft.Width * 0.6 + 6) + dirOut * 8, o + dirOut * 36,
                    o + along1 * (ft.Width * 0.6 + 34) + dirOut * 8, o - along1 * (ft.Width * 0.6 + 34) + dirOut * 8,
                };
                if (PlaceLabel(ft, candidates) is not { } pos) continue;
                _valueLabels.Add((text, o));
                ctx.FillRectangle(C.LabelBack, new Rect(pos, new Size(ft.Width, ft.Height)));
                ctx.DrawText(ft, pos);
            }
        }
        _legendExtra = $"{View}, {unit.Label}: max {Units.Short(unit.From(data.Max(d => d.ext.Max)))}, min {Units.Short(unit.From(data.Min(d => d.ext.Min)))}";
    }

    private string? _legendExtra;

    /// <summary>Занятые подписями и символами области экрана (на один кадр).</summary>
    private readonly List<Rect> _occupied = new();
    private readonly List<(string text, Point at)> _valueLabels = new();

    /// <summary>Первое свободное место для подписи из кандидатов (центры) или null; место помечается занятым.</summary>
    private Point? PlaceLabel(FormattedText ft, IEnumerable<Point> centers)
    {
        foreach (var c in centers)
        {
            var rect = new Rect(c.X - ft.Width / 2, c.Y - ft.Height / 2, ft.Width, ft.Height);
            if (_occupied.Any(r => r.Intersects(rect.Inflate(1)))) continue;
            _occupied.Add(rect);
            return rect.TopLeft;
        }
        return null;
    }

    private static Extremum FromSamples(IReadOnlyList<DiagramPoint> pts)
    {
        var min = pts.MinBy(p => p.Value); var max = pts.MaxBy(p => p.Value);
        return new Extremum(min.Value, min.X, max.Value, max.X);
    }

    // Кэш эпюр и деформированной схемы: пересчёт только при смене результата или вида, а не на каждое движение мыши.
    private (LoadCaseResult? result, Quantity quantity) _diagramKey;
    private List<(BarResult bar, IReadOnlyList<DiagramPoint> pts, Extremum ext)> _diagramData = new();
    private LoadCaseResult? _deformedKey;
    private List<(BarResult bar, (double x, (double Dx, double Dy) d)[] pts)> _deformedData = new();

    private (AnalysisResult? result, Quantity quantity) _envelopeKey;
    private IReadOnlyDictionary<int, IReadOnlyList<EnvelopePoint>> _envelope = new Dictionary<int, IReadOnlyList<EnvelopePoint>>();

    /// <summary>Огибающая эпюра по всем загружениям и сочетаниям: max — сплошной линией, min — штриховой.</summary>
    private void DrawEnvelope(DrawingContext ctx, AnalysisResult all)
    {
        var quantity = View switch { ResultView.N => Quantity.N, ResultView.Q => Quantity.Q, _ => Quantity.M };
        if (!ReferenceEquals(_envelopeKey.result, all) || _envelopeKey.quantity != quantity)
        {
            _envelope = Envelope.Of(all, quantity);
            _envelopeKey = (all, quantity);
        }
        var (color, unit) = DiagramStyle(View);
        var fill = new SolidColorBrush(Color.FromArgb(45, color.R, color.G, color.B));
        var maxPen = new Pen(new SolidColorBrush(color), 1.5);
        var minPen = new Pen(new SolidColorBrush(color), 1.5, new DashStyle(new double[] { 5, 3 }, 0));
        var textBrush = new SolidColorBrush(color);
        double max = _envelope.Values.SelectMany(v => v).Select(p => Math.Max(Math.Abs(p.Max), Math.Abs(p.Min))).DefaultIfEmpty(0).Max();
        if (max < 1e-9) return;
        double k = 55 * DiagramScale / max;
        double sign = quantity == Quantity.M ? -1 : 1;
        var placed = new List<Rect>();

        foreach (var (barId, pts) in _envelope)
        {
            var bar = Ix.Bars.GetValueOrDefault(barId);
            if (bar is null || !Drawable(bar) || pts.Count < 2) continue;
            var (a, b) = BarScreen(bar);
            double len = Ix.Length(bar), c = (b.X - a.X) / Dist(a, b), s = (b.Y - a.Y) / Dist(a, b);
            var along = new Point(c * _scale, s * _scale);
            var ey = new Point(s, -c);   // экранное направление местной оси y
            Point Base(double x) => a + along * x;
            Point Ord(double x, double v) => Base(x) + ey * (v * k * sign);

            foreach (var (pick, pen) in new (Func<EnvelopePoint, double>, IPen)[] { (p => p.Max, maxPen), (p => p.Min, minPen) })
            {
                var poly = new List<Point> { Base(0) };
                poly.AddRange(pts.Select(p => Ord(p.X, pick(p))));
                poly.Add(Base(len));
                ctx.DrawGeometry(fill, null, Poly(true, poly.ToArray()));
                ctx.DrawGeometry(null, pen, Poly(false, pts.Select(p => Ord(p.X, pick(p))).ToArray()));
            }

            // Подписи: наибольшее и наименьшее значение по стержню.
            var hi = pts.MaxBy(p => p.Max); var lo = pts.MinBy(p => p.Min);
            foreach (var (x, v) in new[] { (hi.X, hi.Max), (lo.X, lo.Min) })
            {
                if (Math.Abs(v) < 1e-4 * max) continue;
                var ft = Measure(Units.Short(unit.From(v)), 11, textBrush);
                var o = Ord(x, v);
                var dirOut = ey * (Math.Sign(v * sign) == 0 ? 1 : Math.Sign(v * sign));
                var pos = o + dirOut * 8 - new Point(ft.Width / 2, ft.Height / 2);
                var rect = new Rect(pos, new Size(ft.Width, ft.Height));
                if (placed.Any(r => r.Intersects(rect))) continue;
                placed.Add(rect);
                ctx.FillRectangle(C.LabelBack, rect);
                ctx.DrawText(ft, pos);
            }
        }
        double gMax = _envelope.Values.SelectMany(v => v).Max(p => p.Max), gMin = _envelope.Values.SelectMany(v => v).Min(p => p.Min);
        _legendExtra = $"Огибающая {View} по всем загружениям и сочетаниям, {unit.Label}: max {Units.Short(unit.From(gMax))}, min {Units.Short(unit.From(gMin))} (min — штрихом)";
    }

    private IPen BucklingPen => C.BucklingPen;

    /// <summary>Форма потери устойчивости активного загружения и λкр в легенде.</summary>
    private void DrawBuckling(DrawingContext ctx)
    {
        var doc = _doc!;
        if (doc.IsStabilityCalculating) { _legendExtra = "Устойчивость: идёт расчёт…"; return; }
        var st = ActiveStability;
        if (st is null) { _legendExtra = doc.StabilityError ?? "Устойчивость: нет результата (расчёт не выполнен)"; return; }
        if (st.CriticalFactor is not { } lambda)
        {
            _legendExtra = "Сжатых элементов нет — при этом загружении потеря устойчивости невозможна";
            return;
        }
        double k = 45 * DiagramScale / _scale;   // наибольшее смещение формы — около 45 пикселей
        foreach (var pts in st.Mode.Values)
        {
            if (pts.Count < 2) continue;
            var screen = pts.Select(p => ToScreen(p.X + p.Dx * k, p.Y + p.Dy * k)).ToArray();
            ctx.DrawGeometry(null, BucklingPen, Poly(false, screen));
        }
        double required = doc.Model.Design.StabilitySafetyFactor;
        _legendExtra = $"Форма потери устойчивости: λкр = {lambda:F2} (нагрузка × {lambda:F2})" +
                       (lambda < required ? $" — меньше [nу] = {required:0.##}!" : $", [nу] = {required:0.##}");
    }

    private void DrawStrength(DrawingContext ctx)
    {
        var list = _doc!.Strength;
        if (list.Count == 0) return;
        foreach (var b in list)
        {
            var bar = Ix.Bars.GetValueOrDefault(b.BarId);
            if (bar is null) continue;
            var (a, e) = BarScreen(bar);
            double k = b.Utilization;
            var c = b.Status == Core.Design.StrengthStatus.NoData ? C.StressNoData
                : k > 1 ? C.StressBad
                : k > 0.7 ? C.StressHigh
                : C.StressOk;
            ctx.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(140, c.R, c.G, c.B)), 9), a, e);
            string label = b.Status == Core.Design.StrengthStatus.NoData ? "нет данных" : k.ToString("F2", CultureInfo.InvariantCulture);
            double len = Dist(a, e);
            var dir = len > 0 ? (e - a) / len : new Point(1, 0);
            var nrm = new Point(dir.Y, -dir.X);
            if (nrm.Y > 0) nrm = -nrm;
            var ft = Measure(label, 11, new SolidColorBrush(c));
            var at = (a + e) / 2 + nrm * 24 + dir * 18 - new Point(ft.Width / 2, ft.Height / 2);
            ctx.FillRectangle(C.LabelBack, new Rect(at, new Size(ft.Width, ft.Height)));
            ctx.DrawText(ft, at);
        }
        var worst = list.Where(b => b.Status != Core.Design.StrengthStatus.NoData).OrderByDescending(b => b.Utilization).FirstOrDefault();
        _legendExtra = worst is null
            ? "σ/[σ]: нет данных для проверки (задайте W сечений и σт материалов)"
            : $"σ/[σ] по огибающей, n = {_doc.Model.Design.SafetyFactor:0.##}: max K = {worst.Utilization:F2} (стержень {worst.BarId}, σ = {worst.SigmaMax / 1e6:F1} МПа)";
    }

    private void DrawDeformed(DrawingContext ctx, LoadCaseResult result)
    {
        if (!ReferenceEquals(_deformedKey, result))
        {
            _deformedData = result.Bars.Values.Select(b =>
            {
                var xs = Enumerable.Range(0, 41).Select(i => b.Length * i / 40.0).ToArray();
                return (b, xs.Select(x => (x, b.GlobalDisplacement(x))).ToArray());
            }).ToList();
            _deformedKey = result;
        }
        var shapes = _deformedData;
        double umax = shapes.SelectMany(s => s.pts).Select(p => Math.Sqrt(p.d.Dx * p.d.Dx + p.d.Dy * p.d.Dy)).DefaultIfEmpty(0).Max();
        if (umax < 1e-15) { _legendExtra = "Перемещения равны нулю"; return; }
        double target = 40 * DiagramScale / _scale; // ~40 пикселей при наибольшем перемещении
        double k = target / umax;
        foreach (var (br, pts) in shapes)
        {
            var bar = Ix.Bars.GetValueOrDefault(br.BarId);
            if (bar is null) continue;
            var n1 = NodeById(bar.StartNodeId);
            var screen = pts.Select(p => ToScreen(n1.X + br.Cos * p.x + p.d.Dx * k, n1.Y + br.Sin * p.x + p.d.Dy * k)).ToArray();
            ctx.DrawGeometry(null, DeformPen, Poly(false, screen));
        }
        var maxNode = result.Displacements.Values.OrderByDescending(d => d.Ux * d.Ux + d.Uy * d.Uy).FirstOrDefault();
        _legendExtra = $"Деформированная схема: |u|max = {Units.Short(umax / Units.mm)} мм (узел {maxNode.NodeId}: " +
                       $"ux = {Units.Short(maxNode.Ux / Units.mm)}, uy = {Units.Short(maxNode.Uy / Units.mm)} мм), масштаб ×{k:F0}";
    }

    private void DrawReactions(DrawingContext ctx, LoadCaseResult result)
    {
        foreach (var r in result.Reactions)
        {
            if (Ix.Nodes.GetValueOrDefault(r.NodeId) is not { } node) continue;
            var p = ToScreen(node.X, node.Y);
            void Force(double v, Point dir, Point labelShift)
            {
                if (Math.Abs(v) < 1e-6) return;
                var d = dir * Math.Sign(v);
                var tip = p - d * 24;
                var tail = tip - d * 34;
                Arrow(ctx, tail, tip, ReactPen, ReactBrush);
                var rf = Measure(Units.Short(Units.F.From(Math.Abs(v))), 11, ReactBrush);
                var c0 = tail + labelShift + new Point(rf.Width / 2, rf.Height / 2);
                var rp = PlaceLabel(rf, new[] { c0, c0 + new Point(0, rf.Height + 2), c0 - new Point(0, rf.Height + 2), c0 + new Point(rf.Width + 4, 0) })
                         ?? tail + labelShift;
                ctx.DrawText(rf, rp);
            }
            Force(r.Rx, new Point(1, 0), new Point(-12, 2));
            Force(r.Ry, new Point(0, -1), new Point(4, -6));
            if (Math.Abs(r.Mz) > 1e-6)
            {
                const double rad = 30;
                double sign = Math.Sign(r.Mz);
                var pts = Enumerable.Range(0, 16).Select(k =>
                {
                    double t = (200 + 100.0 * k / 15) * Math.PI / 180;
                    if (sign < 0) t = (340 - 100.0 * k / 15) * Math.PI / 180;
                    return p + new Point(Math.Cos(t) * rad, -Math.Sin(t) * rad);
                }).ToArray();
                ctx.DrawGeometry(null, ReactPen, Poly(false, pts));
                Arrow(ctx, pts[^2], pts[^1], ReactPen, ReactBrush, 0);
                var mf = Measure(Units.Short(Units.Mo.From(Math.Abs(r.Mz))) + " " + Units.Mo.Label, 11, ReactBrush);
                var m0 = p + new Point(-rad - 10 + mf.Width / 2, rad + 2 + mf.Height / 2);
                var mp = PlaceLabel(mf, new[] { m0, m0 + new Point(0, mf.Height + 2), m0 - new Point(mf.Width / 2 + rad, 0) })
                         ?? p + new Point(-rad - 10, rad + 2);
                ctx.DrawText(mf, mp);
            }
        }
    }

    private void DrawLegend(DrawingContext ctx, LoadCaseResult? result)
    {
        if (_doc is null) return;
        string caseName = ActiveKey > 0
            ? _doc.Model.LoadCases.FirstOrDefault(c => c.Id == ActiveKey)?.Name ?? ""
            : "Сочетание: " + (_doc.Model.Combinations.FirstOrDefault(c => c.Id == -ActiveKey)?.Name ?? "");
        if (ShowEnvelope && View is ResultView.N or ResultView.Q or ResultView.M || View == ResultView.Stress)
            caseName = "Огибающая: все загружения и сочетания";
        else if (ActiveLoadCase?.SelfWeight == true) caseName += "  + собственный вес";
        // Название загружения — только там, где видны нагрузки или результаты.
        var lines = View == ResultView.Sections || !(LoadsInContext || ResultsInContext) ? new List<string>() : new List<string> { caseName };
        if (View != ResultView.None && _legendExtra is not null) lines.Add(_legendExtra);
        if (ReactionsVisible && result is not null) lines.Add($"Реакции — зелёным, {Units.F.Label} / {Units.Mo.Label}");
        _legendExtra = null;
        double y = 6;
        foreach (var line in lines)
        {
            var ft = Measure(line, 12);
            ctx.FillRectangle(C.LabelBack, new Rect(6, y, ft.Width + 8, ft.Height + 2));
            ctx.DrawText(ft, new Point(10, y + 1));
            y += ft.Height + 3;
        }
        if (View != ResultView.Sections) return;
        // Легенда сечений: цвет — сечение — материал стержней — число стержней
        foreach (var sec in _doc.Model.Sections)
        {
            int count = _doc.Model.Bars.Count(b => b.SectionId == sec.Id);
            if (count == 0) continue;
            var ft = Measure($"{sec.Id}. {sec.Name}  —  стержней: {count}", 12);
            ctx.FillRectangle(C.LabelBack, new Rect(6, y, ft.Width + 30, ft.Height + 2));
            ctx.FillRectangle(new SolidColorBrush(SectionColor(sec.Id)), new Rect(10, y + ft.Height / 2 - 2, 16, 5));
            ctx.DrawText(ft, new Point(32, y + 1));
            y += ft.Height + 3;
        }
    }
}
