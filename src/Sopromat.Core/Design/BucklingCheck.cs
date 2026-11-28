using Sopromat.Core.Analysis;
using Sopromat.Core.Model;
using Sopromat.Core.Results;

namespace Sopromat.Core.Design;

public enum BucklingStatus
{
    /// <summary>Запас устойчивости не меньше требуемого.</summary>
    Ok,
    /// <summary>Запас устойчивости меньше требуемого.</summary>
    Insufficient,
    /// <summary>Стержень не сжат ни в одном загружении.</summary>
    NotCompressed,
}

/// <summary>По какой зависимости найдено критическое напряжение.</summary>
public enum BucklingRange
{
    /// <summary>Большая гибкость λ ≥ λпред: формула Эйлера σкр = π²E/λ².</summary>
    Euler,
    /// <summary>Средняя гибкость λ0 ≤ λ &lt; λпред: линейная зависимость от σт до σпц (типа Ясинского).</summary>
    Intermediate,
    /// <summary>Малая гибкость λ &lt; λ0: σкр = σт.</summary>
    Short,
}

/// <summary>Проверка устойчивости сжатого стержня по огибающей загружений.</summary>
public sealed record BarBuckling(
    int BarId,
    BucklingStatus Status,
    /// <summary>Наибольшая сжимающая сила (отрицательная), Н.</summary>
    double N,
    string CaseName,
    double Mu,
    /// <summary>Гибкость λ = μ·L / i, i = √(Imin/A).</summary>
    double Slenderness,
    BucklingRange Range,
    /// <summary>Критическое напряжение, Па.</summary>
    double CriticalStress,
    /// <summary>Критическая сила Nкр = σкр·A, Н.</summary>
    double CriticalForce,
    /// <summary>Фактический запас устойчивости nу = Nкр / |N|.</summary>
    double Safety,
    /// <summary>Требуемый запас [nу].</summary>
    double Required,
    /// <summary>
    /// Коэффициент μ, соответствующий расчёту рамы в целом: μ = (π/L)·√(E·I/(λкр·|N|)) для загружения
    /// с наибольшим сжатием (в плоскости рамы). Подсказка для выбора μ; null — нет данных.
    /// </summary>
    double? MuFromFrame);

/// <summary>
/// Проверка устойчивости сжатых стержней по гибкости (как в курсе сопротивления материалов):
/// λ = μL/i; при λ ≥ λпред = π√(E/σпц) — по Эйлеру; при λ0 ≤ λ &lt; λпред (λ0 = 0.4·λпред) — линейно от σт до σпц;
/// при λ &lt; λ0 — σкр = σт. Запас nу = σкр·A / |N| сравнивается с требуемым [nу].
/// Гибкость считается по наименьшему моменту инерции сечения (с учётом потери устойчивости из плоскости).
/// </summary>
public static class BucklingCheck
{
    public static IReadOnlyList<BarBuckling> Run(StructuralModel model, AnalysisResult result,
        IReadOnlyList<StabilityResult>? frame = null)
    {
        var sections = model.Sections.ToDictionary(s => s.Id);
        var materials = model.Materials.ToDictionary(m => m.Id);
        var cases = result.All.ToList();
        var lambdaCr = frame?.ToDictionary(f => (f.Id, f.IsCombination), f => f.CriticalFactor);
        double required = model.Design.StabilitySafetyFactor;

        return model.Bars.AsParallel().AsOrdered().Select(bar =>
        {
            var sec = sections[bar.SectionId];
            var mat = materials[bar.MaterialId];

            // Наибольшее сжатие по длине и по всем загружениям.
            double nMin = 0;
            LoadCaseResult? worst = null;
            foreach (var c in cases)
            {
                var br = c.Bars[bar.Id];
                foreach (double x in br.Breakpoints.Concat(Enumerable.Range(0, 9).Select(i => br.Length * i / 8)))
                    foreach (var side in new[] { Side.Left, Side.Right })
                    {
                        double n = br.Evaluate(Quantity.N, x, side);
                        if (n < nMin) { nMin = n; worst = c; }
                    }
            }

            double length = result.LoadCases.Count > 0 ? result.LoadCases[0].Bars[bar.Id].Length
                : result.Combinations[0].Bars[bar.Id].Length;
            double i = Math.Sqrt(sec.EffectiveIMin / sec.A);
            double lambda = bar.BucklingFactor * length / i;
            var (sigmaCr, range) = CriticalStress(lambda, mat);
            double nCr = sigmaCr * sec.A;

            if (worst is null || nMin > -1e-9)
                return new BarBuckling(bar.Id, BucklingStatus.NotCompressed, 0, "", bar.BucklingFactor, lambda, range,
                    sigmaCr, nCr, double.PositiveInfinity, required, null);

            double safety = nCr / -nMin;
            double? muFrame = null;
            if (lambdaCr is not null && lambdaCr.TryGetValue((worst.Id, worst.IsCombination), out var lcr) && lcr is { } l && l > 0)
                muFrame = Math.PI / length * Math.Sqrt(mat.E * sec.I / (l * -nMin));

            return new BarBuckling(bar.Id, safety >= required * (1 - 1e-9) ? BucklingStatus.Ok : BucklingStatus.Insufficient,
                nMin, worst.Name, bar.BucklingFactor, lambda, range, sigmaCr, nCr, safety, required, muFrame);
        }).ToList();
    }

    /// <summary>Критическое напряжение по гибкости. Без σт — только по Эйлеру.</summary>
    public static (double sigma, BucklingRange range) CriticalStress(double lambda, Material mat)
    {
        double euler = lambda > 0 ? Math.PI * Math.PI * mat.E / (lambda * lambda) : double.PositiveInfinity;
        double sy = mat.YieldStrength, spc = mat.EffectiveProportionalLimit;
        if (sy <= 0 || spc <= 0) return (euler, BucklingRange.Euler);
        double lambdaLim = Math.PI * Math.Sqrt(mat.E / spc);
        double lambda0 = 0.4 * lambdaLim;
        if (lambda >= lambdaLim) return (euler, BucklingRange.Euler);
        if (lambda >= lambda0)
            return (sy - (sy - spc) * (lambda - lambda0) / (lambdaLim - lambda0), BucklingRange.Intermediate);
        return (sy, BucklingRange.Short);
    }
}
