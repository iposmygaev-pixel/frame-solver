namespace Sopromat.Core.Shafts;

/// <summary>Типоразмер подшипника: обозначение, d, D, B (мм), C, C0 (Н).</summary>
public sealed record BearingSize(string Designation, BearingKind Kind, double D, double OuterD, double B, double C, double C0);

/// <summary>
/// Справочные данные для вала: призматические шпонки (ГОСТ 23360-78), число прямобочных шлицев (ГОСТ 1139-80,
/// лёгкая серия), шариковые радиальные подшипники лёгкой и средней серий (ГОСТ 8338-75), коэффициенты X, Y.
/// Значения типовые — для ответственных узлов сверяйте с каталогом изготовителя.
/// </summary>
public static class ShaftStandards
{
    /// <summary>Шпонка по диаметру вала d (мм): ширина b, высота h, глубина паза вала t1, мм.</summary>
    public static (double b, double h, double t1) Key(double dmm) => dmm switch
    {
        < 8 => (2, 2, 1.2), < 10 => (3, 3, 1.8), < 12 => (4, 4, 2.5), < 17 => (5, 5, 3), < 22 => (6, 6, 3.5),
        < 30 => (8, 7, 4), < 38 => (10, 8, 5), < 44 => (12, 8, 5), < 50 => (14, 9, 5.5), < 58 => (16, 10, 6),
        < 65 => (18, 11, 7), < 75 => (20, 12, 7.5), < 85 => (22, 14, 9), < 95 => (25, 14, 9), < 110 => (28, 16, 10),
        _ => (32, 18, 11),
    };

    /// <summary>Число зубьев: прямобочные — по наружному диаметру (лёгкая серия), эвольвентные — при модуле 2 мм.</summary>
    public static int SplineTeeth(JointKind kind, double outerMm) => kind == JointKind.InvoluteSpline
        ? Math.Max(6, (int)Math.Round(outerMm / 2))
        : outerMm <= 26 ? 6 : outerMm <= 68 ? 8 : 10;

    /// <summary>Шариковые радиальные однорядные подшипники серий 200 и 300.</summary>
    public static IReadOnlyList<BearingSize> Bearings { get; } = new[]
    {
        B("204", 20, 47, 14, 12.7, 6.2), B("205", 25, 52, 15, 14.0, 6.95), B("206", 30, 62, 16, 19.5, 10.0),
        B("207", 35, 72, 17, 25.5, 13.7), B("208", 40, 80, 18, 32.0, 17.8), B("209", 45, 85, 19, 33.2, 18.6),
        B("210", 50, 90, 20, 35.1, 19.8), B("211", 55, 100, 21, 43.6, 25.0), B("212", 60, 110, 22, 52.0, 31.0),
        B("213", 65, 120, 23, 56.0, 34.0), B("214", 70, 125, 24, 61.8, 37.5), B("215", 75, 130, 25, 66.3, 41.0),
        B("216", 80, 140, 26, 70.2, 45.0),
        B("304", 20, 52, 15, 15.9, 7.8), B("305", 25, 62, 17, 22.5, 11.4), B("306", 30, 72, 19, 28.1, 14.6),
        B("307", 35, 80, 21, 33.2, 18.0), B("308", 40, 90, 23, 41.0, 22.4), B("309", 45, 100, 25, 52.7, 30.0),
        B("310", 50, 110, 27, 65.8, 36.0), B("311", 55, 120, 29, 71.5, 41.5), B("312", 60, 130, 31, 81.9, 48.0),
        B("313", 65, 140, 33, 92.3, 56.0), B("314", 70, 150, 35, 104.0, 63.0),
    };

    private static BearingSize B(string name, double d, double outer, double b, double cKn, double c0Kn) =>
        new(name, BearingKind.BallRadial, d, outer, b, cKn * 1e3, c0Kn * 1e3);

    /// <summary>Подшипники с внутренним диаметром d (мм).</summary>
    public static IEnumerable<BearingSize> BearingsFor(double dmm) => Bearings.Where(b => Math.Abs(b.D - dmm) < 0.01);

    // Шариковый радиальный: e и Y по Fa/C0 (X = 0.56 при Fa/Fr > e).
    private static readonly double[] FaC0 = { 0.014, 0.028, 0.056, 0.084, 0.11, 0.17, 0.28, 0.42, 0.56 };
    private static readonly double[] E = { 0.19, 0.22, 0.26, 0.28, 0.30, 0.34, 0.38, 0.42, 0.44 };
    private static readonly double[] Y = { 2.30, 1.99, 1.71, 1.55, 1.45, 1.31, 1.15, 1.04, 1.00 };

    /// <summary>Параметр осевого нагружения e и коэффициент Y для шарикового радиального подшипника.</summary>
    public static (double e, double y) BallFactors(double fa, double c0)
    {
        double r = c0 > 0 ? Math.Clamp(fa / c0, FaC0[0], FaC0[^1]) : FaC0[0];
        int i = 0;
        while (i < FaC0.Length - 2 && r > FaC0[i + 1]) i++;
        double t = (r - FaC0[i]) / (FaC0[i + 1] - FaC0[i]);
        return (E[i] + t * (E[i + 1] - E[i]), Y[i] + t * (Y[i + 1] - Y[i]));
    }

    /// <summary>Допускаемый угол поворота вала в подшипнике, рад.</summary>
    public static double AllowableSlope(BearingKind kind) => kind == BearingKind.BallRadial ? 0.005 : 0.0025;

    /// <summary>Шероховатость Ra, мкм, для вида обработки.</summary>
    public static double Ra(SurfaceFinish f) => f switch
    {
        SurfaceFinish.Polished => 0.4, SurfaceFinish.Ground => 0.8, SurfaceFinish.FineTurned => 1.6, SurfaceFinish.Turned => 3.2, _ => 6.3,
    };
}
