namespace Sopromat.Core.Machine;

/// <summary>Термообработка зубьев: от неё зависят пределы выносливости σHlim, σFlim и коэффициенты запаса.</summary>
public enum GearTreatment
{
    /// <summary>Улучшение, нормализация (HB 180…350).</summary>
    Improvement,
    /// <summary>Объёмная закалка (HRC 38…50).</summary>
    Hardening,
    /// <summary>Поверхностная закалка ТВЧ (HRC 40…56).</summary>
    SurfaceHardening,
    /// <summary>Цементация и закалка (HRC 56…63).</summary>
    Carburizing,
}

/// <summary>Расположение колеса относительно опор вала — влияет на неравномерность нагрузки по ширине KHβ.</summary>
public enum GearPlacement
{
    Symmetric,
    Asymmetric,
    Cantilever,
}

/// <summary>Материал колеса: твёрдость (HB для улучшения, HRC для закалённых) и термообработка.</summary>
public sealed record GearMaterial(GearTreatment Treatment, double Hardness)
{
    /// <summary>Твёрдость сердцевины/поверхности по Бринеллю (для HRC — приближённо 10·HRC).</summary>
    public double HB => Treatment == GearTreatment.Improvement ? Hardness : 10 * Hardness;
    public bool Hard => Treatment != GearTreatment.Improvement;
}

/// <summary>Исходные данные: момент на шестерне, частота, передаточное число, материалы, ресурс, геометрия (для проверки).</summary>
public sealed record GearInput
{
    /// <summary>Крутящий момент на шестерне, Н·м.</summary>
    public double T1 { get; init; }
    /// <summary>Частота вращения шестерни, об/мин.</summary>
    public double N1 { get; init; }
    public double U { get; init; } = 4;
    public double Life { get; init; } = 10000;
    public GearMaterial Pinion { get; init; } = new(GearTreatment.Improvement, 270);
    public GearMaterial Wheel { get; init; } = new(GearTreatment.Improvement, 240);
    /// <summary>Угол наклона зуба β, °; 0 — прямозубая.</summary>
    public double Beta { get; init; }
    /// <summary>Коэффициент ширины ψba = b/aw (0.2…0.5).</summary>
    public double PsiBa { get; init; } = 0.315;
    public GearPlacement Placement { get; init; } = GearPlacement.Symmetric;
    /// <summary>Коэффициент внешней динамической нагрузки KA (1 — равномерная, электродвигатель).</summary>
    public double KA { get; init; } = 1;
    /// <summary>Проверочный расчёт: модуль, мм; числа зубьев; ширина колеса, мм (0 — проектировочный расчёт).</summary>
    public double Module { get; init; }
    public int Z1 { get; init; }
    public int Z2 { get; init; }
    public double Width { get; init; }
    /// <summary>Проверочный расчёт: коэффициенты смещения шестерни и колеса (0 — без смещения).</summary>
    public double X1 { get; init; }
    public double X2 { get; init; }
}

/// <summary>Результат: геометрия, силы, напряжения и допускаемые, коэффициенты.</summary>
public sealed record GearResult
{
    public bool Designed { get; init; }
    public double Module { get; init; }
    public int Z1 { get; init; }
    public int Z2 { get; init; }
    public double Beta { get; init; }
    public double Aw { get; init; }
    public double D1 { get; init; }
    public double D2 { get; init; }
    public double Da1 { get; init; }
    public double Da2 { get; init; }
    public double Df1 { get; init; }
    public double Df2 { get; init; }
    public double B1 { get; init; }
    public double B2 { get; init; }
    public double U { get; init; }
    public double EpsAlpha { get; init; }
    public double EpsBeta { get; init; }
    public double V { get; init; }
    public int Accuracy { get; init; }
    public double Ft { get; init; }
    public double Fr { get; init; }
    public double Fa { get; init; }
    public double KHv { get; init; }
    public double KHbeta { get; init; }
    public double KHalpha { get; init; }
    public double KFv { get; init; }
    public double KFbeta { get; init; }
    public double SigmaH { get; init; }
    public double AllowH { get; init; }
    public double SigmaF1 { get; init; }
    public double SigmaF2 { get; init; }
    public double AllowF1 { get; init; }
    public double AllowF2 { get; init; }
    public double YFS1 { get; init; }
    public double YFS2 { get; init; }
    /// <summary>Коэффициенты смещения и угол зацепления αtw, °.</summary>
    public double X1 { get; init; }
    public double X2 { get; init; }
    public double AlphaTw { get; init; } = 20;
    public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();
    public bool ContactOk => SigmaH <= AllowH * 1.05;   // недогрузка/перегрузка в пределах 5 % допускается
    public bool BendingOk => SigmaF1 <= AllowF1 && SigmaF2 <= AllowF2;
    public bool Ok => ContactOk && BendingOk;
}

/// <summary>
/// Цилиндрическая эвольвентная передача внешнего зацепления (со смещением по ГОСТ 16532) (ГОСТ 21354-87, упрощённо по Дунаеву, Леликову):
/// проектировочный расчёт межосевого расстояния по контактной прочности и проверка по контактным и изгибным напряжениям.
/// Единицы: моменты — Н·м, длины — мм, напряжения — МПа, силы — Н.
/// </summary>
public static class Gears
{
    /// <summary>Стандартные межосевые расстояния (ГОСТ 2185, ряд 1 и 2), мм.</summary>
    public static readonly double[] CentreDistances = { 40, 50, 63, 71, 80, 90, 100, 112, 125, 140, 160, 180, 200, 224, 250, 280, 315, 355, 400, 450, 500, 560, 630, 710, 800 };
    /// <summary>Модули (ГОСТ 9563, ряд 1), мм.</summary>
    public static readonly double[] Modules = { 1, 1.25, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10, 12, 16, 20 };

    private static double Rad(double deg) => deg * Math.PI / 180;

    /// <summary>Предел контактной выносливости σHlim, МПа.</summary>
    public static double SigmaHLim(GearMaterial m) => m.Treatment switch
    {
        GearTreatment.Improvement => 2 * m.Hardness + 70,
        GearTreatment.Carburizing => 23 * m.Hardness,
        _ => 17 * m.Hardness + 200,
    };

    /// <summary>Предел изгибной выносливости σFlim, МПа (нереверсивная нагрузка).</summary>
    public static double SigmaFLim(GearMaterial m) => m.Treatment switch
    {
        GearTreatment.Improvement => 1.75 * m.Hardness,
        GearTreatment.Hardening => 500,
        GearTreatment.SurfaceHardening => 600,
        _ => 800,
    };

    /// <summary>Допускаемое контактное напряжение колеса, МПа: σHlim·ZN·ZR/SH.</summary>
    public static double AllowableContact(GearMaterial m, double cycles)
    {
        double nLim = Math.Min(30 * Math.Pow(m.HB, 2.4), 1.2e8);
        double zn = cycles <= nLim ? Math.Min(Math.Pow(nLim / cycles, 1.0 / 6), m.Hard ? 1.8 : 2.6) : Math.Max(Math.Pow(nLim / cycles, 1.0 / 20), 0.75);
        double sh = m.Hard ? 1.2 : 1.1;
        return SigmaHLim(m) * zn * 0.95 / sh;   // ZR = 0.95 (Ra 1.25…2.5)
    }

    /// <summary>Допускаемое изгибное напряжение, МПа: σFlim·YN/SF, YN = (4·10⁶/N)^(1/q) ≥ 1.</summary>
    public static double AllowableBending(GearMaterial m, double cycles)
    {
        double q = m.Hard ? 9 : 6;
        double yn = cycles < 4e6 ? Math.Min(Math.Pow(4e6 / cycles, 1 / q), m.Hard ? 2.5 : 4) : 1;
        return SigmaFLim(m) * yn / 1.7;
    }

    /// <summary>Коэффициент формы зуба и концентрации YFS по эквивалентному числу зубьев и смещению x.</summary>
    public static double Yfs(double zv, double x = 0) => 3.47 + 13.2 / zv - 27.9 * x / zv + 0.092 * x * x;

    /// <summary>Эвольвентная функция inv α = tg α − α.</summary>
    public static double Inv(double a) => Math.Tan(a) - a;

    /// <summary>Угол по значению эвольвентной функции (метод Ньютона).</summary>
    public static double InvInverse(double inv)
    {
        double a = Math.Cbrt(3 * inv);   // начальное приближение: inv α ≈ α³/3
        for (int k = 0; k < 30; k++)
        {
            double f = Inv(a) - inv, df = Math.Tan(a) * Math.Tan(a);
            if (df <= 0) break;
            double step = f / df;
            a -= step;
            if (Math.Abs(step) < 1e-14) break;
        }
        return a;
    }

    /// <summary>Наименьшее смещение без подрезания: xmin = (17 − zv)/17.</summary>
    public static double MinShift(double zv) => (17 - zv) / 17;

    /// <summary>Неравномерность нагрузки по ширине: KHβ ≈ 1 + c·ψbd (c — по расположению и твёрдости).</summary>
    public static double KHBeta(double psiBd, GearPlacement p, bool hard)
    {
        double c = p switch { GearPlacement.Symmetric => 0.06, GearPlacement.Asymmetric => 0.15, _ => 0.35 } * (hard ? 2 : 1);
        return 1 + c * psiBd;
    }

    /// <summary>Степень точности по окружной скорости (ГОСТ 1643): чем быстрее, тем точнее.</summary>
    public static int Accuracy(double v, bool helical) => helical
        ? (v <= 10 ? 8 : v <= 15 ? 7 : 6)
        : (v <= 6 ? 8 : v <= 10 ? 7 : 6);

    private static double G0(int accuracy, double m) => accuracy switch
    {
        <= 6 => m <= 3.55 ? 38 : 42,
        7 => m <= 3.55 ? 47 : 53,
        _ => m <= 3.55 ? 56 : 61,
    };

    /// <summary>
    /// Проектировочный расчёт: стандартные aw (ГОСТ 2185) по возрастанию от требуемого по контакту, для каждого —
    /// модули из ряда ГОСТ 9563 в пределах (0.01…0.025)·aw (сначала рекомендуемый), числа зубьев с ближайшим к
    /// заданному u и без подрезания, у прямозубой — смещение под стандартное aw (ГОСТ 16532), у косозубой — уточнённый
    /// β. Каждый вариант — полный проверочный расчёт; ответ — первый прошедший (наименьшая передача).
    /// </summary>
    private static GearResult Design(GearInput i, double allowH, bool hard, List<string> notes)
    {
        bool helical = i.Beta > 0;
        // aw ≥ Ka·(u + 1)·∛(T2·KH/(ψba·u²·[σH]²)), T2 — Н·м; Ka = 440 / 400 МПа^(1/3) для прямых / косых (ZE·ZH·Zε),
        // KH = KA·KHβ·1.1 (динамика — с запасом).
        double psiBd = 0.5 * i.PsiBa * (i.U + 1);
        double khb = KHBeta(psiBd, i.Placement, hard);
        double ka = helical ? 400 : 440;
        double awReq = ka * (i.U + 1) * Math.Cbrt(i.T1 * i.U * khb * 1.1 * i.KA / (i.PsiBa * i.U * i.U * allowH * allowH));
        if (awReq > CentreDistances[^1])
            throw new ArgumentException($"Момент слишком велик для одной ступени: требуется aw ≈ {awReq:0} мм > {CentreDistances[^1]} мм. Разбейте передаточное число на ступени или повысьте твёрдость.");
        double mPreferred = (hard ? 0.016 : 0.0125);
        GearResult? best = null;
        foreach (double aw in CentreDistances.Where(a => a >= awReq * 0.95))
        {
            var modules = Modules.Where(x => x >= 1.5 - 1e-9 && x >= 0.01 * aw - 1e-9 && x <= 0.025 * aw + 1e-9)
                // Сначала — не меньше рекомендуемого по возрастанию (запас по изгибу), затем меньшие (больше зубьев).
                .OrderBy(x => x >= Math.Max(1.5, mPreferred * aw) - 1e-9 ? 0 : 1).ThenBy(x => x >= Math.Max(1.5, mPreferred * aw) - 1e-9 ? x : -x).ToList();
            foreach (double m in modules)
            {
                if (Candidate(i, aw, m) is not { } input) continue;
                var r = Run(input);
                if (r.Ok)
                    return r with
                    {
                        Designed = true,
                        Notes = notes.Append($"Требуемое aw = {awReq:0.#} мм → стандартное {r.Aw:0} мм (ГОСТ 2185); m = {m} мм (ГОСТ 9563)" +
                                (r.X1 != 0 || r.X2 != 0 ? $", x1 = {r.X1:0.###}, x2 = {r.X2:0.###}" : "") + ".")
                            .Concat(r.Notes.Where(n => !n.StartsWith("Недогрузка"))).ToList(),
                    };
                if (best is null || Overload(r) < Overload(best)) best = r;
            }
        }
        if (best is null) throw new ArgumentException($"Не удалось подобрать передачу: u = {i.U}, требуемое aw ≈ {awReq:0} мм.");
        return best with
        {
            Designed = true,
            Notes = notes.Append($"Передача не проходит даже при aw = {best.Aw:0} мм: повысьте твёрдость, ширину (ψba) или разбейте u на ступени.").Concat(best.Notes).ToList(),
        };
    }

    private static double Overload(GearResult r) => Math.Max(r.SigmaH / r.AllowH, Math.Max(r.SigmaF1 / r.AllowF1, r.SigmaF2 / r.AllowF2));

    /// <summary>Геометрия варианта (aw, m): числа зубьев, β, смещения; null — вариант невозможен.</summary>
    private static GearInput? Candidate(GearInput i, double aw, double m)
    {
        bool helical = i.Beta > 0;
        int zSum = (int)Math.Floor(2 * aw * Math.Cos(Rad(i.Beta)) / m + 1e-9);
        double beta = helical ? Math.Acos(Math.Min(1, zSum * m / (2 * aw))) * 180 / Math.PI : 0;
        if (helical && (beta < i.Beta - 1e-9 || beta > i.Beta + 6)) return null;
        double cb = Math.Cos(Rad(beta));
        int zMin = (int)Math.Ceiling(17 * Math.Pow(cb, 3) - 1e-9);
        int zr = (int)Math.Round(zSum / (i.U + 1));
        int z1 = new[] { zr - 1, zr, zr + 1 }.Where(z => z >= zMin && zSum - z > z || (z >= zMin && i.U <= 1.0001 && zSum - z >= z))
            .OrderBy(z => Math.Abs((double)(zSum - z) / z - i.U)).FirstOrDefault();
        if (z1 == 0) return null;
        int z2 = zSum - z1;
        if (Math.Abs((double)z2 / z1 - i.U) / i.U > 0.04) return null;   // ГОСТ 2185: отклонение u не более 4 %
        double x1 = 0, x2 = 0;
        if (!helical)
        {
            double a0 = m * zSum / 2;
            if (aw - a0 > 1e-9)
            {
                double alphaW = Math.Acos(a0 * Math.Cos(Rad(20)) / aw);
                double xSum = (Inv(alphaW) - Inv(Rad(20))) * zSum / (2 * Math.Tan(Rad(20)));
                if (xSum > 1.2) return null;
                x1 = Math.Max(MinShift(z1), xSum / 2); x2 = xSum - x1;
            }
        }
        return i with { Module = m, Z1 = z1, Z2 = z2, Beta = beta, Width = Math.Round(i.PsiBa * aw), X1 = x1, X2 = x2 };
    }

    public static GearResult Run(GearInput i)
    {
        if (!(i.T1 > 0) || !double.IsFinite(i.T1)) throw new ArgumentException("Задайте момент на шестерне T1 > 0.");
        if (!(i.N1 > 0)) throw new ArgumentException("Задайте частоту вращения шестерни n1 > 0.");
        if (!(i.U >= 1 && i.U <= 12)) throw new ArgumentException("Передаточное число u — от 1 до 12 (больше — двухступенчатая передача).");
        if (!(i.Beta >= 0 && i.Beta <= 40)) throw new ArgumentException("Угол наклона β — от 0 до 40°.");
        if (!(i.PsiBa >= 0.1 && i.PsiBa <= 0.8)) throw new ArgumentException("ψba — от 0.1 до 0.8 (обычно 0.25…0.4).");
        if (!(i.Life > 0) || !(i.KA >= 1)) throw new ArgumentException("Ресурс > 0, KA ≥ 1.");
        foreach (var mat in new[] { i.Pinion, i.Wheel })
        {
            bool okHardness = mat.Treatment == GearTreatment.Improvement ? mat.Hardness is >= 150 and <= 400 : mat.Hardness is >= 30 and <= 65;
            if (!okHardness) throw new ArgumentException("Твёрдость: улучшение — HB 150…400, закалка и цементация — HRC 30…65.");
        }

        bool helical = i.Beta > 0;
        var notes = new List<string>();
        double n2 = i.N1 / i.U;
        double cyc1 = 60 * i.N1 * i.Life, cyc2 = 60 * n2 * i.Life;
        double ah1 = AllowableContact(i.Pinion, cyc1), ah2 = AllowableContact(i.Wheel, cyc2);
        double allowH = helical ? Math.Min(0.45 * (ah1 + ah2), 1.23 * Math.Min(ah1, ah2)) : Math.Min(ah1, ah2);
        bool hard = i.Pinion.Hard && i.Wheel.Hard;
        if (!i.Pinion.Hard && !i.Wheel.Hard && i.Pinion.Hardness - i.Wheel.Hardness < 20)
            notes.Add("Твёрдость шестерни должна быть на 20…50 HB выше колеса — для равной долговечности и приработки.");

        bool designed = !(i.Module > 0 && i.Z1 > 0 && i.Z2 > 0 && i.Width > 0);
        if (designed) return Design(i, allowH, hard, notes);

        double m = i.Module, beta = i.Beta, aw = 0, x1 = i.X1, x2 = i.X2, b2 = i.Width;   // aw — ниже, по смещению
        int z1 = i.Z1, z2 = i.Z2;
        if (x1 < MinShift(z1 / Math.Pow(Math.Cos(Rad(beta)), 3)) - 1e-9)
            notes.Add($"x1 = {x1:0.##} меньше наименьшего {MinShift(z1 / Math.Pow(Math.Cos(Rad(beta)), 3)):0.##} — подрезание ножки зуба шестерни.");

        double cb = Math.Cos(Rad(beta));
        double d1 = m * z1 / cb, d2 = m * z2 / cb, b1 = b2 + 5;
        double u = (double)z2 / z1;
        double alphaT = Math.Atan(Math.Tan(Rad(20)) / cb);
        // Зацепление со смещением: угол αtw и межосевое aw = a·cos αt / cos αtw.
        double aRef = (d1 + d2) / 2;
        double alphaTw = InvInverse(Inv(alphaT) + 2 * (x1 + x2) * Math.Tan(Rad(20)) / (z1 + z2));
        double awCalc = aRef * Math.Cos(alphaT) / Math.Cos(alphaTw);
        aw = awCalc;
        // Подбор задаёт смещение под стандартное aw: убираем погрешность округления, чтобы aw было точно из ряда.
        var std = CentreDistances.FirstOrDefault(a => Math.Abs(a - aw) < 1e-6 * a);
        if (std > 0) aw = std;
        double dy = (x1 + x2) - (aw - aRef) / m;                   // уравнительное смещение
        double da1 = d1 + 2 * m * (1 + x1 - dy), da2 = d2 + 2 * m * (1 + x2 - dy);
        double df1 = d1 - 2 * m * (1.25 - x1), df2 = d2 - 2 * m * (1.25 - x2);
        if (Math.Abs(u - i.U) / i.U > 0.04) notes.Add($"Фактическое u = {u:0.###} отличается от заданного более чем на 4 %.");
        double v = Math.PI * d1 * i.N1 / 60000;
        int acc = Accuracy(v, helical);
        double ft = 2000 * i.T1 / d1;
        // Радиальная сила — по рабочему углу зацепления и начальной окружности dw1 = 2aw/(u + 1) (ГОСТ 21354):
        // Fr = 2T/dw1·tg αtw. Без смещения αtw = αt, dw1 = d1 — прежняя формула Ft·tg αt.
        double dw1 = 2 * aw / (u + 1);
        double fr = 2000 * i.T1 / dw1 * Math.Tan(alphaTw), fa = ft * Math.Tan(Rad(beta));
        // Торцовое перекрытие по окружностям вершин и основным окружностям.
        double db1 = d1 * Math.Cos(alphaT), db2 = d2 * Math.Cos(alphaT);
        double epsA = (Math.Sqrt(da1 * da1 - db1 * db1) + Math.Sqrt(da2 * da2 - db2 * db2) - 2 * aw * Math.Sin(alphaTw))
                      / (2 * Math.PI * m / cb * Math.Cos(alphaT));
        if (epsA < 1.2) notes.Add($"Коэффициент перекрытия εα = {epsA:0.##} < 1.2 — зацепление неплавное; уменьшите смещение или модуль.");
        double epsB = b2 * Math.Sin(Rad(beta)) / (Math.PI * m);
        if (helical && epsB < 1) notes.Add($"Коэффициент осевого перекрытия εβ = {epsB:0.##} < 1 — увеличьте ширину или угол β.");

        // Коэффициенты нагрузки.
        double psiBdAct = b2 / d1;
        double khBeta = KHBeta(psiBdAct, i.Placement, hard);
        double kfBeta = 1 + 1.5 * (khBeta - 1);
        double khAlpha = helical ? acc switch { <= 6 => 1.02, 7 => 1.05, _ => 1.09 } : 1;
        double deltaH = helical ? 0.002 : 0.006, deltaF = helical ? 0.006 : 0.016;
        double g0 = G0(acc, m);
        double whv = deltaH * g0 * v * Math.Sqrt(aw / u), wfv = deltaF * g0 * v * Math.Sqrt(aw / u);
        double khv = 1 + whv * b2 / (ft * i.KA), kfv = 1 + wfv * b2 / (ft * i.KA);
        double kh = i.KA * khv * khBeta * khAlpha, kf = i.KA * kfv * kfBeta;

        // Контактные напряжения: σH = ZE·ZH·Zε·√(Ft·KH·(u + 1)/(b·d1·u)), ZH = √(2·cos βb/(cos² αt·tg αtw)) — 2.49 при α = 20°, x = 0.
        double betaB = Math.Asin(Math.Sin(Rad(beta)) * Math.Cos(Rad(20)));
        double zh = Math.Sqrt(2 * Math.Cos(betaB) / (Math.Cos(alphaT) * Math.Cos(alphaT) * Math.Tan(alphaTw)));
        double ze = 190;
        double zeps = helical && epsB >= 1 ? Math.Sqrt(1 / epsA) : Math.Sqrt((4 - epsA) / 3);
        double sigmaH = ze * zh * zeps * Math.Sqrt(ft * kh * (u + 1) / (b2 * d1 * u));

        // Изгиб: σF = YFS·Yβ·Yε·Ft·KF/(b·m).
        double zv1 = z1 / Math.Pow(cb, 3), zv2 = z2 / Math.Pow(cb, 3);
        double yfs1 = Yfs(zv1, x1), yfs2 = Yfs(zv2, x2);
        double yBeta = Math.Max(0.7, 1 - epsB * beta / 120);
        double yEps = helical && epsB >= 1 ? 1 / epsA : 1;
        double sigmaF2 = yfs2 * yBeta * yEps * ft * kf / (b2 * m);
        double sigmaF1 = sigmaF2 * yfs1 / yfs2;
        double af1 = AllowableBending(i.Pinion, cyc1), af2 = AllowableBending(i.Wheel, cyc2);

        if (sigmaH < 0.8 * allowH && !designed) notes.Add($"Недогрузка по контакту {100 * (1 - sigmaH / allowH):0} % — передачу можно уменьшить.");
        if (sigmaH > allowH * 1.05) notes.Add("Контактная прочность не обеспечена: увеличьте aw (модуль, числа зубьев), ширину или твёрдость.");
        if (sigmaF1 > af1 || sigmaF2 > af2) notes.Add("Изгибная прочность не обеспечена: увеличьте модуль или ширину.");

        return new GearResult
        {
            Designed = designed, Module = m, Z1 = z1, Z2 = z2, Beta = beta, Aw = aw, D1 = d1, D2 = d2,
            Da1 = da1, Da2 = da2, Df1 = df1, Df2 = df2, B1 = b1, B2 = b2, U = u, X1 = x1, X2 = x2, AlphaTw = alphaTw * 180 / Math.PI,
            EpsAlpha = epsA, EpsBeta = epsB, V = v, Accuracy = acc, Ft = ft, Fr = fr, Fa = fa,
            KHv = khv, KHbeta = khBeta, KHalpha = khAlpha, KFv = kfv, KFbeta = kfBeta,
            SigmaH = sigmaH, AllowH = allowH, SigmaF1 = sigmaF1, SigmaF2 = sigmaF2, AllowF1 = af1, AllowF2 = af2,
            YFS1 = yfs1, YFS2 = yfs2, Notes = notes,
        };
    }
}
