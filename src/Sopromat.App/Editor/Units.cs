using System.Globalization;

namespace Sopromat.App.Editor;

/// <summary>Единицы интерфейса: м, кН, кН·м, кН/м, мм, мрад, см², см⁴, МПа. Ядро работает в СИ.</summary>
public static class Units
{
    public const double kN = 1e3;
    public const double MPa = 1e6;
    public const double cm2 = 1e-4;
    public const double cm4 = 1e-8;
    public const double cm3 = 1e-6;
    public const double mm = 1e-3;

    public static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    /// <summary>Число для подписи: 3 значащие цифры, без «−0».</summary>
    public static string Short(double v)
    {
        if (Math.Abs(v) < 5e-4) return "0";
        double a = Math.Abs(v);
        string f = a >= 100 ? "F1" : a >= 10 ? "F2" : "F3";
        return v.ToString(f, Culture).TrimEnd('0').TrimEnd('.');
    }

    /// <summary>Разбор числа: принимает и точку, и запятую.</summary>
    public static bool TryParse(string? text, out double value) =>
        double.TryParse((text ?? "").Trim().Replace(',', '.'), NumberStyles.Float, Culture, out value);
}
