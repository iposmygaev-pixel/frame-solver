using Sopromat.Core.Model;

namespace Sopromat.Core.Analysis;

/// <summary>Распределённая нагрузка в местных осях стержня, линейная на участке [A, B].</summary>
internal readonly record struct LocalDistributed(double A, double B, double Qx1, double Qx2, double Qy1, double Qy2)
{
    public double Qx(double s) => Lerp(Qx1, Qx2, s);
    public double Qy(double s) => Lerp(Qy1, Qy2, s);
    private double Lerp(double v1, double v2, double s) => B > A ? v1 + (v2 - v1) * (s - A) / (B - A) : v1;
}

/// <summary>Сосредоточенная нагрузка в местных осях стержня в точке A.</summary>
internal readonly record struct LocalPoint(double A, double Px, double Py, double M);

/// <summary>Нагрузки на один стержень в одном загружении, приведённые к местным осям.</summary>
internal sealed class LocalLoadSet
{
    public List<LocalDistributed> Distributed { get; } = new();
    public List<LocalPoint> Points { get; } = new();
    /// <summary>Температурная деформация оси α·ΔT.</summary>
    public double ThermalStrain { get; set; }
    /// <summary>Температурная кривизна (добавка к v'' = M/EI): −α·ΔTy/h.</summary>
    public double ThermalCurvature { get; set; }
    public bool IsEmpty => Distributed.Count == 0 && Points.Count == 0 && ThermalStrain == 0 && ThermalCurvature == 0;
}

/// <summary>
/// Плоский стержневой элемент Эйлера–Бернулли (6 степеней свободы: u, v, θ в каждом узле)
/// с возможным освобождением момента на концах (шарниры) статической конденсацией.
/// Местный порядок степеней свободы: [u1, v1, θ1, u2, v2, θ2].
/// </summary>
internal sealed class FrameElement
{
    public Bar Bar { get; }
    public double L { get; }
    public double Cos { get; }
    public double Sin { get; }
    public double E { get; }
    public double A { get; }
    public double I { get; }
    public double Alpha { get; }
    public double Height { get; }
    public double X1 { get; }
    public double Y1 { get; }

    private readonly double[,] _k = new double[6, 6];   // полная местная матрица жёсткости
    private readonly double[,] _kc;                     // после конденсации
    private readonly int[] _released;
    private readonly int[] _kept;
    private readonly double[,] _krrInv;

    public FrameElement(Bar bar, Node n1, Node n2, Material material, Section section)
    {
        Bar = bar;
        X1 = n1.X; Y1 = n1.Y;
        double dx = n2.X - n1.X, dy = n2.Y - n1.Y;
        L = Math.Sqrt(dx * dx + dy * dy);
        Cos = dx / L; Sin = dy / L;
        E = material.E; A = section.A; I = section.I;
        Alpha = material.ThermalExpansion; Height = section.Height;

        double ea = E * A / L, ei = E * I;
        double k1 = 12 * ei / (L * L * L), k2 = 6 * ei / (L * L), k3 = 4 * ei / L, k4 = 2 * ei / L;
        _k[0, 0] = ea; _k[0, 3] = -ea; _k[3, 0] = -ea; _k[3, 3] = ea;
        double[,] b =
        {
            { k1, k2, -k1, k2 },
            { k2, k3, -k2, k4 },
            { -k1, -k2, k1, -k2 },
            { k2, k4, -k2, k3 },
        };
        int[] map = { 1, 2, 4, 5 };
        for (int i = 0; i < 4; i++)
            for (int j = 0; j < 4; j++)
                _k[map[i], map[j]] = b[i, j];

        var released = new List<int>();
        if (bar.StartHinge) released.Add(2);
        if (bar.EndHinge) released.Add(5);
        _released = released.ToArray();
        _kept = Enumerable.Range(0, 6).Except(_released).ToArray();
        _krrInv = InvertSmall(Sub(_k, _released, _released));

        _kc = new double[6, 6];
        foreach (int p in _kept)
            foreach (int q in _kept)
            {
                double v = _k[p, q];
                for (int r1 = 0; r1 < _released.Length; r1++)
                    for (int r2 = 0; r2 < _released.Length; r2++)
                        v -= _k[p, _released[r1]] * _krrInv[r1, r2] * _k[_released[r2], q];
                _kc[p, q] = v;
            }
        // После конденсации шарниров жёсткость по «освобождённым» направлениям (поперёк стержня с двумя шарнирами)
        // должна быть точным нулём; шум округления (~10⁻¹⁶ от EI/l³) иначе маскирует изменяемость системы.
        if (_released.Length > 0)
        {
            double kMax = 0;
            foreach (double v in _kc) kMax = Math.Max(kMax, Math.Abs(v));
            for (int p = 0; p < 6; p++)
                for (int q = 0; q < 6; q++)
                    if (Math.Abs(_kc[p, q]) < 1e-12 * kMax) _kc[p, q] = 0;
        }
    }

    /// <summary>Матрица жёсткости в глобальных осях (с учётом шарниров): Tᵀ·Kc·T.</summary>
    public double[,] GlobalStiffness()
    {
        var t = Transformation();
        var result = new double[6, 6];
        for (int i = 0; i < 6; i++)
            for (int j = 0; j < 6; j++)
            {
                double s = 0;
                for (int p = 0; p < 6; p++)
                {
                    if (t[p, i] == 0) continue;
                    for (int q = 0; q < 6; q++)
                        s += t[p, i] * _kc[p, q] * t[q, j];
                }
                result[i, j] = s;
            }
        return result;
    }

    /// <summary>
    /// Геометрическая матрица жёсткости в глобальных осях при продольной силе N (растяжение +).
    /// Согласованная матрица балочного элемента; освобождённые повороты (шарниры) исключаются тем же
    /// преобразованием, что и в матрице жёсткости: Kg' = Gᵀ·Kg·G, где G восстанавливает поворот у шарнира
    /// из условия M = 0.
    /// </summary>
    public double[,] GlobalGeometricStiffness(double n)
    {
        var kg = new double[6, 6];
        double c = n / (30 * L);
        double[,] b =
        {
            { 36, 3 * L, -36, 3 * L },
            { 3 * L, 4 * L * L, -3 * L, -L * L },
            { -36, -3 * L, 36, -3 * L },
            { 3 * L, -L * L, -3 * L, 4 * L * L },
        };
        int[] map = { 1, 2, 4, 5 };
        for (int i = 0; i < 4; i++)
            for (int j = 0; j < 4; j++)
                kg[map[i], map[j]] = c * b[i, j];

        if (_released.Length > 0)
        {
            // G: для оставленных степеней свободы — единичная, для освобождённых: u_r = −Krr⁻¹·Krk·u_k.
            var g = new double[6, 6];
            foreach (int k in _kept) g[k, k] = 1;
            for (int r1 = 0; r1 < _released.Length; r1++)
                foreach (int k in _kept)
                {
                    double v = 0;
                    for (int r2 = 0; r2 < _released.Length; r2++) v -= _krrInv[r1, r2] * _k[_released[r2], k];
                    g[_released[r1], k] = v;
                }
            kg = Multiply(Transpose(g), Multiply(kg, g));
        }

        var t = Transformation();
        return Multiply(Transpose(t), Multiply(kg, t));
    }

    private static double[,] Multiply(double[,] a, double[,] b)
    {
        int n = a.GetLength(0), m = b.GetLength(1), k = a.GetLength(1);
        var r = new double[n, m];
        for (int i = 0; i < n; i++)
            for (int p = 0; p < k; p++)
            {
                double v = a[i, p];
                if (v == 0) continue;
                for (int j = 0; j < m; j++) r[i, j] += v * b[p, j];
            }
        return r;
    }

    private static double[,] Transpose(double[,] a)
    {
        int n = a.GetLength(0), m = a.GetLength(1);
        var r = new double[m, n];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < m; j++) r[j, i] = a[i, j];
        return r;
    }

    /// <summary>Приводит нагрузки модели, относящиеся к этому стержню, к местным осям.</summary>
    public LocalLoadSet BuildLocalLoads(IEnumerable<Load> loads)
    {
        var set = new LocalLoadSet();
        foreach (var load in loads)
        {
            switch (load)
            {
                case BarPointLoad p when p.BarId == Bar.Id:
                {
                    var (px, py) = LoadGeometry.LocalForce(p, Cos, Sin);
                    set.Points.Add(new LocalPoint(p.Position, px, py, p.Mz));
                    break;
                }
                case BarDistributedLoad d when d.BarId == Bar.Id:
                {
                    double a = d.Start, b = d.End ?? L;
                    var (dx, dy) = LoadGeometry.Direction(d.Direction, Cos, Sin);
                    double factor = LoadGeometry.ProjectionFactor(d, Cos, Sin);
                    var (cx, cy) = ToLocal(dx, dy);
                    set.Distributed.Add(new LocalDistributed(a, b,
                        d.Q1 * factor * cx, d.Q2 * factor * cx,
                        d.Q1 * factor * cy, d.Q2 * factor * cy));
                    break;
                }
                case BarTemperatureLoad t when t.BarId == Bar.Id:
                    set.ThermalStrain += Alpha * t.DeltaT;
                    if (t.Gradient != 0) set.ThermalCurvature += -Alpha * t.Gradient / Height;
                    break;
            }
        }
        return set;
    }

    /// <summary>Эквивалентные узловые нагрузки (полные, до конденсации) в местных осях.</summary>
    public double[] EquivalentLoads(LocalLoadSet loads)
    {
        var f = new double[6];
        foreach (var d in loads.Distributed)
        {
            Gauss.Integrate(d.A, d.B, s =>
            {
                var (n1, n4, h1, h2, h3, h4) = Shape(s);
                double qx = d.Qx(s), qy = d.Qy(s);
                return (n1 * qx, h1 * qy, h2 * qy, n4 * qx, h3 * qy, h4 * qy);
            }, f);
        }
        foreach (var p in loads.Points)
        {
            var (n1, n4, h1, h2, h3, h4) = Shape(p.A);
            var (d1, d2, d3, d4) = ShapeDerivative(p.A);
            f[0] += n1 * p.Px; f[3] += n4 * p.Px;
            f[1] += h1 * p.Py + d1 * p.M;
            f[2] += h2 * p.Py + d2 * p.M;
            f[4] += h3 * p.Py + d3 * p.M;
            f[5] += h4 * p.Py + d4 * p.M;
        }
        // Начальные деформации от температуры: f = ∫Bᵀ·E·ε₀ — удлинение раздвигает узлы, кривизна поворачивает концы.
        f[0] -= E * A * loads.ThermalStrain; f[3] += E * A * loads.ThermalStrain;
        f[2] -= E * I * loads.ThermalCurvature; f[5] += E * I * loads.ThermalCurvature;
        return f;
    }

    /// <summary>Узловые нагрузки после конденсации шарниров, в глобальных осях.</summary>
    public double[] GlobalLoads(double[] fullLocal)
    {
        var fc = new double[6];
        foreach (int p in _kept)
        {
            double v = fullLocal[p];
            for (int r1 = 0; r1 < _released.Length; r1++)
                for (int r2 = 0; r2 < _released.Length; r2++)
                    v -= _k[p, _released[r1]] * _krrInv[r1, r2] * fullLocal[_released[r2]];
            fc[p] = v;
        }
        var t = Transformation();
        var g = new double[6];
        for (int i = 0; i < 6; i++)
            for (int p = 0; p < 6; p++)
                g[i] += t[p, i] * fc[p];
        return g;
    }

    /// <summary>
    /// По глобальным перемещениям узлов восстанавливает полный вектор местных перемещений
    /// (включая повороты в шарнирах) и концевые усилия, действующие на стержень со стороны узлов.
    /// </summary>
    public (double[] localDisplacements, double[] endForces) Recover(double[] globalDisplacements, double[] fullLocalLoads)
    {
        var t = Transformation();
        var u = new double[6];
        for (int p = 0; p < 6; p++)
            for (int i = 0; i < 6; i++)
                u[p] += t[p, i] * globalDisplacements[i];

        // Повороты сечений у шарниров: из условия M = 0 на освобождённом конце.
        if (_released.Length > 0)
        {
            var rhs = new double[_released.Length];
            for (int r = 0; r < _released.Length; r++)
            {
                double v = fullLocalLoads[_released[r]];
                foreach (int k in _kept) v -= _k[_released[r], k] * u[k];
                rhs[r] = v;
            }
            for (int r1 = 0; r1 < _released.Length; r1++)
            {
                double v = 0;
                for (int r2 = 0; r2 < _released.Length; r2++) v += _krrInv[r1, r2] * rhs[r2];
                u[_released[r1]] = v;
            }
        }

        var f = new double[6];
        for (int p = 0; p < 6; p++)
        {
            double v = -fullLocalLoads[p];
            for (int q = 0; q < 6; q++) v += _k[p, q] * u[q];
            f[p] = v;
        }
        foreach (int r in _released) f[r] = 0; // точный ноль вместо шума округления
        return (u, f);
    }

    public (double x, double y) ToLocal(double gx, double gy) => LoadGeometry.ToLocal(gx, gy, Cos, Sin);
    public (double x, double y) ToGlobal(double lx, double ly) => LoadGeometry.ToGlobal(lx, ly, Cos, Sin);

    private double[,] Transformation()
    {
        var t = new double[6, 6];
        for (int k = 0; k < 2; k++)
        {
            int o = 3 * k;
            t[o, o] = Cos; t[o, o + 1] = Sin;
            t[o + 1, o] = -Sin; t[o + 1, o + 1] = Cos;
            t[o + 2, o + 2] = 1;
        }
        return t;
    }

    private (double n1, double n4, double h1, double h2, double h3, double h4) Shape(double s)
    {
        double x = s / L, x2 = x * x, x3 = x2 * x;
        return (1 - x, x,
            1 - 3 * x2 + 2 * x3,
            L * (x - 2 * x2 + x3),
            3 * x2 - 2 * x3,
            L * (-x2 + x3));
    }

    private (double d1, double d2, double d3, double d4) ShapeDerivative(double s)
    {
        double x = s / L, x2 = x * x;
        return ((-6 * x + 6 * x2) / L,
            1 - 4 * x + 3 * x2,
            (6 * x - 6 * x2) / L,
            -2 * x + 3 * x2);
    }

    private static double[,] Sub(double[,] m, int[] rows, int[] cols)
    {
        var r = new double[rows.Length, cols.Length];
        for (int i = 0; i < rows.Length; i++)
            for (int j = 0; j < cols.Length; j++)
                r[i, j] = m[rows[i], cols[j]];
        return r;
    }

    private static double[,] InvertSmall(double[,] m)
    {
        int n = m.GetLength(0);
        if (n == 0) return new double[0, 0];
        if (n == 1) return new[,] { { 1 / m[0, 0] } };
        double det = m[0, 0] * m[1, 1] - m[0, 1] * m[1, 0];
        return new[,] { { m[1, 1] / det, -m[0, 1] / det }, { -m[1, 0] / det, m[0, 0] / det } };
    }
}

/// <summary>Квадратура Гаусса по 3 точкам (точна для многочленов до 5-й степени).</summary>
internal static class Gauss
{
    private static readonly double[] Points = { -Math.Sqrt(0.6), 0, Math.Sqrt(0.6) };
    private static readonly double[] Weights = { 5.0 / 9, 8.0 / 9, 5.0 / 9 };

    public static double Integrate(double a, double b, Func<double, double> f)
    {
        if (b <= a) return 0;
        double h = (b - a) / 2, m = (a + b) / 2, s = 0;
        for (int i = 0; i < 3; i++) s += Weights[i] * f(m + h * Points[i]);
        return s * h;
    }

    public static void Integrate(double a, double b,
        Func<double, (double, double, double, double, double, double)> f, double[] acc)
    {
        if (b <= a) return;
        double h = (b - a) / 2, m = (a + b) / 2;
        for (int i = 0; i < 3; i++)
        {
            var v = f(m + h * Points[i]);
            double w = Weights[i] * h;
            acc[0] += w * v.Item1; acc[1] += w * v.Item2; acc[2] += w * v.Item3;
            acc[3] += w * v.Item4; acc[4] += w * v.Item5; acc[5] += w * v.Item6;
        }
    }
}
