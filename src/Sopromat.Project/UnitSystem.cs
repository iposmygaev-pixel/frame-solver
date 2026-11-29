using System.Globalization;
using Sopromat.Core.Model;

namespace Sopromat.Project;

/// <summary>Единица отображения: сколько единиц СИ в одной единице и подпись.</summary>
public readonly record struct Unit(double Si, string Label)
{
    /// <summary>Значение СИ → в этой единице.</summary>
    public double From(double si) => si / Si;
    /// <summary>Значение в этой единице → СИ.</summary>
    public double To(double value) => value * Si;
}

/// <summary>
/// Система единиц ввода и вывода. Расчётное ядро работает в СИ; перевод — только здесь.
/// Напряжения и модуль упругости — всегда МПа, перемещения — мм, углы поворота — мрад, плотность — кг/м³.
/// </summary>
public sealed record UnitSystem(
    UnitPreset Preset,
    string Name,
    Unit Length,
    Unit Force,
    Unit Moment,
    Unit LineLoad,
    Unit Area,
    Unit Inertia,
    Unit SectionModulus,
    Unit Spring,
    Unit RotationalSpring,
    /// <summary>Шаги сетки (в единицах длины) и шаг по умолчанию.</summary>
    double[] GridSteps,
    double DefaultGridStep,
    /// <summary>Сколько знаков после запятой показывать для координат.</summary>
    int LengthDigits)
{
    public static readonly Unit Stress = new(1e6, "МПа");
    public static readonly Unit Displacement = new(1e-3, "мм");
    public static readonly Unit Rotation = new(1e-3, "мрад");

    public static UnitSystem Mechanical { get; } = new(UnitPreset.Mechanical, "Машиностроение (мм, Н, Н·м)",
        Length: new(1e-3, "мм"), Force: new(1, "Н"), Moment: new(1, "Н·м"), LineLoad: new(1e3, "Н/мм"),
        Area: new(1e-6, "мм²"), Inertia: new(1e-12, "мм⁴"), SectionModulus: new(1e-9, "мм³"),
        Spring: new(1e3, "Н/мм"), RotationalSpring: new(1, "Н·м/рад"),
        GridSteps: new double[] { 1, 2, 5, 10, 25, 50, 100 }, DefaultGridStep: 10, LengthDigits: 1);

    public static UnitSystem Structural { get; } = new(UnitPreset.Structural, "Строительство (м, кН, кН·м)",
        Length: new(1, "м"), Force: new(1e3, "кН"), Moment: new(1e3, "кН·м"), LineLoad: new(1e3, "кН/м"),
        Area: new(1e-4, "см²"), Inertia: new(1e-8, "см⁴"), SectionModulus: new(1e-6, "см³"),
        Spring: new(1e3, "кН/м"), RotationalSpring: new(1e3, "кН·м/рад"),
        GridSteps: new double[] { 0.05, 0.1, 0.25, 0.5, 1, 2 }, DefaultGridStep: 0.5, LengthDigits: 3);

    public static UnitSystem Of(UnitPreset preset) => preset == UnitPreset.Structural ? Structural : Mechanical;

    public static IReadOnlyList<UnitSystem> All { get; } = new[] { Mechanical, Structural };

    /// <summary>Длина в единицах системы с подходящим числом знаков.</summary>
    public string FormatLength(double si) => Length.From(si).ToString("F" + LengthDigits, CultureInfo.InvariantCulture);
}
