namespace Sopromat.Core.Analysis;

/// <summary>
/// Разложение Холецкого симметричной положительно определённой ленточной матрицы.
/// Хранится только нижняя лента: память O(n·b), разложение O(n·b²), решение O(n·b),
/// где b — полуширина ленты (после перенумерации узлов она мала).
/// </summary>
internal sealed class BandedCholesky
{
    private readonly int _n;
    private readonly int _bw;
    private readonly double[] _a;      // _a[i * (_bw + 1) + (j - i + _bw)] = A[i, j], i - _bw ≤ j ≤ i
    private double[]? _original;       // A до разложения — для уточнения решения по невязке
    private const int MaxRefinementEntries = 10_000_000;
    private bool _factored;

    public BandedCholesky(int n, int halfBandwidth)
    {
        _n = n;
        _bw = Math.Max(0, Math.Min(halfBandwidth, Math.Max(0, n - 1)));
        _a = new double[(long)n * (_bw + 1) > int.MaxValue
            ? throw new InvalidOperationException("Слишком большая система для ленточного решателя.")
            : n * (_bw + 1)];
    }

    public int Size => _n;
    public int HalfBandwidth => _bw;

    private int Index(int i, int j) => i * (_bw + 1) + (j - i + _bw);

    /// <summary>A[i, j] += v (симметрично; хранится элемент нижнего треугольника).</summary>
    public void Add(int i, int j, double v)
    {
        if (j > i) (i, j) = (j, i);
        if (i - j > _bw) throw new InvalidOperationException("Элемент вне ленты матрицы.");
        _a[Index(i, j)] += v;
    }

    /// <summary>
    /// Разложение на месте. Если матрица вырождена (механизм), вызывается onSingular с номером строки
    /// (вызов должен выбросить исключение).
    /// </summary>
    /// <summary>Наименьшая доля жёсткости, оставшаяся после исключения (иначе — механизм).</summary>
    public const double PivotTolerance = 4e-10;

    public void Factor(Action<int> onSingular)
    {
        // Копия для уточнения — пока она не тяжелее ~80 МБ (иначе решение без уточнения, как прямой Холецкий).
        _original = _a.Length <= MaxRefinementEntries ? (double[])_a.Clone() : null;
        var diag = new double[_n];
        for (int i = 0; i < _n; i++) diag[i] = _a[Index(i, i)];

        for (int i = 0; i < _n; i++)
        {
            int j0 = Math.Max(0, i - _bw);
            for (int j = j0; j <= i; j++)
            {
                double s = _a[Index(i, j)];
                int k0 = Math.Max(j0, j - _bw);
                int ii = Index(i, k0), jj = Index(j, k0);
                for (int k = k0; k < j; k++, ii++, jj++) s -= _a[ii] * _a[jj];
                if (j < i)
                {
                    _a[Index(i, j)] = s / _a[Index(j, j)];
                }
                else
                {
                    // Жёсткость по направлению «съедена» почти полностью (относительно своей диагонали). Порог — по
                    // тысячам случайных рам: у механизмов отношение ≤ 6·10⁻¹¹, у неизменяемых систем ≥ 8·10⁻⁹.
                    // Сравнивать с наибольшей диагональю системы нельзя: короткий элемент (нагрузка в 0.01 мм от опоры
                    // вала) даёт жёсткость ~10²⁰, и обычные повороты выглядели бы «механизмом».
                    if (!(diag[i] > 0) || !(s > PivotTolerance * diag[i]))
                    {
                        onSingular(i);
                        throw new InvalidOperationException("Матрица жёсткости вырождена.");
                    }
                    _a[Index(i, i)] = Math.Sqrt(s);
                }
            }
        }
        _factored = true;
    }

    /// <summary>
    /// Решение A·x = b с итерационным уточнением: x += A⁻¹·(b − A·x). Плохо обусловленные системы
    /// (длинные гибкие фермы, большой разброс жёсткостей) так получают невязку на уровне округления.
    /// </summary>
    public double[] Solve(double[] b)
    {
        var x = SolveUpper(SolveLower(b));
        double bNorm = 0;
        foreach (double v in b) bNorm = Math.Max(bNorm, Math.Abs(v));
        if (bNorm == 0 || _original is null) return x;
        for (int iter = 0; iter < 3; iter++)
        {
            var ax = Multiply(_original, x);
            var r = new double[_n];
            double rNorm = 0;
            for (int i = 0; i < _n; i++) { r[i] = b[i] - ax[i]; rNorm = Math.Max(rNorm, Math.Abs(r[i])); }
            if (rNorm <= 1e-14 * bNorm) break;
            var dx = SolveUpper(SolveLower(r));
            for (int i = 0; i < _n; i++) x[i] += dx[i];
        }
        return x;
    }

    /// <summary>Решение L·y = b (после разложения A = L·Lᵀ).</summary>
    public double[] SolveLower(double[] b)
    {
        if (!_factored) throw new InvalidOperationException("Матрица не разложена.");
        var y = new double[_n];
        for (int i = 0; i < _n; i++)
        {
            double s = b[i];
            int k0 = Math.Max(0, i - _bw);
            for (int k = k0, ik = Index(i, k0); k < i; k++, ik++) s -= _a[ik] * y[k];
            y[i] = s / _a[Index(i, i)];
        }
        return y;
    }

    /// <summary>Произведение симметричной ленточной матрицы (до разложения) на вектор.</summary>
    public double[] Multiply(double[] x)
    {
        if (_factored) throw new InvalidOperationException("Матрица уже разложена.");
        return Multiply(_a, x);
    }

    private double[] Multiply(double[] band, double[] x)
    {
        var y = new double[_n];
        for (int i = 0; i < _n; i++)
        {
            int j0 = Math.Max(0, i - _bw);
            for (int j = j0, ij = Index(i, j0); j <= i; j++, ij++)
            {
                double a = band[ij];
                if (a == 0) continue;
                y[i] += a * x[j];
                if (j != i) y[j] += a * x[i];
            }
        }
        return y;
    }

    /// <summary>Решение Lᵀ·x = y.</summary>
    public double[] SolveUpper(double[] y)
    {
        if (!_factored) throw new InvalidOperationException("Матрица не разложена.");
        var x = new double[_n];
        for (int i = _n - 1; i >= 0; i--)
        {
            double s = y[i];
            int k1 = Math.Min(_n - 1, i + _bw);
            for (int k = i + 1; k <= k1; k++) s -= _a[Index(k, i)] * x[k];
            x[i] = s / _a[Index(i, i)];
        }
        return x;
    }
}

/// <summary>Перенумерация узлов для уменьшения ширины ленты (обратный алгоритм Катхилла–Макки).</summary>
internal static class NodeOrdering
{
    /// <summary>Возвращает position[i] — новый порядковый номер узла i.</summary>
    public static int[] ReverseCuthillMcKee(int count, IEnumerable<(int a, int b)> edges)
    {
        var adj = new List<int>[count];
        for (int i = 0; i < count; i++) adj[i] = new List<int>();
        foreach (var (a, b) in edges)
        {
            if (a == b) continue;
            adj[a].Add(b); adj[b].Add(a);
        }
        for (int i = 0; i < count; i++) adj[i] = adj[i].Distinct().OrderBy(n => adj[n].Count).ToList();

        var order = new List<int>(count);
        var seen = new bool[count];
        // Каждая связная часть — от узла наименьшей степени.
        foreach (int start in Enumerable.Range(0, count).OrderBy(i => adj[i].Count))
        {
            if (seen[start]) continue;
            var queue = new Queue<int>();
            queue.Enqueue(start); seen[start] = true;
            while (queue.Count > 0)
            {
                int v = queue.Dequeue();
                order.Add(v);
                foreach (int w in adj[v])
                    if (!seen[w]) { seen[w] = true; queue.Enqueue(w); }
            }
        }
        order.Reverse();
        var position = new int[count];
        for (int p = 0; p < count; p++) position[order[p]] = p;
        return position;
    }
}
