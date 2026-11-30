using Sopromat.Core.Analysis;
using Sopromat.Core.Model;
using Sopromat.Core.Results;

namespace Sopromat.Core.Shafts;

/// <summary>Точка эпюр по длине вала.</summary>
public readonly record struct ShaftStation(double X, double Mv, double Mh, double T, double N, double Wv, double Wh)
{
    /// <summary>Суммарный изгибающий момент √(Mv² + Mh²), Н·м.</summary>
    public double M => Math.Sqrt(Mv * Mv + Mh * Mh);
    /// <summary>Суммарный прогиб, м.</summary>
    public double W => Math.Sqrt(Wv * Wv + Wh * Wh);
    /// <summary>Угол закручивания сечения относительно левого торца, рад.</summary>
    public double Phi { get; init; }
}

/// <summary>Реакция подшипника: в вертикальной и горизонтальной плоскостях, суммарная радиальная, осевая.</summary>
public sealed record ShaftReaction(int Index, double X, double Rv, double Rh, double Ra, double SlopeV, double SlopeH)
{
    public double R => Math.Sqrt(Rv * Rv + Rh * Rh);
    /// <summary>Угол поворота оси вала в подшипнике, рад.</summary>
    public double Slope => Math.Sqrt(SlopeV * SlopeV + SlopeH * SlopeH);
}

/// <summary>Вид расчётного сечения.</summary>
public enum ShaftSectionKind { Smooth, Fillet, Keyway, Spline, PressFit, RingGroove }

/// <summary>
/// Проверка сечения вала: статическая прочность (σэкв = √(σ² + 4τ²) по III теории, номинальные напряжения)
/// и выносливость (S = Sσ·Sτ / √(Sσ² + Sτ²) с эффективными коэффициентами концентрации).
/// </summary>
public sealed record ShaftSectionCheck
{
    public required string Name { get; init; }
    public required ShaftSectionKind Kind { get; init; }
    public required double X { get; init; }
    /// <summary>Наружный диаметр сечения, м.</summary>
    public required double D { get; init; }
    public required double A { get; init; }
    public required double W { get; init; }
    public required double Wp { get; init; }
    public required double M { get; init; }
    public required double T { get; init; }
    public required double N { get; init; }

    /// <summary>Напряжения изгиба (амплитуда для вращающегося вала), растяжения-сжатия, кручения, Па.</summary>
    public double SigmaBend => M / W;
    public double SigmaAxial => Math.Abs(N) / A;
    public double Tau => Math.Abs(T) / Wp;
    /// <summary>Эквивалентное напряжение по III теории, Па.</summary>
    public double SigmaEq => Math.Sqrt(Math.Pow(SigmaBend + SigmaAxial, 2) + 4 * Tau * Tau);

    /// <summary>Теоретический коэффициент концентрации при изгибе (для галтели), иначе null.</summary>
    public double? AlphaSigma { get; init; }
    /// <summary>Эффективные коэффициенты концентрации (для посадки — отношение K/Kd).</summary>
    public required double KSigma { get; init; }
    public required double KTau { get; init; }
    /// <summary>Для посадки с натягом коэффициенты уже включают масштабный фактор.</summary>
    public bool KIncludesSize { get; init; }
    /// <summary>Откуда коэффициенты концентрации (для отчёта).</summary>
    public string Basis { get; init; } = "";

    // ---- Заполняется проверкой ----
    public double Kd { get; init; }
    public double KFSigma { get; init; }
    public double KFTau { get; init; }
    public double KSigmaD { get; init; }
    public double KTauD { get; init; }
    public double SSigma { get; init; }
    public double STau { get; init; }
    public double S { get; init; }
    /// <summary>Запас по текучести σт / σэкв.</summary>
    public double StaticSafety { get; init; }
}

public sealed class ShaftResult
{
    public required IReadOnlyList<ShaftStation> Stations { get; init; }
    public required IReadOnlyList<ShaftReaction> Reactions { get; init; }
    public required IReadOnlyList<ShaftSectionCheck> Sections { get; init; }
    public required double AllowableStress { get; init; }
    public required double RequiredFatigueSafety { get; init; }
    public required double SigmaMinus1 { get; init; }
    public required double TauMinus1 { get; init; }
    /// <summary>Коэффициент наибольшего длительного режима (на него пересчитаны все нагрузки и эпюры).</summary>
    public double LoadFactor { get; init; } = 1;
    /// <summary>Коэффициент кратковременной перегрузки Kп для статической проверки.</summary>
    public double PeakFactor { get; init; } = 1;
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
    /// <summary>Шпонки, шлицы, посадки.</summary>
    public IReadOnlyList<ShaftJointCheck> Joints { get; init; } = Array.Empty<ShaftJointCheck>();
    /// <summary>Подшипники: эквивалентная нагрузка, ресурс, угол поворота.</summary>
    public IReadOnlyList<ShaftBearingCheck> Bearings { get; init; } = Array.Empty<ShaftBearingCheck>();
    /// <summary>Прогибы, закручивание, критическая частота.</summary>
    public ShaftStiffness? Stiffness { get; init; }

    public bool JointsOk => Joints.All(j => j.Ok);
    public bool BearingsOk => Bearings.All(b => b.LifeOk && b.SlopeOk);
    public bool StiffnessOk => Stiffness is not { } s || s.DeflectionOk && s.TwistOk && s.CriticalOk;
    /// <summary>Все проверки вала пройдены.</summary>
    public bool AllOk => StaticOk && FatigueOk && JointsOk && BearingsOk && StiffnessOk;

    public ShaftStation MaxDeflection => Stations.MaxBy(s => s.W);
    /// <summary>Самое нагруженное сечение по выносливости (наименьший S).</summary>
    public ShaftSectionCheck? Critical => Sections.Where(s => double.IsFinite(s.S)).MinBy(s => s.S);
    /// <summary>Статическая прочность — при пиковой нагрузке Kп·σэкв.</summary>
    public bool StaticOk => Sections.All(s => s.SigmaEq * PeakFactor <= AllowableStress * (1 + 1e-9));
    public bool FatigueOk => Sections.All(s => !(s.S < RequiredFatigueSafety));
}
