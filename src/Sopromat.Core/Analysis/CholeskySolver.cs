namespace Sopromat.Core.Analysis;

/// <summary>
/// Разложение Холецкого для симметричной положительно определённой матрицы жёсткости.
/// Раскладывается один раз, затем решается для любого числа загружений.
/// Для схем в сотни узлов плотной матрицы достаточно; ленточный/разреженный вариант — позже.
/// </summary>
internal sealed class CholeskySolver
{
    private readonly double[,] _l;
    private readonly int _n;

    /// <param name="k">Матрица (не изменяется).</param>
    /// <param name="onSingular">Вызывается с номером строки, если матрица вырождена (механизм).</param>
    public CholeskySolver(double[,] k, Action<int> onSingular)
    {
        _n = k.GetLength(0);
        _l = new double[_n, _n];
        for (int j = 0; j < _n; j++)
        {
            double d = k[j, j];
            for (int p = 0; p < j; p++) d -= _l[j, p] * _l[j, p];
            // Относительный критерий: жёсткость по направлению «съедена» почти полностью.
            if (!(d > 1e-11 * Math.Abs(k[j, j])) || k[j, j] <= 0)
            {
                onSingular(j);
                throw new InvalidOperationException("Матрица жёсткости вырождена.");
            }
            double ljj = Math.Sqrt(d);
            _l[j, j] = ljj;
            for (int i = j + 1; i < _n; i++)
            {
                double s = k[i, j];
                for (int p = 0; p < j; p++) s -= _l[i, p] * _l[j, p];
                _l[i, j] = s / ljj;
            }
        }
    }

    public double[] Solve(double[] b)
    {
        var y = new double[_n];
        for (int i = 0; i < _n; i++)
        {
            double s = b[i];
            for (int p = 0; p < i; p++) s -= _l[i, p] * y[p];
            y[i] = s / _l[i, i];
        }
        var x = new double[_n];
        for (int i = _n - 1; i >= 0; i--)
        {
            double s = y[i];
            for (int p = i + 1; p < _n; p++) s -= _l[p, i] * x[p];
            x[i] = s / _l[i, i];
        }
        return x;
    }
}
