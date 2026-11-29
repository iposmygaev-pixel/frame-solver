namespace Sopromat.Core.Shafts;

/// <summary>Типоразмер подшипника: обозначение, d, D, B (мм), C, C0 (Н).</summary>
public sealed record BearingSize(string Designation, BearingKind Kind, double D, double OuterD, double B, double C, double C0, double E = 0, double Y = 0);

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
        // ГОСТ 23360: интервалы «св. a до b» — верхняя граница входит в ряд (⌀30 → 8×7, ⌀50 → 14×9).
        <= 8 => (2, 2, 1.2), <= 10 => (3, 3, 1.8), <= 12 => (4, 4, 2.5), <= 17 => (5, 5, 3), <= 22 => (6, 6, 3.5),
        <= 30 => (8, 7, 4), <= 38 => (10, 8, 5), <= 44 => (12, 8, 5), <= 50 => (14, 9, 5.5), <= 58 => (16, 10, 6),
        <= 65 => (18, 11, 7), <= 75 => (20, 12, 7.5), <= 85 => (22, 14, 9), <= 95 => (25, 14, 9), <= 110 => (28, 16, 10),
        <= 130 => (32, 18, 11), <= 150 => (36, 20, 12), <= 170 => (40, 22, 13), <= 200 => (45, 25, 15),
        <= 230 => (50, 28, 17), <= 260 => (56, 32, 20), <= 290 => (63, 32, 20), <= 330 => (70, 36, 22),
        <= 380 => (80, 40, 25), <= 440 => (90, 45, 28), _ => (100, 50, 31),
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
        // Шариковые радиально-упорные, α = 12° (ГОСТ 831), лёгкая серия.
        A12("36204", 20, 47, 14, 15.7, 8.31), A12("36205", 25, 52, 15, 16.7, 9.1), A12("36206", 30, 62, 16, 22.0, 12.0),
        A12("36207", 35, 72, 17, 30.8, 17.8), A12("36208", 40, 80, 18, 38.9, 23.2), A12("36209", 45, 85, 19, 41.2, 25.1),
        A12("36210", 50, 90, 20, 43.2, 27.0), A12("36211", 55, 100, 21, 58.4, 34.2), A12("36212", 60, 110, 22, 61.5, 39.3),
        // Шариковые радиально-упорные, α = 26°, лёгкая серия.
        A26("46204", 20, 47, 14, 15.7, 8.3), A26("46205", 25, 52, 15, 15.7, 8.34), A26("46206", 30, 62, 16, 21.9, 12.0),
        A26("46207", 35, 72, 17, 29.0, 16.4), A26("46208", 40, 80, 18, 36.8, 21.3), A26("46209", 45, 85, 19, 38.7, 23.1),
        A26("46210", 50, 90, 20, 40.6, 24.9), A26("46211", 55, 100, 21, 50.3, 31.5), A26("46212", 60, 110, 22, 60.8, 38.8),
        // Роликовые конические однорядные (ГОСТ 27365), лёгкая серия: e и Y — по каталогу.
        T("7204", 20, 47, 15.25, 26.0, 16.6, 0.36, 1.67), T("7205", 25, 52, 16.25, 29.2, 21.0, 0.36, 1.67),
        T("7206", 30, 62, 17.25, 38.0, 25.5, 0.36, 1.64), T("7207", 35, 72, 18.25, 48.4, 32.5, 0.37, 1.62),
        T("7208", 40, 80, 19.75, 58.3, 40.0, 0.38, 1.56), T("7209", 45, 85, 20.75, 62.7, 50.0, 0.41, 1.45),
        T("7210", 50, 90, 21.75, 70.4, 55.0, 0.37, 1.60), T("7211", 55, 100, 22.75, 84.2, 61.0, 0.41, 1.46),
        T("7212", 60, 110, 23.75, 91.3, 75.0, 0.35, 1.71),
    };

    private static BearingSize A12(string n, double d, double o, double b, double c, double c0) => new(n, BearingKind.AngularBall12, d, o, b, c * 1e3, c0 * 1e3);
    private static BearingSize A26(string n, double d, double o, double b, double c, double c0) => new(n, BearingKind.AngularBall26, d, o, b, c * 1e3, c0 * 1e3);
    private static BearingSize T(string n, double d, double o, double b, double c, double c0, double e, double y) =>
        new(n, BearingKind.TaperedRoller, d, o, b, c * 1e3, c0 * 1e3, e, y);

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

    // Шариковый радиально-упорный α = 12°: e и Y по Fa/C0 (X = 0.45 при Fa/Fr > e).
    private static readonly double[] A12FaC0 = { 0.014, 0.029, 0.057, 0.086, 0.11, 0.17, 0.29, 0.43, 0.57 };
    private static readonly double[] A12E = { 0.30, 0.34, 0.37, 0.41, 0.45, 0.48, 0.52, 0.54, 0.54 };
    private static readonly double[] A12Y = { 1.81, 1.62, 1.46, 1.34, 1.22, 1.13, 1.04, 1.01, 1.00 };

    private static (double e, double y) Table(double[] x, double[] e, double[] y, double v)
    {
        v = Math.Clamp(v, x[0], x[^1]);
        int i = 0;
        while (i < x.Length - 2 && v > x[i + 1]) i++;
        double t = (v - x[i]) / (x[i + 1] - x[i]);
        return (e[i] + t * (e[i + 1] - e[i]), y[i] + t * (y[i + 1] - y[i]));
    }

    /// <summary>
    /// Коэффициенты подшипника: параметр e, X и Y при Fa/Fr > e, показатель степени ресурса p
    /// и осевая составляющая S = k·e·Fr (k = 1 для шариковых, 0.83 для конических).
    /// </summary>
    public static (double e, double x, double y, double p, double sFactor) Factors(ShaftBearing b, double fa)
    {
        switch (b.Kind)
        {
            case BearingKind.AngularBall12:
            {
                var (e, y) = Table(A12FaC0, A12E, A12Y, b.C0 > 0 ? fa / b.C0 : A12FaC0[0]);
                return (e, 0.45, y, 3, 1);
            }
            case BearingKind.AngularBall26: return (0.68, 0.41, 0.87, 3, 1);
            case BearingKind.TaperedRoller:
            {
                double e = b.E > 0 ? b.E : 0.37, y = b.Y > 0 ? b.Y : 1.6;
                return (e, 0.4, y, 10.0 / 3, 0.83);
            }
            case BearingKind.CylindricalRoller: return (double.PositiveInfinity, 1, 0, 10.0 / 3, 0);
            default:
            {
                var (e, y) = BallFactors(fa, b.C0);
                return (e, 0.56, y, 3, 0);
            }
        }
    }

    /// <summary>Допускаемый угол поворота вала в подшипнике, рад.</summary>
    public static double AllowableSlope(BearingKind kind) => kind switch
    {
        BearingKind.BallRadial => 0.005,
        BearingKind.AngularBall12 or BearingKind.AngularBall26 => 0.0017,
        BearingKind.TaperedRoller => 0.0016,
        _ => 0.0025,
    };

    public static string KindName(BearingKind k) => k switch
    {
        BearingKind.BallRadial => "шариковый радиальный",
        BearingKind.CylindricalRoller => "роликовый цилиндрический",
        BearingKind.AngularBall12 => "шариковый радиально-упорный 12°",
        BearingKind.AngularBall26 => "шариковый радиально-упорный 26°",
        _ => "роликовый конический",
    };

    /// <summary>Шероховатость Ra, мкм, для вида обработки.</summary>
    public static double Ra(SurfaceFinish f) => f switch
    {
        SurfaceFinish.Polished => 0.4, SurfaceFinish.Ground => 0.8, SurfaceFinish.FineTurned => 1.6, SurfaceFinish.Turned => 3.2, _ => 6.3,
    };
}
