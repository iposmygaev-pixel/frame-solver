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

    /// <summary>
    /// Каталог подшипников: шариковые радиальные 100, 200, 300, 400; радиально-упорные 36200, 46200; конические 7200;
    /// конические 7300; роликовые цилиндрические NU200, NU300; игольчатые NA4900; сферические роликовые 22200.
    /// </summary>
    public static IReadOnlyList<BearingSize> Bearings { get; } = new[]
    {
        B("204", 20, 47, 14, 12.7, 6.2), B("205", 25, 52, 15, 14.0, 6.95), B("206", 30, 62, 16, 19.5, 10.0),
        B("207", 35, 72, 17, 25.5, 13.7), B("208", 40, 80, 18, 32.0, 17.8), B("209", 45, 85, 19, 33.2, 18.6),
        B("210", 50, 90, 20, 35.1, 19.8), B("211", 55, 100, 21, 43.6, 25.0), B("212", 60, 110, 22, 52.0, 31.0),
        B("213", 65, 120, 23, 56.0, 34.0), B("214", 70, 125, 24, 61.8, 37.5), B("215", 75, 130, 25, 66.3, 41.0),
        B("216", 80, 140, 26, 70.2, 45.0), B("217", 85, 150, 28, 83.2, 53.0), B("218", 90, 160, 30, 95.6, 62.0),
        B("219", 95, 170, 32, 108.0, 70.0), B("220", 100, 180, 34, 124.0, 79.0),
        B("304", 20, 52, 15, 15.9, 7.8), B("305", 25, 62, 17, 22.5, 11.4), B("306", 30, 72, 19, 28.1, 14.6),
        B("307", 35, 80, 21, 33.2, 18.0), B("308", 40, 90, 23, 41.0, 22.4), B("309", 45, 100, 25, 52.7, 30.0),
        B("310", 50, 110, 27, 65.8, 36.0), B("311", 55, 120, 29, 71.5, 41.5), B("312", 60, 130, 31, 81.9, 48.0),
        B("313", 65, 140, 33, 92.3, 56.0), B("314", 70, 150, 35, 104.0, 63.0),
        B("315", 75, 160, 37, 112.0, 72.5), B("316", 80, 170, 39, 124.0, 80.0), B("317", 85, 180, 41, 133.0, 90.0),
        B("318", 90, 190, 43, 143.0, 99.0), B("319", 95, 200, 45, 153.0, 110.0), B("320", 100, 215, 47, 174.0, 132.0),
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
        T("7212", 60, 110, 23.75, 91.3, 75.0, 0.35, 1.71), T("7213", 65, 120, 24.75, 108.0, 84.0, 0.37, 1.62),
        T("7214", 70, 125, 26.25, 119.0, 89.0, 0.37, 1.62), T("7215", 75, 130, 27.25, 130.0, 100.0, 0.39, 1.55),
        T("7216", 80, 140, 28.25, 142.0, 114.0, 0.42, 1.43), T("7217", 85, 150, 30.5, 157.0, 130.0, 0.42, 1.43),
        T("7218", 90, 160, 32.5, 179.0, 150.0, 0.38, 1.56), T("7219", 95, 170, 34.5, 198.0, 165.0, 0.42, 1.43),
        T("7220", 100, 180, 37, 229.0, 200.0, 0.42, 1.43),
        // Роликовые конические средней серии 7300.
        T("7304", 20, 52, 16.25, 31.9, 20.0, 0.30, 2.0), T("7305", 25, 62, 18.25, 41.8, 28.0, 0.36, 1.67),
        T("7306", 30, 72, 20.75, 52.8, 39.0, 0.34, 1.78), T("7307", 35, 80, 22.75, 68.2, 50.0, 0.32, 1.88),
        T("7308", 40, 90, 25.25, 80.9, 56.0, 0.28, 2.16), T("7309", 45, 100, 27.25, 101.0, 72.1, 0.29, 2.09),
        T("7310", 50, 110, 29.25, 117.0, 90.8, 0.31, 1.94), T("7311", 55, 120, 31.5, 134.0, 111.0, 0.33, 1.80),
        T("7312", 60, 130, 33.5, 157.0, 125.0, 0.30, 1.97), T("7313", 65, 140, 36, 168.0, 135.0, 0.30, 1.97),
        T("7314", 70, 150, 38, 194.0, 155.0, 0.31, 1.94), T("7315", 75, 160, 40, 212.0, 185.0, 0.33, 1.83),
        T("7316", 80, 170, 42.5, 239.0, 200.0, 0.35, 1.71),
        // Шариковые радиальные: особо лёгкая серия 100 и тяжёлая 400 (ГОСТ 8338).
        B("104", 20, 42, 12, 9.36, 4.5), B("105", 25, 47, 12, 11.2, 5.6), B("106", 30, 55, 13, 13.3, 6.8), B("107", 35, 62, 14, 15.9, 8.5),
        B("108", 40, 68, 15, 16.8, 9.3), B("109", 45, 75, 16, 21.2, 12.2), B("110", 50, 80, 16, 21.6, 13.2), B("111", 55, 90, 18, 28.1, 17.0),
        B("112", 60, 95, 18, 29.6, 18.3), B("113", 65, 100, 18, 30.7, 19.6), B("114", 70, 110, 20, 37.7, 24.5), B("115", 75, 115, 20, 39.7, 26.0),
        B("116", 80, 125, 22, 47.7, 31.5),
        B("405", 25, 80, 21, 36.4, 20.4), B("406", 30, 90, 23, 47.0, 26.7), B("407", 35, 100, 25, 55.3, 31.0), B("408", 40, 110, 27, 63.7, 36.5),
        B("409", 45, 120, 29, 76.1, 45.5), B("410", 50, 130, 31, 87.1, 52.0), B("411", 55, 140, 33, 100.0, 63.0), B("412", 60, 150, 35, 108.0, 70.0),
        B("413", 65, 160, 37, 119.0, 78.1),
        // Роликовые радиальные с короткими цилиндрическими роликами, бортики на наружном кольце (NU, ГОСТ 8328: 32200, 32300).
        R("NU204", 20, 47, 14, 25.1, 22.0), R("NU205", 25, 52, 15, 28.6, 27.0), R("NU206", 30, 62, 16, 38.0, 36.0), R("NU207", 35, 72, 17, 48.4, 48.0),
        R("NU208", 40, 80, 18, 53.9, 53.0), R("NU209", 45, 85, 19, 60.5, 64.0), R("NU210", 50, 90, 20, 64.4, 69.5), R("NU211", 55, 100, 21, 84.2, 95.0),
        R("NU212", 60, 110, 22, 93.5, 102.0), R("NU213", 65, 120, 23, 106.0, 118.0), R("NU214", 70, 125, 24, 119.0, 137.0),
        R("NU215", 75, 130, 25, 130.0, 156.0), R("NU216", 80, 140, 26, 138.0, 166.0),
        R("NU304", 20, 52, 15, 35.5, 26.0), R("NU305", 25, 62, 17, 46.5, 36.5), R("NU306", 30, 72, 19, 58.5, 48.0), R("NU307", 35, 80, 21, 75.0, 63.0),
        R("NU308", 40, 90, 23, 93.0, 78.0), R("NU309", 45, 100, 25, 112.0, 100.0), R("NU310", 50, 110, 27, 127.0, 112.0),
        R("NU311", 55, 120, 29, 156.0, 143.0), R("NU312", 60, 130, 31, 165.0, 150.0), R("NU313", 65, 140, 33, 194.0, 180.0), R("NU314", 70, 150, 35, 216.0, 200.0),
        // Игольчатые с внутренним кольцом (NA4900, ГОСТ 4657: 4074100).
        N("NA4904", 20, 37, 17, 21.0, 25.0), N("NA4905", 25, 42, 17, 24.2, 32.0), N("NA4906", 30, 47, 17, 25.1, 34.5), N("NA4907", 35, 55, 20, 31.9, 48.0),
        N("NA4908", 40, 62, 22, 42.9, 64.0), N("NA4909", 45, 68, 22, 44.6, 69.5), N("NA4910", 50, 72, 22, 46.8, 75.0), N("NA4911", 55, 80, 25, 57.2, 90.0),
        N("NA4912", 60, 85, 25, 59.4, 96.5),
        // Роликовые сферические двухрядные (22200, ГОСТ 5721: 3500): e — по каталогу, Y1 = 0.675/e, Y2 = 1.005/e.
        S("22205", 25, 52, 18, 49.0, 44.0, 0.35), S("22206", 30, 62, 20, 64.0, 60.0, 0.31), S("22207", 35, 72, 23, 86.5, 85.0, 0.31),
        S("22208", 40, 80, 23, 96.5, 90.0, 0.28), S("22209", 45, 85, 23, 102.0, 98.0, 0.26), S("22210", 50, 90, 23, 104.0, 108.0, 0.24),
        S("22211", 55, 100, 25, 125.0, 127.0, 0.24), S("22212", 60, 110, 28, 156.0, 166.0, 0.24), S("22213", 65, 120, 31, 193.0, 216.0, 0.25),
        S("22214", 70, 125, 31, 208.0, 228.0, 0.23),
    };

    private static BearingSize R(string n, double d, double o, double b, double c, double c0) => new(n, BearingKind.CylindricalRoller, d, o, b, c * 1e3, c0 * 1e3);
    private static BearingSize N(string n, double d, double o, double b, double c, double c0) => new(n, BearingKind.NeedleRoller, d, o, b, c * 1e3, c0 * 1e3);
    private static BearingSize S(string n, double d, double o, double b, double c, double c0, double e) => new(n, BearingKind.SphericalRoller, d, o, b, c * 1e3, c0 * 1e3, e);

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
            case BearingKind.CylindricalRoller or BearingKind.NeedleRoller: return (double.PositiveInfinity, 1, 0, 10.0 / 3, 0);
            case BearingKind.SphericalRoller:
            {
                double e = b.E > 0 ? b.E : 0.3;
                return (e, 0.67, 1.005 / e, 10.0 / 3, 0);
            }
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
        BearingKind.NeedleRoller => 0.001,
        BearingKind.SphericalRoller => 0.035,
        _ => 0.0025,
    };

    /// <summary>
    /// Условное допускаемое давление на шлицах по износу σусл при базе 10⁸ циклов, Па — по твёрдости рабочих поверхностей
    /// (ГОСТ 21425, упрощённо: HRC 30 — 80 МПа … HRC 60 — 180 МПа, линейно).
    /// </summary>
    public static double SplineWearPressure(double hrc) => (80 + (Math.Clamp(hrc, 20, 65) - 30) * 100.0 / 30) * 1e6;

    /// <summary>Коэффициент надёжности a1 по ГОСТ 18855 (ISO 281): 90 % — 1, 95 — 0.64, 96 — 0.55, 97 — 0.47, 98 — 0.37, 99 — 0.25.</summary>
    public static double A1(double reliability)
    {
        double[] r = { 90, 95, 96, 97, 98, 99 }, a = { 1, 0.64, 0.55, 0.47, 0.37, 0.25 };
        reliability = Math.Clamp(reliability, 90, 99);
        int k = 0;
        while (k < r.Length - 2 && reliability > r[k + 1]) k++;
        return a[k] + (reliability - r[k]) / (r[k + 1] - r[k]) * (a[k + 1] - a[k]);
    }

    /// <summary>Коэффициент a23 (материал и условия смазки) по типу подшипника.</summary>
    public static double A23(BearingKind kind, BearingConditions c)
    {
        bool ball = kind is BearingKind.BallRadial or BearingKind.AngularBall12 or BearingKind.AngularBall26;
        return c switch
        {
            BearingConditions.Normal => ball ? 0.75 : kind == BearingKind.SphericalRoller ? 0.5 : 0.65,
            BearingConditions.Good => ball ? 1.0 : 0.9,
            BearingConditions.Poor => ball ? 0.4 : 0.3,
            _ => 1,
        };
    }

    /// <summary>Коэффициенты статической эквивалентной нагрузки X0, Y0 (ГОСТ 18854): P0 = max(Fr, X0·Fr + Y0·Fa).</summary>
    public static (double x0, double y0) StaticFactors(ShaftBearing b) => b.Kind switch
    {
        BearingKind.BallRadial => (0.6, 0.5),
        BearingKind.AngularBall12 => (0.5, 0.47),
        BearingKind.AngularBall26 => (0.5, 0.37),
        BearingKind.TaperedRoller => (0.5, 0.22 * 1.5 / (b.E > 0 ? b.E : 0.37)),
        BearingKind.SphericalRoller => (1, 0.44 * 1.5 / (b.E > 0 ? b.E : 0.3)),
        _ => (1, 0),
    };

    /// <summary>
    /// Посадка вращающегося вместе с валом внутреннего кольца (циркуляционное нагружение) по интенсивности P/C
    /// и неподвижного наружного (местное нагружение) — ГОСТ 3325: лёгкий режим P ≤ 0.07·C — js6/k6,
    /// нормальный до 0.15·C — k6/m6, тяжёлый — m6/n6; корпус H7, при тяжёлом режиме Js7.
    /// </summary>
    public static (string shaft, string housing) RingFits(double p, double c, double dmm)
    {
        if (!(c > 0)) return ("k6", "H7");
        double r = p / c;
        string shaft = r <= 0.07 ? (dmm <= 40 ? "js6" : "k6") : r <= 0.15 ? (dmm <= 100 ? "k6" : "m6") : (dmm <= 65 ? "m6" : "n6");
        return (shaft, r > 0.15 ? "Js7" : "H7");   // наружное кольцо нагружено местно: тяжёлый режим, удары — Js7
    }

    /// <summary>Сферический роликовый при Fa/Fr ≤ e: X = 1, Y1 = 0.675/e (e = 1.5·tg α).</summary>
    public static double SphericalY1(double e) => 0.675 / e;

    /// <summary>Осевую силу подшипник не воспринимает (цилиндрический с бортами на одном кольце, игольчатый).</summary>
    public static bool NoAxial(BearingKind k) => k is BearingKind.CylindricalRoller or BearingKind.NeedleRoller;

    /// <summary>
    /// Радиальная жёсткость подшипника (секущая) при нагрузке Fr, Н/м — по формулам Пальмгрена:
    /// шариковые δr = 0.002/cos α·(Q²/Dw)^(1/3), Q = 5·Fr/(z·cos α); роликовые δr = 0.0006/cos α·Q^0.9/l^0.8,
    /// Q = 4.6·Fr/(z·cos α) (δ в мм, Q в Н, размеры в мм). Размеры тел качения и их число оцениваются по d, D, B
    /// подшипника (из каталога по обозначению, иначе — по диаметру вала: D ≈ 1.8·d, B ≈ 0.4·d).
    /// Заданная жёсткость <see cref="ShaftBearing.Stiffness"/> имеет приоритет.
    /// </summary>
    public static double RadialStiffness(ShaftBearing b, double fr, double shaftDiameter)
    {
        if (b.Stiffness > 0) return b.Stiffness;
        var size = Bearings.FirstOrDefault(x => x.Designation == b.Designation);
        double d = size?.D ?? shaftDiameter * 1e3, outer = size?.OuterD ?? 1.8 * d, width = size?.B ?? 0.4 * d;
        double dm = (d + outer) / 2;
        double alpha = b.Kind switch
        {
            BearingKind.AngularBall12 => 12, BearingKind.AngularBall26 => 26,
            BearingKind.TaperedRoller => Math.Atan((b.E > 0 ? b.E : 0.37) / 1.5) * 180 / Math.PI,
            BearingKind.SphericalRoller => Math.Atan((b.E > 0 ? b.E : 0.3) / 1.5) * 180 / Math.PI,
            _ => 0,
        } * Math.PI / 180;
        double cos = Math.Cos(alpha);
        fr = Math.Max(fr, 50);   // без нагрузки — жёсткость при малой нагрузке, а не ноль
        bool ball = b.Kind is BearingKind.BallRadial or BearingKind.AngularBall12 or BearingKind.AngularBall26;
        double deltaMm;
        if (ball)
        {
            double dw = 0.3 * (outer - d);
            int z = Math.Max(6, (int)(Math.PI * dm / (1.3 * dw)));
            double q = 5 * fr / (z * cos);
            deltaMm = 0.002 / cos * Math.Cbrt(q * q / dw);
        }
        else
        {
            double dw = (b.Kind == BearingKind.NeedleRoller ? 0.18 : 0.25) * (outer - d);
            int z = Math.Max(8, (int)(Math.PI * dm / (1.3 * dw)));
            int rows = b.Kind == BearingKind.SphericalRoller ? 2 : 1;
            double l = (b.Kind == BearingKind.NeedleRoller ? 0.85 : 0.6) * width / rows;
            double q = 4.6 * fr / (z * rows * cos);
            deltaMm = 0.0006 / cos * Math.Pow(q, 0.9) / Math.Pow(l, 0.8);
        }
        return fr / (deltaMm * 1e-3);
    }

    public static string KindName(BearingKind k) => k switch
    {
        BearingKind.BallRadial => "шариковый радиальный",
        BearingKind.CylindricalRoller => "роликовый цилиндрический",
        BearingKind.AngularBall12 => "шариковый радиально-упорный 12°",
        BearingKind.AngularBall26 => "шариковый радиально-упорный 26°",
        BearingKind.NeedleRoller => "роликовый игольчатый",
        BearingKind.SphericalRoller => "роликовый сферический",
        _ => "роликовый конический",
    };

    /// <summary>Шероховатость Ra, мкм, для вида обработки.</summary>
    public static double Ra(SurfaceFinish f) => f switch
    {
        SurfaceFinish.Polished => 0.4, SurfaceFinish.Ground => 0.8, SurfaceFinish.FineTurned => 1.6, SurfaceFinish.Turned => 3.2, _ => 6.3,
    };
}
