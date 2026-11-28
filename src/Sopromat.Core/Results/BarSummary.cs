namespace Sopromat.Core.Results;

/// <summary>
/// Сводка по стержню для таблиц и легенд: концевые усилия, экстремумы M и наибольший прогиб.
/// Поиск экстремумов — самая затратная часть постобработки, поэтому сводка считается один раз
/// (параллельно по стержням) и переиспользуется.
/// </summary>
public sealed record BarSummary(
    int BarId,
    double Length,
    (double N, double Q, double M) Start,
    (double N, double Q, double M) End,
    Extremum M,
    /// <summary>Наибольший по модулю прогиб (вдоль местной оси y), м.</summary>
    double MaxDeflection)
{
    public static BarSummary Of(BarResult b) =>
        new(b.BarId, b.Length, b.Start, b.End, b.Extremes(Quantity.M), Math.Abs(b.Extremes(Quantity.Deflection).AbsMax));

    /// <summary>Сводки по всем стержням загружения, в порядке стержней модели.</summary>
    public static IReadOnlyList<BarSummary> Of(LoadCaseResult result) =>
        result.Bars.Values.AsParallel().AsOrdered().Select(Of).ToList();
}
