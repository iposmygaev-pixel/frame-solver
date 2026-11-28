using Sopromat.Core.Model;
using Sopromat.Core.Results;

namespace Sopromat.Core.Analysis;

/// <summary>Точка формы потери устойчивости: исходное положение и нормированное смещение (наибольшее |d| = 1).</summary>
public readonly record struct ModePoint(double X, double Y, double Dx, double Dy);

/// <summary>Результат расчёта устойчивости рамы для одного загружения или сочетания.</summary>
public sealed class StabilityResult
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public bool IsCombination { get; init; }

    /// <summary>
    /// Критический множитель нагрузки λкр: во сколько раз нужно увеличить нагрузку, чтобы система потеряла
    /// устойчивость. null — в системе нет сжатых элементов (потеря устойчивости невозможна).
    /// </summary>
    public double? CriticalFactor { get; init; }

    /// <summary>Форма потери устойчивости по стержням исходной модели (точки вдоль стержня от начала к концу).</summary>
    public IReadOnlyDictionary<int, IReadOnlyList<ModePoint>> Mode { get; init; } = new Dictionary<int, IReadOnlyList<ModePoint>>();
}

/// <summary>
/// Устойчивость плоской стержневой системы (первый род, линеаризованная постановка):
/// (K + λ·Kg)·φ = 0, где Kg — геометрическая матрица по продольным силам из линейного расчёта.
/// Каждый стержень разбивается на <see cref="Subdivisions"/> элементов, чтобы учитывалась потеря
/// устойчивости стержня между узлами. Ищется наименьший положительный λ.
/// </summary>
public static class StabilityAnalysis
{
    public const int Subdivisions = 6;
    private const int PointsPerElement = 4;

    public static IReadOnlyList<StabilityResult> Run(StructuralModel model, AnalysisResult linear,
        CancellationToken cancel = default)
    {
        var (refined, origin, chains) = Refine(model);
        var sys = new SystemAssembly(refined);
        sys.Factor();
        cancel.ThrowIfCancellationRequested();
        return linear.All.AsParallel().AsOrdered().WithCancellation(cancel)
            .Select(c => Solve(sys, origin, chains, model, c, cancel)).ToList();
    }

    /// <summary>Модель с разбиением стержней: новые узлы внутри стержней, шарниры — только по исходным концам.</summary>
    private static (StructuralModel refined, (int bar, int segment)[] origin, Dictionary<int, int[]> chains) Refine(StructuralModel model)
    {
        var r = new StructuralModel
        {
            Materials = model.Materials,
            Sections = model.Sections,
            Supports = model.Supports,
            Design = model.Design,
            Nodes = model.Nodes.Select(n => new Node(n.Id, n.X, n.Y)).ToList(),
        };
        var nodeById = model.Nodes.ToDictionary(n => n.Id);
        int nextNode = model.Nodes.Max(n => n.Id) + 1, nextBar = 1;
        var origin = new List<(int, int)>();
        var chains = new Dictionary<int, int[]>();
        foreach (var bar in model.Bars)
        {
            var a = nodeById[bar.StartNodeId]; var b = nodeById[bar.EndNodeId];
            var chain = new int[Subdivisions + 1];
            chain[0] = a.Id; chain[Subdivisions] = b.Id;
            for (int k = 1; k < Subdivisions; k++)
            {
                double t = (double)k / Subdivisions;
                var node = new Node(nextNode++, a.X + t * (b.X - a.X), a.Y + t * (b.Y - a.Y));
                r.Nodes.Add(node);
                chain[k] = node.Id;
            }
            for (int k = 0; k < Subdivisions; k++)
            {
                r.Bars.Add(new Bar(nextBar++, chain[k], chain[k + 1], bar.MaterialId, bar.SectionId,
                    startHinge: k == 0 && bar.StartHinge, endHinge: k == Subdivisions - 1 && bar.EndHinge));
                origin.Add((bar.Id, k));
            }
            chains[bar.Id] = chain;
        }
        return (r, origin.ToArray(), chains);
    }

    private static StabilityResult Solve(SystemAssembly sys, (int bar, int segment)[] origin, Dictionary<int, int[]> chains,
        StructuralModel model, LoadCaseResult linear, CancellationToken cancel)
    {
        var result = new StabilityResult { Id = linear.Id, Name = linear.Name, IsCombination = linear.IsCombination };
        int n = sys.FreeDofs.Count;
        if (n == 0) return result;

        // Геометрическая матрица по продольным силам в середине каждого элемента разбиения.
        var kg = new BandedCholesky(n, sys.Bandwidth);
        bool compressed = false;
        double nScale = 0;
        for (int e = 0; e < sys.Elements.Count; e++)
        {
            var (barId, k) = origin[e];
            var br = linear.Bars[barId];
            double force = br.Evaluate(Quantity.N, br.Length * (k + 0.5) / Subdivisions);
            nScale = Math.Max(nScale, Math.Abs(force));
            if (force < 0) compressed = true;
            if (force == 0) continue;
            var keg = sys.ToNodeAxes(sys.Elements[e].GlobalGeometricStiffness(force), e);
            sys.AddToBand(kg, keg, sys.ElementDofs[e]);
        }
        if (!compressed || nScale < 1e-9) return result;

        // A = L⁻¹·(−Kg)·L⁻ᵀ: собственные числа μ = 1/λ. Нужен наибольший положительный μ.
        double[] Op(double[] x)
        {
            cancel.ThrowIfCancellationRequested();
            var w = kg.Multiply(sys.Kff.SolveUpper(x));
            for (int i = 0; i < w.Length; i++) w[i] = -w[i];
            return sys.Kff.SolveLower(w);
        }

        var eig = LargestPositiveEigen(Op, n);
        if (eig is null) return result;
        var (mu, v) = eig.Value;
        var phi = sys.Kff.SolveUpper(v);

        return new StabilityResult
        {
            Id = linear.Id, Name = linear.Name, IsCombination = linear.IsCombination,
            CriticalFactor = 1 / mu,
            Mode = ModeShape(sys, origin, chains, phi),
        };
    }

    /// <summary>Форма потери устойчивости по стержням: гладкие кривые (эрмитова интерполяция внутри элементов).</summary>
    private static Dictionary<int, IReadOnlyList<ModePoint>> ModeShape(SystemAssembly sys, (int bar, int segment)[] origin,
        Dictionary<int, int[]> chains, double[] phi)
    {
        int ndof = 3 * sys.Nodes.Count;
        var u = new double[ndof];
        for (int i = 0; i < sys.FreeDofs.Count; i++) u[sys.FreeDofs[i]] = phi[i];
        for (int i = 0; i < sys.Nodes.Count; i++)
            if (sys.Rotated(i)) StaticAnalysis.RotateVector(u, sys.Dof(i, 0), sys.NodeAxes[i].c, -sys.NodeAxes[i].s);

        var perBar = new Dictionary<int, List<ModePoint>>();
        var zero = new double[6];
        double max = 0;
        for (int e = 0; e < sys.Elements.Count; e++)
        {
            var el = sys.Elements[e];
            var ug = sys.ElementDofs[e].Select(d => u[d]).ToArray();
            var (ul, _) = el.Recover(ug, zero);
            if (!perBar.TryGetValue(origin[e].bar, out var list)) perBar[origin[e].bar] = list = new List<ModePoint>();
            for (int p = list.Count == 0 ? 0 : 1; p <= PointsPerElement; p++)
            {
                double xi = (double)p / PointsPerElement, s = xi * el.L;
                double ax = ul[0] * (1 - xi) + ul[3] * xi;
                double x2 = xi * xi, x3 = x2 * xi;
                double v = ul[1] * (1 - 3 * x2 + 2 * x3) + ul[2] * el.L * (xi - 2 * x2 + x3)
                         + ul[4] * (3 * x2 - 2 * x3) + ul[5] * el.L * (-x2 + x3);
                var (dx, dy) = el.ToGlobal(ax, v);
                list.Add(new ModePoint(el.X1 + s * el.Cos, el.Y1 + s * el.Sin, dx, dy));
                max = Math.Max(max, Math.Sqrt(dx * dx + dy * dy));
            }
        }
        if (max <= 0) max = 1;
        return perBar.ToDictionary(kv => kv.Key,
            kv => (IReadOnlyList<ModePoint>)kv.Value.Select(p => p with { Dx = p.Dx / max, Dy = p.Dy / max }).ToList());
    }

    /// <summary>
    /// Наибольшее положительное собственное число симметричного оператора — метод Ланцоша с полной
    /// реортогонализацией и перезапусками. Наибольшее собственное число — край спектра, поэтому сходится
    /// за десятки применений оператора независимо от отрицательной части спектра (растянутые элементы).
    /// </summary>
    internal static (double value, double[] vector)? LargestPositiveEigen(Func<double[], double[]> op, int n)
    {
        int m = Math.Min(n, 60);
        var start = Seed(n, 0);
        double theta = 0, scale = 0;
        double[] ritz = start;
        for (int restart = 0; restart < 30; restart++)
        {
            var q = new List<double[]> { start };
            var alpha = new List<double>();
            var beta = new List<double>();
            for (int j = 0; j < m; j++)
            {
                var w = op(q[j]);
                double a = Dot(q[j], w);
                alpha.Add(a);
                // Полная реортогонализация (дважды) — устойчивость к потере ортогональности.
                for (int pass = 0; pass < 2; pass++)
                    foreach (var qi in q)
                    {
                        double d = Dot(w, qi);
                        for (int i = 0; i < n; i++) w[i] -= d * qi[i];
                    }
                double b = Norm(w);
                scale = Math.Max(scale, Math.Abs(a) + b);
                beta.Add(b);
                if (j == m - 1 || b <= 1e-12 * Math.Max(scale, 1e-300)) break;
                for (int i = 0; i < n; i++) w[i] /= b;
                q.Add(w);
            }

            int k = alpha.Count;
            var t = new double[k, k];
            for (int i = 0; i < k; i++)
            {
                t[i, i] = alpha[i];
                if (i + 1 < k) t[i, i + 1] = t[i + 1, i] = beta[i];
            }
            var (values, vectors) = Jacobi(t);
            int top = Enumerable.Range(0, k).MaxBy(i => values[i]);
            theta = values[top];

            ritz = new double[n];
            for (int i = 0; i < k; i++)
            {
                double c = vectors[i, top];
                for (int r = 0; r < n; r++) ritz[r] += c * q[i][r];
            }
            double norm = Norm(ritz);
            for (int r = 0; r < n; r++) ritz[r] /= norm;

            // Невязка пары Ритца: |β_k · s_k|; подпространство исчерпано (k < m) — решение точное.
            double residual = Math.Abs(beta[k - 1] * vectors[k - 1, top]);
            if (k < m || residual <= 1e-9 * Math.Max(Math.Abs(theta), 1e-300)) break;
            start = ritz;
        }
        if (theta <= 1e-9 * scale) return null;
        return (theta, ritz);
    }

    /// <summary>Детерминированный «случайный» начальный вектор.</summary>
    private static double[] Seed(int n, int k)
    {
        var rnd = new Random(12345 + 7919 * k);
        var v = new double[n];
        for (int i = 0; i < n; i++) v[i] = rnd.NextDouble() - 0.5;
        double norm = Norm(v);
        for (int i = 0; i < n; i++) v[i] /= norm;
        return v;
    }

    /// <summary>Собственные числа и векторы малой симметричной матрицы (метод Якоби).</summary>
    private static (double[] values, double[,] vectors) Jacobi(double[,] a0)
    {
        int n = a0.GetLength(0);
        var a = (double[,])a0.Clone();
        var v = new double[n, n];
        for (int i = 0; i < n; i++) v[i, i] = 1;
        for (int sweep = 0; sweep < 100; sweep++)
        {
            double off = 0;
            for (int i = 0; i < n; i++) for (int j = i + 1; j < n; j++) off += a[i, j] * a[i, j];
            if (off < 1e-30) break;
            for (int pI = 0; pI < n; pI++)
                for (int qI = pI + 1; qI < n; qI++)
                {
                    if (Math.Abs(a[pI, qI]) < 1e-300) continue;
                    double theta = (a[qI, qI] - a[pI, pI]) / (2 * a[pI, qI]);
                    double t = Math.Sign(theta) / (Math.Abs(theta) + Math.Sqrt(theta * theta + 1));
                    if (theta == 0) t = 1;
                    double c = 1 / Math.Sqrt(t * t + 1), s = t * c;
                    for (int k = 0; k < n; k++)
                    {
                        double akp = a[k, pI], akq = a[k, qI];
                        a[k, pI] = c * akp - s * akq; a[k, qI] = s * akp + c * akq;
                    }
                    for (int k = 0; k < n; k++)
                    {
                        double apk = a[pI, k], aqk = a[qI, k];
                        a[pI, k] = c * apk - s * aqk; a[qI, k] = s * apk + c * aqk;
                    }
                    for (int k = 0; k < n; k++)
                    {
                        double vkp = v[k, pI], vkq = v[k, qI];
                        v[k, pI] = c * vkp - s * vkq; v[k, qI] = s * vkp + c * vkq;
                    }
                }
        }
        var values = new double[n];
        for (int i = 0; i < n; i++) values[i] = a[i, i];
        return (values, v);
    }

    private static double Dot(double[] a, double[] b)
    {
        double s = 0;
        for (int i = 0; i < a.Length; i++) s += a[i] * b[i];
        return s;
    }

    private static double Norm(double[] a) => Math.Sqrt(Dot(a, a));
}
