using System.Globalization;
using Sopromat.Project;

namespace Sopromat.App.Editor;

/// <summary>
/// Единицы интерфейса — по текущей системе единиц проекта (<see cref="UnitSystem"/>).
/// Ядро работает в СИ; перевод — только при вводе и выводе.
/// </summary>
public static class Units
{
    /// <summary>Система единиц открытого проекта.</summary>
    public static UnitSystem Current { get; set; } = UnitSystem.Mechanical;

    public static Unit L => Current.Length;
    public static Unit F => Current.Force;
    public static Unit Mo => Current.Moment;
    public static Unit Q => Current.LineLoad;
    public static Unit Ar => Current.Area;
    public static Unit In => Current.Inertia;
    public static Unit Wm => Current.SectionModulus;
    public static Unit Ks => Current.Spring;
    public static Unit Kr => Current.RotationalSpring;

    /// <summary>
    /// Подстановка единиц в подпись: {L} длина, {F} сила, {M} момент, {Q} распределённая нагрузка,
    /// {A} площадь, {I} момент инерции, {W} момент сопротивления, {K} жёсткость пружины, {KR} поворотной пружины.
    /// </summary>
    public static string Format(string template) => template
        .Replace("{L}", L.Label).Replace("{F}", F.Label).Replace("{M}", Mo.Label).Replace("{Q}", Q.Label)
        .Replace("{A}", Ar.Label).Replace("{I}", In.Label).Replace("{W}", Wm.Label)
        .Replace("{KR}", Kr.Label).Replace("{K}", Ks.Label);

    public const double MPa = 1e6;
    public const double mm = 1e-3;

    public static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    /// <summary>Число для подписи: 3–4 значащие цифры, без «−0».</summary>
    public static string Short(double v)
    {
        if (Math.Abs(v) < 5e-4) return "0";
        double a = Math.Abs(v);
        string f = a >= 1000 ? "F0" : a >= 100 ? "F1" : a >= 10 ? "F2" : "F3";
        string s = v.ToString(f, Culture);
        // Незначащие нули — только в дробной части (иначе 4000 превращалось в «4»).
        return s.Contains('.') ? s.TrimEnd('0').TrimEnd('.') : s;
    }

    /// <summary>Разбор числа: принимает и точку, и запятую.</summary>
    public static bool TryParse(string? text, out double value) =>
        double.TryParse((text ?? "").Trim().Replace(',', '.'), NumberStyles.Float, Culture, out value) && double.IsFinite(value);
}
