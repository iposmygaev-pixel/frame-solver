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

    /// <summary>
    /// Число для таблицы результатов: 4 значащие цифры с постоянным числом знаков для порядка величины
    /// (2400, 144.0, 87.85, 0.977), ноль — «0», без «−0» и экспоненты.
    /// </summary>
    public static string Table(double v)
    {
        double a = Math.Abs(v);
        if (a < 5e-7) return "0";
        string f = a >= 1000 ? "F0" : a >= 100 ? "F1" : a >= 10 ? "F2" : a >= 0.1 ? "F3" : "F4";
        return v.ToString(f, Culture);
    }

    /// <summary>Знаков после точки для колонки, где наибольшее по модулю значение — maxAbs (4 значащие цифры).</summary>
    public static int Decimals(double maxAbs) => maxAbs >= 1000 ? 0 : maxAbs >= 100 ? 1 : maxAbs >= 10 ? 2 : maxAbs >= 0.1 ? 3 : 4;

    /// <summary>Число с заданным числом знаков; пренебрежимо малое — «0» (без «−0.00»).</summary>
    public static string Fixed(double v, int decimals) =>
        Math.Abs(v) < 0.5 * Math.Pow(10, -decimals) ? "0" : v.ToString("F" + decimals, Culture);

    /// <summary>
    /// Разбор числа: точка или запятая, пробелы-разделители тысяч («1 000»), типографский минус «−»
    /// (так программа сама выводит отрицательные числа — их копируют обратно). Только конечные значения.
    /// </summary>
    public static bool TryParse(string? text, out double value)
    {
        var t = (text ?? "").Trim().Replace('−', '-').Replace('–', '-').Replace(',', '.')
            .Replace(" ", "").Replace("\u00A0", "").Replace("\u202F", "");
        return double.TryParse(t, NumberStyles.Float, Culture, out value) && double.IsFinite(value);
    }
}
