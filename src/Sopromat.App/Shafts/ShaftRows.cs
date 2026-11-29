using Sopromat.Core.Shafts;
using static Sopromat.App.Editor.Units;

namespace Sopromat.App.Shafts;

/// <summary>Названия для списков модуля «Вал»: виды соединений, способ выполнения паза, типы и каталог подшипников.</summary>
public static class ShaftNames
{
    public static readonly string[] JointKinds = { "Шпоночный паз", "Шлицы прямобочные", "Шлицы эвольвентные", "Посадка с натягом", "Канавка под кольцо" };
    public static readonly string[] Cutters = { "концевая фреза", "дисковая фреза" };
    public static readonly string[] BearingKinds = Enum.GetValues<BearingKind>().Select(ShaftStandards.KindName).ToArray();

    /// <summary>Каталог подшипников по возрастанию d: «209  (d45×D85×B19, C = 33.2 кН, шариковый радиальный)».</summary>
    public static IReadOnlyList<BearingSize> CatalogSizes { get; } = ShaftStandards.Bearings.OrderBy(b => b.D).ThenBy(b => b.Designation).ToList();

    public static IEnumerable<string> Catalog() => CatalogSizes
        .Select(b => $"{b.Designation}  (d{b.D:0}×D{b.OuterD:0}×B{b.B:0}, C = {b.C / 1e3:0.#} кН, {ShaftStandards.KindName(b.Kind)})");

    /// <summary>Имя опоры: A, B, C…</summary>
    public static string Bearing(int index) => ((char)('A' + index)).ToString();
}

/// <summary>Строка проверки сечения (только чтение).</summary>
public sealed record SectionCheckRow(double XValue, string X, string Name, string D, string M, string T, string SigmaEq, string StaticSafety,
    string KSigma, string KTau, string KSigmaD, string KTauD, string SSigma, string STau, string S, string Status, bool Bad);

public sealed record BearingCheckRow(string Name, string X, string Rv, string Rh, string Fr, string S, string Fa, string XY, string P,
    string C, string Lh, string RequiredLh, string S0, string Fits, string Slope, string AllowSlope, string Status, string Note, bool Bad);

public sealed record JointCheckRow(string Name, string T, string Length, string Crush, string AllowCrush, string Shear, string AllowShear,
    string Pressure, string Interference, string Fit, string Status, string Detail, bool Bad);

public sealed record StiffnessRow(string Name, string Value, string Allowable, string Status, bool Bad);
