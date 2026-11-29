using System.Globalization;

namespace Sopromat.App;

/// <summary>Числа для таблиц, «Подробностей» и отчётов: «∞» — бесконечный запас или ресурс, «—» — не определено (NaN).</summary>
internal static class Fmt
{
    public static string Num(double v, string format = "0.##", IFormatProvider? culture = null) =>
        double.IsNaN(v) ? "—" : double.IsInfinity(v) ? (v > 0 ? "∞" : "−∞") : v.ToString(format, culture ?? Editor.Units.Culture);

    /// <summary>Номер в ключе пункта дерева «prefix:N» или −1.</summary>
    public static int KeyIndex(string key, string prefix) =>
        key.StartsWith(prefix, StringComparison.Ordinal) && int.TryParse(key.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int i) ? i : -1;
}
