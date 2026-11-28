namespace Sopromat.Core.Results;

/// <summary>Перемещения узла в глобальных осях: м, м, рад.</summary>
public readonly record struct NodeDisplacement(int NodeId, double Ux, double Uy, double Rz);

/// <summary>
/// Реакция опоры (сила, с которой опора действует на конструкцию).
/// Rx, Ry, Mz — в глобальных осях; LocalRx, LocalRy — в осях опоры (для наклонных опор).
/// Включает усилия в упругих связях.
/// </summary>
public readonly record struct SupportReaction(int NodeId, double Rx, double Ry, double Mz, double LocalRx, double LocalRy);

/// <summary>Невязка равновесия всей системы (внешние нагрузки + реакции). Должна быть ≈ 0.</summary>
public readonly record struct EquilibriumResidual(double Fx, double Fy, double Mz);

/// <summary>Результаты одного загружения или сочетания.</summary>
public sealed class LoadCaseResult
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public bool IsCombination { get; init; }
    public required IReadOnlyDictionary<int, NodeDisplacement> Displacements { get; init; }
    public required IReadOnlyList<SupportReaction> Reactions { get; init; }
    public required IReadOnlyDictionary<int, BarResult> Bars { get; init; }
    public EquilibriumResidual Equilibrium { get; init; }

    public SupportReaction Reaction(int nodeId) => Reactions.Single(r => r.NodeId == nodeId);
}

/// <summary>Результаты расчёта по всем загружениям и сочетаниям.</summary>
public sealed class AnalysisResult
{
    public AnalysisResult(IReadOnlyList<LoadCaseResult> loadCases, IReadOnlyList<LoadCaseResult> combinations, IReadOnlyList<string> warnings)
    {
        LoadCases = loadCases; Combinations = combinations; Warnings = warnings;
    }

    public IReadOnlyList<LoadCaseResult> LoadCases { get; }
    public IReadOnlyList<LoadCaseResult> Combinations { get; }
    /// <summary>Предупреждения, не мешающие расчёту.</summary>
    public IReadOnlyList<string> Warnings { get; }

    public IEnumerable<LoadCaseResult> All => LoadCases.Concat(Combinations);

    public LoadCaseResult LoadCase(int id) => LoadCases.Single(c => c.Id == id);
    public LoadCaseResult Combination(int id) => Combinations.Single(c => c.Id == id);
}
