namespace Sopromat.Core.Results;

/// <summary>Точка огибающей: наибольшее и наименьшее значение в сечении по всем загружениям и сочетаниям.</summary>
public readonly record struct EnvelopePoint(double X, double Max, double Min);

/// <summary>
/// Огибающие эпюры N, Q, M (и перемещений) по всем загружениям и сочетаниям.
/// Сетка точек — равномерная плюс все точки разрыва всех загружений; в точках разрыва берутся
/// значения слева и справа (две точки с одинаковым x), поэтому скачки огибающей не сглаживаются.
/// </summary>
public static class Envelope
{
    public static IReadOnlyDictionary<int, IReadOnlyList<EnvelopePoint>> Of(AnalysisResult result, Quantity quantity, int uniformPoints = 41)
    {
        var cases = result.All.ToList();
        if (cases.Count == 0) return new Dictionary<int, IReadOnlyList<EnvelopePoint>>();
        return cases[0].Bars.Keys.AsParallel().ToDictionary(id => id, id => ForBar(cases.Select(c => c.Bars[id]).ToList(), quantity, uniformPoints));
    }

    public static IReadOnlyList<EnvelopePoint> ForBar(IReadOnlyList<BarResult> bars, Quantity quantity, int uniformPoints = 41)
    {
        double length = bars[0].Length, eps = 1e-9 * length;
        var breaks = bars.SelectMany(b => b.Breakpoints).ToList();
        var xs = Enumerable.Range(0, uniformPoints).Select(i => length * i / (uniformPoints - 1)).Concat(breaks)
            .OrderBy(x => x).Aggregate(new List<double>(), (list, x) => { if (list.Count == 0 || x - list[^1] > eps) list.Add(x); return list; });
        bool IsBreak(double x) => breaks.Any(b => Math.Abs(b - x) <= eps) && x > eps && x < length - eps;

        var points = new List<EnvelopePoint>();
        foreach (double x in xs)
        {
            var sides = x <= eps ? new[] { Side.Right } : x >= length - eps ? new[] { Side.Left }
                : IsBreak(x) ? new[] { Side.Left, Side.Right } : new[] { Side.Right };
            foreach (var side in sides)
            {
                double max = double.NegativeInfinity, min = double.PositiveInfinity;
                foreach (var b in bars)
                {
                    double v = b.Evaluate(quantity, x, side);
                    if (v > max) max = v;
                    if (v < min) min = v;
                }
                points.Add(new EnvelopePoint(x, max, min));
            }
        }
        return points;
    }
}
