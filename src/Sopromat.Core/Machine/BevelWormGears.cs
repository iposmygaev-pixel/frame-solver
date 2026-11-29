namespace Sopromat.Core.Machine;

/// <summary>Исходные данные конической прямозубой передачи (Σ = 90°).</summary>
public sealed record BevelInput
{
    public double T1 { get; init; }
    public double N1 { get; init; }
    public double U { get; init; } = 3.15;
    public double Life { get; init; } = 10000;
    public double KA { get; init; } = 1;
    public GearMaterial Pinion { get; init; } = new(GearTreatment.Improvement, 280);
    public GearMaterial Wheel { get; init; } = new(GearTreatment.Improvement, 250);
    /// <summary>Коэффициент ширины Kbe = b/Re (0.25…0.3).</summary>
    public double Kbe { get; init; } = 0.285;
    /// <summary>Шестерня обычно консольная.</summary>
    public GearPlacement Placement { get; init; } = GearPlacement.Cantilever;
    /// <summary>Проверочный расчёт: внешний окружной модуль me, мм; числа зубьев (0 — проектировочный).</summary>
    public double Module { get; init; }
    public int Z1 { get; init; }
    public int Z2 { get; init; }
}

public sealed record BevelResult
{
    public bool Designed { get; init; }
    public double Me { get; init; }
    public double Mm { get; init; }
    public int Z1 { get; init; }
    public int Z2 { get; init; }
    public double U { get; init; }
    public double Delta1 { get; init; }
    public double Delta2 { get; init; }
    public double De1 { get; init; }
    public double De2 { get; init; }
    public double Dm1 { get; init; }
    public double Re { get; init; }
    public double B { get; init; }
    public double V { get; init; }
    public double Ft { get; init; }
    public double Fr1 { get; init; }
    public double Fa1 { get; init; }
    public double KH { get; init; }
    public double SigmaH { get; init; }
    public double AllowH { get; init; }
    public double SigmaF1 { get; init; }
    public double SigmaF2 { get; init; }
    public double AllowF1 { get; init; }
    public double AllowF2 { get; init; }
    public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();
    public bool ContactOk => SigmaH <= AllowH * 1.05;
    public bool BendingOk => SigmaF1 <= AllowF1 && SigmaF2 <= AllowF2;
    public bool Ok => ContactOk && BendingOk;
}

/// <summary>
/// Коническая прямозубая передача, межосевой угол 90° (ГОСТ 19624, упрощённо): расчёт по эквивалентной
/// цилиндрической передаче в среднем сечении (zv = z/cos δ, uv = u²) с понижающими коэффициентами ϑH = ϑF = 0.85.
/// Проектировочный расчёт — перебором стандартных de2 (ГОСТ 12289) до выполнения обеих проверок.
/// </summary>
public static class BevelGears
{
    /// <summary>Внешние делительные диаметры колёс (ГОСТ 12289), мм.</summary>
    public static readonly double[] De2Series = { 50, 56, 63, 71, 80, 90, 100, 112, 125, 140, 160, 180, 200, 225, 250, 280, 315, 355, 400, 450, 500, 560, 630 };
    private const double Theta = 0.85;

    private static double Rad(double deg) => deg * Math.PI / 180;

    public static BevelResult Run(BevelInput i)
    {
        if (!(i.T1 > 0) || !(i.N1 > 0)) throw new ArgumentException("Задайте момент T1 > 0 и частоту n1 > 0.");
        if (!(i.U >= 1 && i.U <= 6.3)) throw new ArgumentException("Передаточное число конической передачи — от 1 до 6.3.");
        if (!(i.Kbe >= 0.2 && i.Kbe <= 0.35)) throw new ArgumentException("Kbe = b/Re — от 0.2 до 0.35 (обычно 0.285).");
        if (!(i.Life > 0) || !(i.KA >= 1)) throw new ArgumentException("Ресурс > 0, KA ≥ 1.");

        if (i.Module > 0 && i.Z1 > 0 && i.Z2 > 0) return Check(i, i.Module, i.Z1, i.Z2, designed: false);
        int z1 = i.U <= 2.5 ? 22 : i.U <= 4 ? 19 : 17;
        int z2 = (int)Math.Round(z1 * i.U);
        BevelResult? last = null;
        foreach (double de2 in De2Series)
        {
            var r = Check(i, de2 / z2, z1, z2, designed: true);
            last = r;
            if (r.Ok) return r with { Notes = r.Notes.Prepend($"Подобрано de2 = {de2:0} мм (ГОСТ 12289), me = {de2 / z2:0.###} мм.").ToList() };
        }
        return last! with { Notes = last.Notes.Prepend("Даже de2 = 630 мм недостаточно — увеличьте твёрдость или разбейте на две ступени.").ToList() };
    }

    private static BevelResult Check(BevelInput i, double me, int z1, int z2, bool designed)
    {
        var notes = new List<string>();
        double u = (double)z2 / z1;
        double d2 = Math.Atan(u), d1 = Math.PI / 2 - d2;
        double de1 = Math.Round(me * z1, 9), de2 = Math.Round(me * z2, 9);
        double re = 0.5 * me * Math.Sqrt(z1 * z1 + z2 * z2);
        double b = Math.Round(i.Kbe * re);
        double kbe = b / re;
        double mm = me * (1 - 0.5 * kbe), dm1 = mm * z1, dm2 = mm * z2;
        double v = Math.PI * dm1 * i.N1 / 60000;
        double ft = 2000 * i.T1 / dm1;
        double tan20 = Math.Tan(Rad(20));
        double fr1 = ft * tan20 * Math.Cos(d1), fa1 = ft * tan20 * Math.Sin(d1);

        double n2 = i.N1 / u;
        double cyc1 = 60 * i.N1 * i.Life, cyc2 = 60 * n2 * i.Life;
        double allowH = Math.Min(Gears.AllowableContact(i.Pinion, cyc1), Gears.AllowableContact(i.Wheel, cyc2));
        bool hard = i.Pinion.Hard && i.Wheel.Hard;

        // Эквивалентная цилиндрическая передача в среднем сечении.
        double zv1 = z1 / Math.Cos(d1), zv2 = z2 / Math.Cos(d2);
        double dv1 = dm1 / Math.Cos(d1), uv = u * u;
        int acc = Math.Min(9, Gears.Accuracy(v, false) + 1);   // конические — на степень грубее
        double khb = Gears.KHBeta(b / dm1, i.Placement, hard);
        double khv = 1 + 0.006 * (acc >= 9 ? 64 : 56) * v * Math.Sqrt(dv1 * (1 + uv) / 2 / uv) * b / (ft * i.KA);
        double kh = i.KA * khb * khv;
        double kf = i.KA * (1 + 1.5 * (khb - 1)) * (1 + 2.6 * (khv - 1));
        double epsA = 1.88 - 3.2 * (1 / zv1 + 1 / zv2);
        double zeps = Math.Sqrt((4 - epsA) / 3);
        double sigmaH = 190 * 2.495 * zeps * Math.Sqrt(ft * kh * (uv + 1) / (Theta * b * dv1 * uv));
        double yfs1 = Gears.Yfs(zv1), yfs2 = Gears.Yfs(zv2);
        double sigmaF2 = yfs2 * ft * kf / (Theta * b * mm), sigmaF1 = sigmaF2 * yfs1 / yfs2;
        double af1 = Gears.AllowableBending(i.Pinion, cyc1), af2 = Gears.AllowableBending(i.Wheel, cyc2);
        if (!designed && sigmaH > allowH * 1.05) notes.Add("Контактная прочность не обеспечена — увеличьте de2 или твёрдость.");
        if (!designed && (sigmaF1 > af1 || sigmaF2 > af2)) notes.Add("Изгибная прочность не обеспечена — увеличьте модуль.");
        if (z1 < 14) notes.Add("z1 < 14 — подрезание ножки зуба шестерни.");

        return new BevelResult
        {
            Designed = designed, Me = me, Mm = mm, Z1 = z1, Z2 = z2, U = u, Delta1 = d1 * 180 / Math.PI, Delta2 = d2 * 180 / Math.PI,
            De1 = de1, De2 = de2, Dm1 = dm1, Re = re, B = b, V = v, Ft = ft, Fr1 = fr1, Fa1 = fa1, KH = kh,
            SigmaH = sigmaH, AllowH = allowH, SigmaF1 = sigmaF1, SigmaF2 = sigmaF2, AllowF1 = af1, AllowF2 = af2, Notes = notes,
        };
    }
}

/// <summary>Материал венца червячного колеса.</summary>
public enum WormWheelMaterial
{
    /// <summary>Оловянная бронза БрО10Ф1 (кокиль): σв = 275, σт = 200 МПа — для vs до 25 м/с.</summary>
    TinBronze,
    /// <summary>Безоловянная бронза БрА9Ж3Л: σв = 500, σт = 200 МПа — vs до 8 м/с.</summary>
    AluminiumBronze,
    /// <summary>Серый чугун СЧ15 — тихоходные передачи, vs до 2 м/с.</summary>
    CastIron,
}

public sealed record WormInput
{
    /// <summary>Момент на червяке, Н·м, и его частота вращения, об/мин.</summary>
    public double T1 { get; init; }
    public double N1 { get; init; }
    public double U { get; init; } = 20;
    public double Life { get; init; } = 10000;
    public WormWheelMaterial Material { get; init; } = WormWheelMaterial.TinBronze;
    /// <summary>Коэффициент диаметра червяка q (ГОСТ 19672: 8, 10, 12.5, 16, 20).</summary>
    public double Q { get; init; } = 10;
    /// <summary>Проверочный расчёт: модуль m, мм; заходность z1; число зубьев z2 (0 — проектировочный).</summary>
    public double Module { get; init; }
    public int Z1 { get; init; }
    public int Z2 { get; init; }
    /// <summary>Смещение червячного колеса x (проверочный расчёт; |x| ≤ 1): aw = 0.5·m·(q + z2 + 2x).</summary>
    public double X { get; init; }
}

public sealed record WormResult
{
    public bool Designed { get; init; }
    public double Module { get; init; }
    public double Q { get; init; }
    public int Z1 { get; init; }
    public int Z2 { get; init; }
    public double Aw { get; init; }
    public double X { get; init; }
    public double D1 { get; init; }
    public double D2 { get; init; }
    public double Da1 { get; init; }
    public double Da2 { get; init; }
    public double B2 { get; init; }
    public double Gamma { get; init; }
    public double U { get; init; }
    public double Vs { get; init; }
    public double Efficiency { get; init; }
    public double T2 { get; init; }
    public double Ft1 { get; init; }
    public double Ft2 { get; init; }
    public double Fr { get; init; }
    public double K { get; init; }
    public double SigmaH { get; init; }
    public double AllowH { get; init; }
    public double SigmaF { get; init; }
    public double AllowF { get; init; }
    /// <summary>Тепловая мощность потерь, Вт.</summary>
    public double HeatLoss { get; init; }
    public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();
    public bool ContactOk => SigmaH <= AllowH * 1.05;
    public bool BendingOk => SigmaF <= AllowF;
    public bool Ok => ContactOk && BendingOk;
}

/// <summary>
/// Червячная передача с архимедовым червяком (ГОСТ 19672, 2144; методика Чернавского, Дунаева):
/// σH = (170/(z2/q))·√(T2·K·(z2/q + 1)³/aw³) ≤ [σH], σF = 0.7·YF·Ft2·K/(b2·m) ≤ [σF], КПД по углу трения ρ′(vs).
/// Червяк — сталь, закалка HRC ≥ 45 и шлифование.
/// </summary>
public static class WormGears
{
    public static readonly double[] CentreDistances = { 40, 50, 63, 80, 100, 125, 140, 160, 180, 200, 225, 250, 280, 315, 355, 400, 450, 500 };
    public static readonly double[] Modules = { 2, 2.5, 3.15, 4, 5, 6.3, 8, 10, 12.5, 16, 20 };
    public static readonly double[] Qs = { 8, 10, 12.5, 16, 20 };

    private static double Rad(double deg) => deg * Math.PI / 180;

    /// <summary>Заходность червяка по передаточному числу.</summary>
    public static int Starts(double u) => u <= 14 ? 4 : u <= 30 ? 2 : 1;

    /// <summary>Приведённый угол трения ρ′ (сталь закалённая шлифованная — бронза), рад, по скорости скольжения, м/с.</summary>
    public static double FrictionAngle(double vs)
    {
        double[] v = { 0.1, 0.5, 1, 1.5, 2, 2.5, 3, 4, 7, 10, 15 };
        double[] deg = { 4.5, 3.17, 2.5, 2.33, 2.0, 1.67, 1.5, 1.33, 1.0, 0.92, 0.83 };
        vs = Math.Clamp(vs, v[0], v[^1]);
        int k = 0;
        while (k < v.Length - 2 && vs > v[k + 1]) k++;
        double t = (vs - v[k]) / (v[k + 1] - v[k]);
        return Rad(deg[k] + t * (deg[k + 1] - deg[k]));
    }

    /// <summary>Коэффициент формы зуба колеса YF по эквивалентному числу зубьев zv2 = z2/cos³γ.</summary>
    public static double FormFactor(double zv)
    {
        double[] z = { 20, 24, 26, 28, 30, 32, 35, 37, 40, 45, 50, 60, 80, 100, 150 };
        double[] y = { 1.98, 1.88, 1.85, 1.80, 1.76, 1.71, 1.64, 1.61, 1.55, 1.48, 1.45, 1.40, 1.34, 1.30, 1.27 };
        zv = Math.Clamp(zv, z[0], z[^1]);
        int k = 0;
        while (k < z.Length - 2 && zv > z[k + 1]) k++;
        return y[k] + (zv - z[k]) / (z[k + 1] - z[k]) * (y[k + 1] - y[k]);
    }

    /// <summary>Допускаемое контактное напряжение венца, МПа.</summary>
    public static double AllowableContact(WormWheelMaterial m, double vs, double cycles) => m switch
    {
        WormWheelMaterial.TinBronze => 0.9 * 275 * Math.Min(1, 1.66 * Math.Pow(Math.Max(vs, 0.1), -0.352)) * Math.Clamp(Math.Pow(1e7 / cycles, 1.0 / 8), 0.67, 1.15),
        WormWheelMaterial.AluminiumBronze => Math.Max(300 - 25 * vs, 50),
        _ => Math.Max(175 - 35 * vs, 30),
    };

    /// <summary>Допускаемое изгибное напряжение венца, МПа (нагрузка нереверсивная).</summary>
    public static double AllowableBending(WormWheelMaterial m, double cycles)
    {
        double kfl = Math.Clamp(Math.Pow(1e6 / cycles, 1.0 / 9), 0.543, 1);
        return m switch
        {
            WormWheelMaterial.TinBronze => (0.08 * 275 + 0.25 * 200) * kfl,
            WormWheelMaterial.AluminiumBronze => (0.08 * 500 + 0.25 * 200) * kfl,
            _ => 0.22 * 355 * kfl,   // СЧ15: σви = 355 МПа
        };
    }

    /// <summary>Коэффициент деформации червяка θ (по z1 и q) — для неравномерности нагрузки.</summary>
    private static double Theta(int z1, double q)
    {
        double[] qs = { 8, 10, 12.5, 16, 20 };
        double[] t = z1 switch { 1 => new double[] { 72, 108, 154, 224, 296 }, 2 => new double[] { 57, 86, 121, 177, 234 }, _ => new double[] { 47, 70, 98, 141, 187 } };
        int k = Math.Max(0, Array.FindLastIndex(qs, x => x <= q + 1e-9));
        return t[k];
    }

    public static WormResult Run(WormInput i)
    {
        if (!(i.T1 > 0) || !(i.N1 > 0)) throw new ArgumentException("Задайте момент на червяке T1 > 0 и частоту n1 > 0.");
        if (!(i.U >= 8 && i.U <= 80)) throw new ArgumentException("Передаточное число червячной передачи — от 8 до 80.");
        if (!Qs.Contains(i.Q)) throw new ArgumentException("q — из ряда ГОСТ 19672: 8, 10, 12.5, 16, 20.");
        if (!(i.Life > 0)) throw new ArgumentException("Ресурс > 0.");
        if (i.Module > 0 && i.Z1 > 0 && i.Z2 > 0)
        {
            if (!(Math.Abs(i.X) <= 1)) throw new ArgumentException("Смещение червячного колеса x — от −1 до +1.");
            return Check(i, i.Module, i.Z1, i.Z2, i.X, designed: false);
        }

        int z1 = Starts(i.U), z2Nominal = Math.Max(28, (int)Math.Round(z1 * i.U));
        int z2 = z2Nominal;
        // Предварительно: η ≈ 0.95·(1 − 0.4/… ), [σH] при vs ≈ 4 м/с; aw = (z2/q + 1)·∛((170/((z2/q)·[σH]))²·T2·K).
        double eta0 = z1 switch { 1 => 0.75, 2 => 0.82, _ => 0.87 };
        double t2 = i.T1 * i.U * eta0 * 1000;
        double cycles = 60 * i.N1 / i.U * i.Life;
        double allow0 = AllowableContact(i.Material, 4, cycles);
        double ratio = z2 / i.Q;
        double awReq = (ratio + 1) * Math.Cbrt(Math.Pow(170 / (ratio * allow0), 2) * t2 * 1.1);
        // Стандартные aw (ГОСТ 2144) по возрастанию; для каждого — модуль из ряда и смещение |x| ≤ 1. Если при
        // заданном z2 в ряд не попасть (aw = m·(q + z2)/2 «перескакивает» стандартные значения), z2 меняется на ±1…2
        // зуба — фактическое u остаётся в пределах 4 %.
        var z2s = new[] { 0, 1, -1, 2, -2 }.Select(d => z2Nominal + d)
            .Where(z => z >= 28 && Math.Abs((double)z / z1 - i.U) / i.U <= 0.04).ToList();
        WormResult? last = null;
        foreach (double aw in CentreDistances.Where(a => a >= awReq * 0.9))
            foreach (int zz in z2s)
            {
                double mCalc = 2 * aw / (i.Q + zz);
                foreach (double m in Modules.Where(x => x <= mCalc * 1.1 && x >= mCalc * 0.85).OrderBy(x => Math.Abs(x - mCalc)))
                {
                    double x = aw / m - 0.5 * (i.Q + zz);
                    if (Math.Abs(x) > 1) continue;
                    var r = Check(i, m, z1, zz, x, designed: true, awStd: aw);
                    last = r;
                    if (r.Ok) return r with { Notes = r.Notes.Prepend($"Требуемое aw ≈ {awReq:0} мм → стандартное {aw:0} мм (ГОСТ 2144), m = {m} мм, z2 = {zz}, x = {x:0.###}.").ToList() };
                }
            }
        if (last is not null)
            return last with { Notes = last.Notes.Prepend($"Передача не проходит даже при aw = {last.Aw:0} мм: возьмите более прочный венец, меньшее u или две ступени.").ToList() };
        double mMin = Modules.FirstOrDefault(m => m >= 2 * awReq / (i.Q + z2));
        if (mMin == 0) throw new ArgumentException($"Момент слишком велик для червячной передачи: требуется aw ≈ {awReq:0} мм > {CentreDistances[^1]} мм.");
        return Check(i, mMin, z1, z2, 0, designed: true);
    }

    private static WormResult Check(WormInput i, double m, int z1, int z2, double x, bool designed, double awStd = 0)
    {
        var notes = new List<string>();
        double q = i.Q;
        double d1 = q * m, d2 = z2 * m;
        double aw = awStd > 0 ? awStd : 0.5 * m * (q + z2 + 2 * x);
        double gamma = Math.Atan(z1 / q);
        double u = (double)z2 / z1;
        double v1 = Math.PI * d1 * i.N1 / 60000, vs = v1 / Math.Cos(gamma);
        double rho = FrictionAngle(vs);
        double eta = 0.95 * Math.Tan(gamma) / Math.Tan(gamma + rho);
        double t2 = i.T1 * u * eta;
        double ft2 = 2000 * t2 / d2, ft1 = 2000 * i.T1 / d1, fr = ft2 * Math.Tan(Rad(20));
        double n2 = i.N1 / u, v2 = Math.PI * d2 * n2 / 60000;
        double kv = v2 <= 3 ? 1 : 1.1 + 0.05 * (v2 - 3);
        double kb = 1 + Math.Pow(z2 / Theta(z1, q), 3) * (1 - 0.6);
        double k = kv * kb;
        double ratio = z2 / q;
        double sigmaH = 170 / ratio * Math.Sqrt(t2 * 1000 * k * Math.Pow(ratio + 1, 3) / Math.Pow(aw, 3));
        double cycles = 60 * n2 * i.Life;
        double allowH = AllowableContact(i.Material, vs, cycles);
        double da1 = d1 + 2 * m, da2 = d2 + 2 * m * (1 + x);
        double b2 = Math.Floor((z1 <= 3 ? 0.75 : 0.67) * da1);
        double zv2 = z2 / Math.Pow(Math.Cos(gamma), 3);
        double sigmaF = 0.7 * FormFactor(zv2) * ft2 * k / (b2 * m);
        double allowF = AllowableBending(i.Material, cycles);
        if (i.Material == WormWheelMaterial.AluminiumBronze && vs > 8) notes.Add($"vs = {vs:0.#} м/с > 8 — для безоловянной бронзы опасность заедания; возьмите оловянную.");
        if (i.Material == WormWheelMaterial.CastIron && vs > 2) notes.Add($"vs = {vs:0.#} м/с > 2 — чугунный венец допустим только для тихоходных передач.");
        double heat = i.T1 * i.N1 * Math.PI / 30 * (1 - eta);
        if (heat > 1500) notes.Add($"Потери {heat / 1000:0.##} кВт — проверьте тепловой режим (рёбра корпуса, вентилятор на червяке).");
        if (!designed && sigmaH > allowH * 1.05) notes.Add("Контактная прочность не обеспечена — увеличьте aw или возьмите более прочный материал венца.");
        if (!designed && sigmaF > allowF) notes.Add("Изгибная прочность зубьев колеса не обеспечена — увеличьте модуль.");
        return new WormResult
        {
            Designed = designed, Module = m, Q = q, Z1 = z1, Z2 = z2, Aw = aw, X = x, D1 = d1, D2 = d2, Da1 = da1, Da2 = da2, B2 = b2,
            Gamma = gamma * 180 / Math.PI, U = u, Vs = vs, Efficiency = eta, T2 = t2, Ft1 = ft1, Ft2 = ft2, Fr = fr, K = k,
            SigmaH = sigmaH, AllowH = allowH, SigmaF = sigmaF, AllowF = allowF, HeatLoss = heat, Notes = notes,
        };
    }
}
