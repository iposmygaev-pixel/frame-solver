using Sopromat.Core.Analysis;

namespace Sopromat.Core.Results;

/// <summary>Величина, которую можно вычислить в сечении стержня.</summary>
public enum Quantity
{
    /// <summary>Продольная сила N, Н. Растяжение положительно.</summary>
    N,
    /// <summary>Поперечная сила Q, Н. Положительна, если вращает отсечённую часть по часовой стрелке.</summary>
    Q,
    /// <summary>Изгибающий момент M, Н·м. Положителен, если растягивает волокна со стороны −y местной оси.</summary>
    M,
    /// <summary>Перемещение вдоль местной оси x, м.</summary>
    AxialDisplacement,
    /// <summary>Прогиб — перемещение вдоль местной оси y, м.</summary>
    Deflection,
    /// <summary>Угол поворота сечения, рад (против часовой стрелки).</summary>
    Rotation,
}

/// <summary>С какой стороны точки разрыва брать значение.</summary>
public enum Side
{
    Left,
    Right,
}

public readonly record struct DiagramPoint(double X, double Value);

public readonly record struct Extremum(double Min, double XMin, double Max, double XMax)
{
    /// <summary>Наибольшее по модулю значение.</summary>
    public double AbsMax => Math.Abs(Max) >= Math.Abs(Min) ? Max : Min;
    public double XAbsMax => Math.Abs(Max) >= Math.Abs(Min) ? XMax : XMin;
}

/// <summary>
/// Результаты по стержню для одного загружения. Усилия вычисляются точно в любом сечении
/// из условий равновесия отсечённой части; прогибы — интегрированием M/EI.
/// Координата x отсчитывается от начального узла, 0 ≤ x ≤ L.
/// </summary>
public sealed class BarResult
{
    private readonly FrameElement _el;
    private readonly LocalLoadSet _loads;
    private readonly double[] _u;   // местные перемещения концов [u1, v1, θ1, u2, v2, θ2]
    private readonly double[] _f;   // усилия на стержень со стороны узлов, местные оси
    private readonly double[] _breaks;
    private readonly double _eps;

    internal BarResult(FrameElement element, LocalLoadSet loads, double[] localDisplacements, double[] endForces)
    {
        _el = element; _loads = loads; _u = localDisplacements; _f = endForces;
        _eps = 1e-9 * element.L;

        var b = new List<double> { 0, element.L };
        foreach (var d in loads.Distributed) { b.Add(d.A); b.Add(d.B); }
        foreach (var p in loads.Points) b.Add(p.A);
        b.Sort();
        var unique = new List<double>();
        foreach (double x in b)
            if (unique.Count == 0 || x - unique[^1] > _eps) unique.Add(Math.Clamp(x, 0, element.L));
        _breaks = unique.ToArray();
    }

    public int BarId => _el.Bar.Id;
    public double Length => _el.L;
    /// <summary>Косинус и синус угла наклона местной оси x к глобальной X.</summary>
    public double Cos => _el.Cos;
    public double Sin => _el.Sin;

    /// <summary>Точки, где эпюры могут иметь разрывы или изломы (концы, границы нагрузок).</summary>
    public IReadOnlyList<double> Breakpoints => _breaks;

    /// <summary>Усилия в начале стержня (справа от x = 0).</summary>
    public (double N, double Q, double M) Start => (Evaluate(Quantity.N, 0), Evaluate(Quantity.Q, 0), Evaluate(Quantity.M, 0));
    /// <summary>Усилия в конце стержня (слева от x = L).</summary>
    public (double N, double Q, double M) End =>
        (Evaluate(Quantity.N, Length, Side.Left), Evaluate(Quantity.Q, Length, Side.Left), Evaluate(Quantity.M, Length, Side.Left));

    /// <summary>Значение величины в сечении x.</summary>
    public double Evaluate(Quantity quantity, double x, Side side = Side.Right)
    {
        x = Math.Clamp(x, 0, Length);
        return quantity switch
        {
            Quantity.N => AxialForce(x, side),
            Quantity.Q => ShearForce(x, side),
            Quantity.M => Moment(x, side),
            // Температура добавляет свободные деформации: ε = N/EA + α·ΔT, v'' = M/EI + κт.
            Quantity.AxialDisplacement => _u[0] + Integrate(0, x, s => AxialForce(s, Side.Right)) / (_el.E * _el.A) + _loads.ThermalStrain * x,
            Quantity.Rotation => _u[2] + Integrate(0, x, s => Moment(s, Side.Right)) / (_el.E * _el.I) + _loads.ThermalCurvature * x,
            Quantity.Deflection => _u[1] + _u[2] * x + Integrate(0, x, s => (x - s) * Moment(s, Side.Right)) / (_el.E * _el.I)
                                   + _loads.ThermalCurvature * x * x / 2,
            _ => throw new ArgumentOutOfRangeException(nameof(quantity)),
        };
    }

    /// <summary>Перемещение сечения x в глобальных осях (для деформированной схемы), м.</summary>
    public (double Dx, double Dy) GlobalDisplacement(double x) =>
        _el.ToGlobal(Evaluate(Quantity.AxialDisplacement, x), Evaluate(Quantity.Deflection, x));

    /// <summary>
    /// Точки эпюры. На каждом участке между <see cref="Breakpoints"/> — <paramref name="pointsPerSegment"/> точек;
    /// в местах скачков две точки с одинаковым x (значения слева и справа).
    /// </summary>
    public IReadOnlyList<DiagramPoint> Sample(Quantity quantity, int pointsPerSegment = 21)
    {
        pointsPerSegment = Math.Max(pointsPerSegment, 2);
        var pts = new List<DiagramPoint>();
        for (int i = 0; i + 1 < _breaks.Length; i++)
        {
            double a = _breaks[i], b = _breaks[i + 1];
            for (int k = 0; k < pointsPerSegment; k++)
            {
                double x = a + (b - a) * k / (pointsPerSegment - 1);
                var side = k == pointsPerSegment - 1 ? Side.Left : Side.Right;
                pts.Add(new DiagramPoint(x, Evaluate(quantity, x, side)));
            }
        }
        return pts;
    }

    /// <summary>Минимум и максимум величины по длине стержня (с учётом экстремумов внутри участков).</summary>
    public Extremum Extremes(Quantity quantity)
    {
        double min = double.PositiveInfinity, max = double.NegativeInfinity, xMin = 0, xMax = 0;
        void Consider(double x, double v)
        {
            if (v < min) { min = v; xMin = x; }
            if (v > max) { max = v; xMax = x; }
        }

        foreach (var p in Sample(quantity, 9)) Consider(p.X, p.Value);

        const int probes = 32;
        for (int i = 0; i + 1 < _breaks.Length; i++)
        {
            double a = _breaks[i], b = _breaks[i + 1];
            double prevX = a, prevD = Derivative(quantity, a + (b - a) * 1e-9);
            for (int k = 1; k <= probes; k++)
            {
                double x = a + (b - a) * k / probes;
                double d = Derivative(quantity, k == probes ? b - (b - a) * 1e-9 : x);
                if (prevD == 0) Consider(prevX, Evaluate(quantity, prevX));
                else if (prevD * d < 0)
                {
                    double lo = prevX, hi = x, dlo = prevD;
                    for (int it = 0; it < 60; it++)
                    {
                        double mid = 0.5 * (lo + hi), dm = Derivative(quantity, mid);
                        if (dm * dlo > 0) { lo = mid; dlo = dm; } else hi = mid;
                    }
                    double root = 0.5 * (lo + hi);
                    Consider(root, Evaluate(quantity, root));
                }
                prevX = x; prevD = d;
            }
        }
        return new Extremum(min, xMin, max, xMax);
    }

    // ---------- Внутренние усилия из равновесия левой отсечённой части ----------

    private bool Includes(double a, double x, Side side) => side == Side.Left ? a < x - _eps : a <= x + _eps;

    private double AxialForce(double x, Side side)
    {
        double n = -_f[0];
        foreach (var d in _loads.Distributed)
            n -= Gauss.Integrate(d.A, Math.Min(d.B, x), d.Qx);
        foreach (var p in _loads.Points)
            if (Includes(p.A, x, side)) n -= p.Px;
        return n;
    }

    private double ShearForce(double x, Side side)
    {
        double q = _f[1];
        foreach (var d in _loads.Distributed)
            q += Gauss.Integrate(d.A, Math.Min(d.B, x), d.Qy);
        foreach (var p in _loads.Points)
            if (Includes(p.A, x, side)) q += p.Py;
        return q;
    }

    private double Moment(double x, Side side)
    {
        double m = -_f[2] + x * _f[1];
        foreach (var d in _loads.Distributed)
            m += Gauss.Integrate(d.A, Math.Min(d.B, x), s => (x - s) * d.Qy(s));
        foreach (var p in _loads.Points)
            if (Includes(p.A, x, side)) m += p.Py * (x - p.A) - p.M;
        return m;
    }

    private double DistributedQx(double x) =>
        _loads.Distributed.Where(d => x > d.A && x < d.B).Sum(d => d.Qx(x));

    private double DistributedQy(double x) =>
        _loads.Distributed.Where(d => x > d.A && x < d.B).Sum(d => d.Qy(x));

    private double Derivative(Quantity quantity, double x) => quantity switch
    {
        Quantity.N => -DistributedQx(x),
        Quantity.Q => DistributedQy(x),
        Quantity.M => ShearForce(x, Side.Right),
        Quantity.AxialDisplacement => AxialForce(x, Side.Right) / (_el.E * _el.A) + _loads.ThermalStrain,
        Quantity.Rotation => Moment(x, Side.Right) / (_el.E * _el.I) + _loads.ThermalCurvature,
        Quantity.Deflection => Evaluate(Quantity.Rotation, x),
        _ => 0,
    };

    /// <summary>Точное (для кусочно-полиномиальных функций) интегрирование по участкам между точками разрыва.</summary>
    private double Integrate(double a, double b, Func<double, double> f)
    {
        double sum = 0, lo = a;
        foreach (double br in _breaks)
        {
            if (br <= lo + _eps) continue;
            if (br >= b - _eps) break;
            sum += Gauss.Integrate(lo, br, f);
            lo = br;
        }
        return sum + Gauss.Integrate(lo, b, f);
    }
}
