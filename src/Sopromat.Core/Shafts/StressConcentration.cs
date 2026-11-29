namespace Sopromat.Core.Shafts;

/// <summary>
/// Коэффициенты концентрации напряжений и прочие коэффициенты расчёта вала на выносливость.
/// σв — временное сопротивление, Па; размеры — м.
/// <list type="bullet">
/// <item>Галтель: теоретический коэффициент ασ, ατ по аппроксимациям Петерсона (ступенчатый круглый вал),
/// эффективный K = 1 + q·(α − 1), чувствительность к надрезу q по Нейберу — Петерсону.</item>
/// <item>Шпоночный паз, шлицы: эффективные Kσ, Kτ по справочным таблицам (П. Ф. Дунаев, О. П. Леликов),
/// линейная интерполяция по σв.</item>
/// <item>Посадка с натягом: Kσ/Kdσ = (0.38 + 1.48·lg d)·(0.305 + 0.0014·σв), Kτ/Kdτ = 0.6·Kσ/Kdσ + 0.4.</item>
/// <item>Канавка под стопорное кольцо: Kσ = 5.0, Kτ = 3.0 (оценка сверху по Шигли).</item>
/// <item>Масштабный фактор и шероховатость — по ГОСТ 25.504-82.</item>
/// </list>
/// </summary>
public static class StressConcentration
{
    private const double MPa = 1e6;

    // ---- Галтель (переход между ступенями) ----

    /// <summary>Наименьший учитываемый радиус: «острый» угол после резца — 0.1 мм.</summary>
    public const double SharpRadius = 1e-4;

    /// <summary>Теоретический коэффициент концентрации при изгибе для галтели: D, d — диаметры ступеней, r — радиус.</summary>
    public static double FilletBending(double bigD, double d, double r)
    {
        double t = (bigD - d) / 2;
        if (t <= 0) return 1;
        double tr = Math.Clamp(t / Math.Max(r, SharpRadius), 0.1, 20), s = Math.Sqrt(tr);
        double c1, c2, c3, c4;
        if (tr <= 2)
        {
            c1 = 0.947 + 1.206 * s - 0.131 * tr; c2 = 0.022 - 3.405 * s + 0.915 * tr;
            c3 = 0.869 + 1.777 * s - 0.555 * tr; c4 = -0.810 + 0.422 * s - 0.260 * tr;
        }
        else
        {
            c1 = 1.232 + 0.832 * s - 0.008 * tr; c2 = -3.813 + 0.968 * s - 0.260 * tr;
            c3 = 7.423 - 4.868 * s + 0.869 * tr; c4 = -3.839 + 3.070 * s - 0.600 * tr;
        }
        return Math.Max(1, Poly(c1, c2, c3, c4, 2 * t / bigD));
    }

    /// <summary>Теоретический коэффициент концентрации при кручении для галтели.</summary>
    public static double FilletTorsion(double bigD, double d, double r)
    {
        double t = (bigD - d) / 2;
        if (t <= 0) return 1;
        double tr = Math.Clamp(t / Math.Max(r, SharpRadius), 0.25, 4), s = Math.Sqrt(tr);
        double c1 = 0.905 + 0.783 * s - 0.075 * tr, c2 = -0.437 - 1.969 * s + 0.553 * tr;
        double c3 = 1.557 + 1.073 * s - 0.578 * tr, c4 = -1.061 + 0.171 * s + 0.086 * tr;
        return Math.Max(1, Poly(c1, c2, c3, c4, 2 * t / bigD));
    }

    private static double Poly(double c1, double c2, double c3, double c4, double u) => c1 + u * (c2 + u * (c3 + u * c4));

    /// <summary>Чувствительность к концентрации q = 1 / (1 + a/r), a — постоянная материала по Петерсону.</summary>
    public static double Sensitivity(double r, double ultimate, bool torsion)
    {
        double sb = Math.Clamp(ultimate / MPa, 300, 1800);
        double a = 0.0254e-3 * Math.Pow(2070 / sb, 1.8) * (torsion ? 0.6 : 1);
        return 1 / (1 + a / Math.Max(r, SharpRadius));
    }

    /// <summary>Эффективный коэффициент по теоретическому: K = 1 + q·(α − 1).</summary>
    public static double Effective(double alpha, double r, double ultimate, bool torsion) =>
        1 + Sensitivity(r, ultimate, torsion) * (alpha - 1);

    // ---- Соединения: справочные таблицы, интерполяция по σв ----

    private static readonly double[] Sb = { 500, 700, 900, 1200 };
    private static readonly double[] KeyEndMillSigma = { 1.8, 2.0, 2.2, 2.65 };
    private static readonly double[] KeyDiskMillSigma = { 1.5, 1.55, 1.7, 1.9 };
    private static readonly double[] KeyTau = { 1.4, 1.7, 2.05, 2.4 };
    private static readonly double[] SplineSigma = { 1.45, 1.6, 1.7, 1.75 };
    private static readonly double[] StraightSplineTau = { 2.25, 2.45, 2.65, 2.8 };
    private static readonly double[] InvoluteSplineTau = { 1.43, 1.49, 1.55, 1.6 };

    private static double Interp(double[] y, double ultimate)
    {
        double s = Math.Clamp(ultimate / MPa, Sb[0], Sb[^1]);
        int i = 0;
        while (i < Sb.Length - 2 && s > Sb[i + 1]) i++;
        return y[i] + (y[i + 1] - y[i]) * (s - Sb[i]) / (Sb[i + 1] - Sb[i]);
    }

    /// <summary>Эффективные Kσ, Kτ шпоночного паза.</summary>
    public static (double sigma, double tau) Keyway(KeywayCutter cutter, double ultimate) =>
        (Interp(cutter == KeywayCutter.EndMill ? KeyEndMillSigma : KeyDiskMillSigma, ultimate), Interp(KeyTau, ultimate));

    /// <summary>Эффективные Kσ, Kτ шлицевого участка.</summary>
    public static (double sigma, double tau) Spline(bool involute, double ultimate) =>
        (Interp(SplineSigma, ultimate), Interp(involute ? InvoluteSplineTau : StraightSplineTau, ultimate));

    /// <summary>Посадка с натягом: отношения Kσ/Kdσ и Kτ/Kdτ (масштабный фактор уже учтён).</summary>
    public static (double sigma, double tau) PressFitRatio(double d, double ultimate)
    {
        double ks = (0.38 + 1.48 * Math.Log10(Math.Max(d * 1e3, 10))) * (0.305 + 0.0014 * Math.Clamp(ultimate / MPa, 400, 1200));
        return (ks, 0.6 * ks + 0.4);
    }

    /// <summary>Канавка под стопорное кольцо (острое дно): Kσ, Kτ.</summary>
    public static (double sigma, double tau) RingGroove => (5.0, 3.0);

    // ---- Масштабный фактор, шероховатость (ГОСТ 25.504-82) ----

    /// <summary>Коэффициент влияния абсолютных размеров Kd (≤ 1) для диаметра d.</summary>
    public static double SizeFactor(double d, double ultimate)
    {
        double nu = Math.Max(0.04, 0.19 - 1.25e-4 * (ultimate / MPa));
        double dmm = Math.Max(d * 1e3, 7.5);
        return 0.5 * (1 + Math.Pow(dmm / 7.5, -2 * nu));
    }

    /// <summary>Высота неровностей Rz, мкм (Rz ≈ 4·Ra).</summary>
    public static double Rz(SurfaceFinish f) => f switch
    {
        SurfaceFinish.Polished => 1.6,
        SurfaceFinish.Ground => 3.2,
        SurfaceFinish.FineTurned => 6.3,
        SurfaceFinish.Turned => 12.5,
        _ => 25,
    };

    /// <summary>Коэффициенты влияния шероховатости KFσ, KFτ (≤ 1).</summary>
    public static (double sigma, double tau) Roughness(SurfaceFinish f, double ultimate)
    {
        double rz = Rz(f);
        double ks = rz <= 1 ? 1 : 1 - 0.22 * Math.Log10(rz) * (Math.Log10(Math.Max(ultimate / MPa, 200) / 20) - 1);
        ks = Math.Clamp(ks, 0.5, 1);
        return (ks, 0.575 * ks + 0.425);
    }
}
