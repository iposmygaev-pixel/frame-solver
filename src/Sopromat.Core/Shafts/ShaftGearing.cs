namespace Sopromat.Core.Shafts;

/// <summary>Силы от детали передачи на вал: окружная, радиальная, осевая (Н) и момент от осевой силы (Н·м).</summary>
public readonly record struct DriveForces(double Ft, double Fr, double Fa, double Moment);

/// <summary>
/// Силы в передачах (П. Ф. Дунаев, О. П. Леликов; ГОСТ 16162 — консольные нагрузки).
/// T — крутящий момент на рассчитываемом валу, Н·м; диаметры — м; углы — градусы.
/// </summary>
public static class ShaftGearing
{
    private static double Rad(double deg) => deg * Math.PI / 180;

    /// <summary>Цилиндрическое колесо (косозубое при β ≠ 0): Ft = 2T/d, Fr = Ft·tg α / cos β, Fa = Ft·tg β.</summary>
    public static DriveForces Spur(double t, double d, double betaDeg = 0, double alphaDeg = 20)
    {
        double ft = 2 * t / d, fa = ft * Math.Tan(Rad(betaDeg));
        return new(ft, ft * Math.Tan(Rad(alphaDeg)) / Math.Cos(Rad(betaDeg)), fa, fa * d / 2);
    }

    /// <summary>Коническое колесо с прямыми зубьями: dm — средний делительный диаметр, δ — угол делительного конуса.</summary>
    public static DriveForces Bevel(double t, double dm, double deltaDeg, double alphaDeg = 20)
    {
        double ft = 2 * t / dm, k = ft * Math.Tan(Rad(alphaDeg));
        double fa = k * Math.Sin(Rad(deltaDeg));
        return new(ft, k * Math.Cos(Rad(deltaDeg)), fa, fa * dm / 2);
    }

    /// <summary>
    /// Червячная передача. На валу червяка (worm = true): Ft1 = 2T/d1, Fa1 = Ft2 = 2T·u·η/d2.
    /// На валу колеса: Ft2 = 2T/d2, Fa2 = Ft1 = 2T/(u·η·d1). Радиальная — Fr = Ft2·tg α.
    /// </summary>
    public static DriveForces Worm(double t, bool worm, double d1, double d2, double u, double eta, double alphaDeg = 20)
    {
        double tanA = Math.Tan(Rad(alphaDeg));
        if (worm)
        {
            double ft1 = 2 * t / d1, ft2 = 2 * t * u * eta / d2;
            return new(ft1, ft2 * tanA, ft2, ft2 * d1 / 2);
        }
        double f2 = 2 * t / d2, f1 = 2 * t / (u * eta * d1);
        return new(f2, f2 * tanA, f1, f1 * d2 / 2);
    }

    /// <summary>Шкив ремённой передачи: сила на вал ≈ k·Ft (клиновые ремни k ≈ 2.5, плоские — 2…3, зубчатые — 1.1…1.3).</summary>
    public static double Belt(double t, double d, double k = 2.5) => k * 2 * t / d;

    /// <summary>Звёздочка цепной передачи: Fв = kв·Ft (kв = 1.15 — горизонтальная, 1.05 — вертикальная передача).</summary>
    public static double Chain(double t, double d, double kv = 1.15) => kv * 2 * t / d;

    /// <summary>Полумуфта: консольная сила от несоосности по ГОСТ 16162 — 125·√T на тихоходном валу, 50·√T на быстроходном.</summary>
    public static double Coupling(double t, bool lowSpeed) => (lowSpeed ? 125 : 50) * Math.Sqrt(Math.Abs(t));

    /// <summary>Сила F под углом θ к вертикали вниз (против часовой — к горизонтальной плоскости): Fв = −F·cos θ, Fг = F·sin θ.</summary>
    public static (double fv, double fh) Direction(double f, double thetaDeg) => (-f * Math.Cos(Rad(thetaDeg)), f * Math.Sin(Rad(thetaDeg)));
}

/// <summary>Посадка с натягом по ГОСТ 25347 (ISO 286): обозначение, наименьший и наибольший натяг, м.</summary>
public sealed record InterferenceFit(string Name, double Min, double Max);

/// <summary>
/// Допуски и основные отклонения ГОСТ 25347 для посадок с натягом в системе отверстия, диаметры 10…180 мм:
/// H7/p6, H7/r6, H7/s6, H7/s7, H7/t6, H7/u7, H8/u8. Натяг: Nmin = ei − ES, Nmax = es − EI.
/// </summary>
public static class FitTables
{
    // Границы интервалов размеров, мм (верхние, включительно).
    private static readonly double[] Upper = { 18, 24, 30, 40, 50, 65, 80, 100, 120, 140, 160, 180 };
    private static readonly double[] IT6 = { 11, 13, 13, 16, 16, 19, 19, 22, 22, 25, 25, 25 };
    private static readonly double[] IT7 = { 18, 21, 21, 25, 25, 30, 30, 35, 35, 40, 40, 40 };
    private static readonly double[] IT8 = { 27, 33, 33, 39, 39, 46, 46, 54, 54, 63, 63, 63 };
    // Нижние отклонения валов ei, мкм (0 — нет в стандарте для этого интервала).
    private static readonly double[] P = { 18, 22, 22, 26, 26, 32, 32, 37, 37, 43, 43, 43 };
    private static readonly double[] R = { 23, 28, 28, 34, 34, 41, 43, 51, 54, 63, 65, 68 };
    private static readonly double[] S = { 28, 35, 35, 43, 43, 53, 59, 71, 79, 92, 100, 108 };
    private static readonly double[] T = { 0, 0, 41, 48, 54, 66, 75, 91, 104, 122, 134, 146 };
    private static readonly double[] U = { 33, 41, 48, 60, 70, 87, 102, 124, 144, 170, 190, 210 };

    /// <summary>Посадки для диаметра d (м) в порядке возрастания натяга; пусто — вне 10…180 мм.</summary>
    public static IReadOnlyList<InterferenceFit> For(double d)
    {
        double dmm = d * 1e3;
        if (dmm < 10 || dmm > 180) return Array.Empty<InterferenceFit>();
        int i = Array.FindIndex(Upper, u => dmm <= u + 1e-9);
        var list = new List<InterferenceFit>();
        void Add(string name, double holeIt, double ei, double shaftIt)
        {
            if (ei <= 0) return;
            list.Add(new InterferenceFit(name, (ei - holeIt) * 1e-6, (ei + shaftIt) * 1e-6));
        }
        Add("H7/p6", IT7[i], P[i], IT6[i]);
        Add("H7/r6", IT7[i], R[i], IT6[i]);
        Add("H7/s6", IT7[i], S[i], IT6[i]);
        Add("H7/s7", IT7[i], S[i], IT7[i]);
        Add("H7/t6", IT7[i], T[i], IT6[i]);
        Add("H7/u7", IT7[i], U[i], IT7[i]);
        Add("H8/u8", IT8[i], U[i], IT8[i]);
        return list.Where(f => f.Min > 0).OrderBy(f => f.Min).ToList();
    }

    /// <summary>Наименьшая посадка: Nmin ≥ требуемого, Nmax ≤ допустимого (null — подходящей нет).</summary>
    public static InterferenceFit? Select(double d, double required, double allowedMax) =>
        For(d).FirstOrDefault(f => f.Min >= required && f.Max <= allowedMax);
}
