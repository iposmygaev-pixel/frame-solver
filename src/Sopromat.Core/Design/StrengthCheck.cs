using Sopromat.Core.Analysis;
using Sopromat.Core.Model;
using Sopromat.Core.Results;

namespace Sopromat.Core.Design;

public enum StrengthStatus
{
    /// <summary>σmax ≤ [σ].</summary>
    Ok,
    /// <summary>σmax > [σ].</summary>
    Exceeded,
    /// <summary>Не задан W сечения или σт материала.</summary>
    NoData,
}

/// <summary>Результат проверки одного стержня по огибающей.</summary>
public sealed record BarStrength(
    int BarId,
    int SectionId,
    int MaterialId,
    StrengthStatus Status,
    /// <summary>Наибольшее нормальное напряжение σ = |N|/A + |M|/W, Па.</summary>
    double SigmaMax,
    /// <summary>Допускаемое напряжение [σ] = σт / n, Па.</summary>
    double Allowable,
    /// <summary>Сечение, где достигается максимум, м от начала стержня.</summary>
    double X,
    /// <summary>Загружение или сочетание, дающее максимум.</summary>
    string CaseName,
    double N,
    double M)
{
    /// <summary>Коэффициент использования σmax / [σ].</summary>
    public double Utilization => Allowable > 0 ? SigmaMax / Allowable : double.NaN;
    /// <summary>Фактический запас по текучести σт / σmax.</summary>
    public double ActualSafety(double yieldStrength) => SigmaMax > 0 ? yieldStrength / SigmaMax : double.PositiveInfinity;
}

/// <summary>
/// Проверка прочности по нормальным напряжениям: σmax = |N|/A + |M|/W ≤ [σ] = σт / n.
/// Максимум ищется по длине каждого стержня и по огибающей всех загружений и сочетаний.
/// </summary>
public static class StrengthCheck
{
    public static IReadOnlyList<BarStrength> Run(StructuralModel model, AnalysisResult result)
    {
        var sections = model.Sections.ToDictionary(s => s.Id);
        var materials = model.Materials.ToDictionary(m => m.Id);
        double n = model.Design.SafetyFactor;
        var list = new List<BarStrength>();

        foreach (var bar in model.Bars)
        {
            var sec = sections[bar.SectionId];
            var mat = materials[bar.MaterialId];
            double allowable = mat.YieldStrength / n;

            double best = -1, bestX = 0, bestN = 0, bestM = 0;
            string bestCase = "";
            foreach (var c in result.All)
            {
                var br = c.Bars[bar.Id];
                foreach (double x in CandidatePoints(br))
                    foreach (var side in new[] { Side.Left, Side.Right })
                    {
                        double nn = br.Evaluate(Quantity.N, x, side), mm = br.Evaluate(Quantity.M, x, side);
                        double sigma = Math.Abs(nn) / sec.A + (sec.W > 0 ? Math.Abs(mm) / sec.W : 0);
                        if (sigma > best) { best = sigma; bestX = x; bestN = nn; bestM = mm; bestCase = c.Name; }
                    }
            }

            var status = sec.W <= 0 || mat.YieldStrength <= 0 ? StrengthStatus.NoData
                : best <= allowable * (1 + 1e-9) ? StrengthStatus.Ok : StrengthStatus.Exceeded;
            list.Add(new BarStrength(bar.Id, sec.Id, mat.Id, status, best, allowable, bestX, bestCase, bestN, bestM));
        }
        return list;
    }

    /// <summary>Точки, где может быть максимум σ: границы участков, экстремумы M и N, плюс равномерная сетка.</summary>
    private static IEnumerable<double> CandidatePoints(BarResult br)
    {
        var pts = new List<double>(br.Breakpoints);
        var m = br.Extremes(Quantity.M); pts.Add(m.XMax); pts.Add(m.XMin);
        var nn = br.Extremes(Quantity.N); pts.Add(nn.XMax); pts.Add(nn.XMin);
        for (int i = 0; i <= 20; i++) pts.Add(br.Length * i / 20);
        return pts;
    }

    /// <summary>
    /// Подбор наименьшего профиля из семейства для всех стержней с данным сечением.
    /// Каждый кандидат проверяется полным пересчётом: в статически неопределимых системах
    /// усилия зависят от жёсткостей. Возвращает профиль или null, если не подходит даже наибольший.
    /// Модель после вызова остаётся прежней.
    /// </summary>
    public static Section? SelectProfile(StructuralModel model, int sectionId, IReadOnlyList<Section> family)
    {
        var section = model.Sections.First(s => s.Id == sectionId);
        var saved = section.Clone(section.Id);
        try
        {
            foreach (var candidate in family.OrderBy(p => p.A))
            {
                Assign(section, candidate);
                var check = Run(model, StaticAnalysis.Run(model)).Where(b => b.SectionId == sectionId).ToList();
                if (check.Count > 0 && check.All(b => b.Status == StrengthStatus.Ok)) return candidate;
            }
            return null;
        }
        finally
        {
            Assign(section, saved);
        }
    }

    private static void Assign(Section target, Section source)
    {
        target.Name = source.Name; target.A = source.A; target.I = source.I; target.W = source.W;
    }
}
