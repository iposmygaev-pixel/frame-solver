namespace Sopromat.Core.Shafts;

/// <summary>Проверка соединения: шпонка (смятие, срез), шлицы (смятие), посадка с натягом (давление, натяг).</summary>
public sealed record ShaftJointCheck
{
    public required string Name { get; init; }
    public required JointKind Kind { get; init; }
    /// <summary>Номер соединения в <see cref="Shaft.Joints"/>.</summary>
    public int Index { get; init; }
    public required double X { get; init; }
    /// <summary>Передаваемый крутящий момент, Н·м, и осевая сила, Н.</summary>
    public required double Torque { get; init; }
    public double AxialForce { get; init; }
    /// <summary>Рабочая длина шпонки / шлицев, м.</summary>
    public double WorkingLength { get; init; }
    /// <summary>Напряжение смятия и допускаемое, Па.</summary>
    public double Crush { get; init; }
    public double AllowableCrush { get; init; }
    /// <summary>Напряжение среза шпонки и допускаемое, Па.</summary>
    public double Shear { get; init; }
    public double AllowableShear { get; init; }
    /// <summary>Шлицы: среднее давление и допускаемое по износу (ГОСТ 21425, упрощённо), Па; 0 — не проверялось.</summary>
    public double WearPressure { get; init; }
    public double AllowableWear { get; init; }
    /// <summary>Посадка: требуемое давление, Па; расчётный натяг и с поправкой на шероховатость, м; допускаемое давление по ступице, Па.</summary>
    public double Pressure { get; init; }
    public double Interference { get; init; }
    public double MeasuredInterference { get; init; }
    public double HubAllowablePressure { get; init; }
    /// <summary>Наибольший допустимый натяг (по прочности ступицы и вала, с поправкой на шероховатость), м.</summary>
    public double MaxInterference { get; init; }
    /// <summary>Подобранная посадка по ГОСТ 25347 (null — подходящей нет или диаметр вне 10…180 мм).</summary>
    public InterferenceFit? Fit { get; init; }
    public bool Ok { get; init; }
    /// <summary>Пояснение: формула, исходные размеры, что делать при непрохождении.</summary>
    public string Detail { get; init; } = "";
}

/// <summary>Подшипник: нагрузки, эквивалентная нагрузка, ресурс, угол поворота.</summary>
public sealed record ShaftBearingCheck
{
    public required int Index { get; init; }
    public required string Name { get; init; }
    public required BearingKind Kind { get; init; }
    public required double Fr { get; init; }
    public required double Fa { get; init; }
    /// <summary>Осевая составляющая от радиальной нагрузки (радиально-упорные), Н.</summary>
    public double Induced { get; init; }
    public double E { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    /// <summary>Эквивалентная динамическая нагрузка P = (X·Fr + Y·Fa)·Kб, Н.</summary>
    public double P { get; init; }
    public double C { get; init; }
    /// <summary>Ресурс L10, млн оборотов, и в часах (NaN — не задана частота вращения или C).</summary>
    public double L10 { get; init; } = double.NaN;
    public double Lh { get; init; } = double.NaN;
    public double RequiredLh { get; init; }
    public double Slope { get; init; }
    public double AllowableSlope { get; init; }
    public string Note { get; init; } = "";
    /// <summary>Подшипник воспринимает приходящуюся на него осевую силу (цилиндрический роликовый — нет).</summary>
    public bool AxialOk { get; init; } = true;
    /// <summary>Скорректированный ресурс Lnah = a1·a23·Lh, ч (ГОСТ 18855), и коэффициенты.</summary>
    public double LhAdjusted { get; init; } = double.NaN;
    public double A1 { get; init; } = 1;
    public double A23 { get; init; } = 1;
    /// <summary>Статическая проверка: эквивалентная нагрузка при перегрузке Kп, Н; запас s0 = C0/P0 и требуемый.</summary>
    public double P0 { get; init; }
    public double S0 { get; init; } = double.PositiveInfinity;
    public double RequiredS0 { get; init; } = 1;
    /// <summary>Рекомендуемые посадки колец: вала (внутреннее) и корпуса (наружное).</summary>
    public string ShaftFit { get; init; } = "";
    public string HousingFit { get; init; } = "";
    public bool StaticOk => S0 >= RequiredS0 * (1 - 1e-9);
    public bool LifeOk => AxialOk && StaticOk && (double.IsNaN(LhAdjusted) || LhAdjusted >= RequiredLh);
    public bool SlopeOk => Slope <= AllowableSlope;
}

/// <summary>Проверка прогиба: в пролёте или под колесом.</summary>
public sealed record ShaftDeflectionCheck(string Name, double X, double F, double Allowable)
{
    public bool Ok => F <= Allowable * (1 + 1e-9);
}

/// <summary>Жёсткость и колебания вала.</summary>
public sealed record ShaftStiffness
{
    public required IReadOnlyList<ShaftDeflectionCheck> Deflections { get; init; }
    /// <summary>Наибольший относительный угол закручивания, рад/м, и допускаемый.</summary>
    public required double TwistRate { get; init; }
    public required double AllowableTwist { get; init; }
    /// <summary>Полный угол закручивания вала, рад.</summary>
    public required double TotalTwist { get; init; }
    /// <summary>Первая критическая частота вращения, об/мин (null — нет плотности материала).</summary>
    public double? CriticalSpeed { get; init; }
    public double Speed { get; init; }
    public bool TwistOk => TwistRate <= AllowableTwist * (1 + 1e-9);
    /// <summary>Рабочая частота вне зоны резонанса 0.7…1.3·nкр.</summary>
    public bool CriticalOk => CriticalSpeed is not { } nc || Speed <= 0 || Speed <= 0.7 * nc || Speed >= 1.3 * nc;
    public bool DeflectionOk => Deflections.All(d => d.Ok);
}

/// <summary>Проверки соединений, подшипников, жёсткости и колебаний по результатам расчёта вала.</summary>
internal static class ShaftChecks
{
    private const double MPa = 1e6, Mm = 1e-3;

    /// <summary>Момент, передаваемый соединением: сумма моментов, приложенных на его участке, иначе наибольший в пролёте.</summary>
    private static double JointTorque(Shaft s, ShaftJoint j, IReadOnlyList<ShaftStation> stations)
    {
        var inside = s.Loads.Where(l => l.X >= j.Start - 1e-9 && l.X <= j.End + 1e-9).ToList();
        if (inside.Any(l => l.T != 0)) return Math.Abs(inside.Sum(l => l.T));
        return stations.Where(p => p.X >= j.Start - 1e-9 && p.X <= j.End + 1e-9).Select(p => Math.Abs(p.T)).DefaultIfEmpty(0).Max();
    }

    public static List<ShaftJointCheck> Joints(Shaft s, IReadOnlyList<ShaftStation> stations)
    {
        var list = new List<ShaftJointCheck>();
        var d0 = s.Design;
        for (int ji = 0; ji < s.Joints.Count; ji++)
        {
            var j = s.Joints[ji];
            var step = s.Steps[s.StepAt(Math.Clamp(j.Start + j.Length / 2, 0, s.Length - 1e-12))];
            double d = step.Diameter, T = JointTorque(s, j, stations);
            string name = ShaftAnalysis.JointName(j.Kind) + (j.Note.Length > 0 ? $" ({j.Note})" : "");
            switch (j.Kind)
            {
                case JointKind.Keyway:
                {
                    double h = j.KeyHeight > 0 ? j.KeyHeight : ShaftStandards.Key(d / Mm).h * Mm;
                    double lp = j.Cutter == KeywayCutter.EndMill ? j.Length - j.Width : j.Length;
                    double contact = h - j.Depth;
                    int count = Math.Clamp(j.Count, 1, 2);
                    // Две шпонки под 180° из-за неточности пазов передают ≈ 1.5 момента одной.
                    double share = count == 2 ? 1.5 : 1;
                    bool geom = lp > 0 && contact > 0;
                    double crush = geom ? 2 * T / (d * lp * contact * share) : double.PositiveInfinity;
                    double shear = geom ? 2 * T / (d * j.Width * lp * share) : double.PositiveInfinity;
                    bool ok = crush <= d0.AllowableCrush && shear <= d0.AllowableKeyShear;
                    string notes = j.Length > 1.5 * d ? $" Шпонка длиннее 1.5·d ({1.5 * d / Mm:0} мм): нагрузка по длине неравномерна — лучше две шпонки или шлицы." : "";
                    list.Add(new ShaftJointCheck
                    {
                        Name = $"{name}, {j.Width / Mm:0.#}×{h / Mm:0.#}×{j.Length / Mm:0.#}" + (count == 2 ? " ×2" : ""), Kind = j.Kind, Index = ji, X = j.Start, Torque = T,
                        WorkingLength = lp, Crush = crush, AllowableCrush = d0.AllowableCrush, Shear = shear, AllowableShear = d0.AllowableKeyShear, Ok = ok,
                        Detail = !geom ? "Рабочая длина или выступ шпонки (h − t1) не положительны — проверьте размеры."
                            : $"σсм = 2T/(d·lp·(h − t1){(count == 2 ? "·1.5" : "")}), lp = {(j.Cutter == KeywayCutter.EndMill ? "l − b" : "l")} = {lp / Mm:0.#} мм; τср = 2T/(d·b·lp{(count == 2 ? "·1.5" : "")})." +
                              (ok ? "" : count == 1
                                  ? $" Нужна рабочая длина ≥ {2 * T / (d * Math.Min(d0.AllowableCrush * contact, d0.AllowableKeyShear * j.Width)) / Mm:0} мм, две шпонки или шлицы."
                                  : " Перейдите на шлицевое соединение или посадку с натягом.") + notes,
                    });
                    break;
                }
                case JointKind.StraightSpline or JointKind.InvoluteSpline:
                {
                    int z = j.Teeth > 0 ? j.Teeth : ShaftStandards.SplineTeeth(j.Kind, d / Mm);
                    double din = d - 2 * j.Depth, dm = (d + din) / 2;
                    double h = Math.Max(j.Depth * 0.5, j.Depth - 2 * 0.3 * Mm);   // минус фаски зубьев
                    const double psi = 0.75;                                       // неравномерность распределения нагрузки по зубьям
                    double crush = j.Length > 0 && h > 0 ? 2 * T / (psi * z * h * j.Length * dm) : double.PositiveInfinity;
                    // [σ]см: неподвижное — полное, подвижное без нагрузки ≈ 0.35, под нагрузкой ≈ 0.1 (Дунаев, Иванов).
                    double mobility = j.Mobility switch { SplineMobility.SlidingUnloaded => 0.35, SplineMobility.SlidingLoaded => 0.1, _ => 1 };
                    double allowCrush = d0.AllowableCrush * mobility;
                    // Износ (ГОСТ 21425, упрощённо): σ = 2T/(z·h·l·dср) ≤ [σ]изн = σусл(HRC)/(Kизн·Kдолг),
                    // Kизн = 1.4 (неравномерность и смещение), Kдолг = ∛(Nц / 10⁸) по ресурсу, не меньше 0.6.
                    double wear = j.Length > 0 && h > 0 ? 2 * T / (z * h * j.Length * dm) : double.PositiveInfinity;
                    double cycles = d0.Speed > 0 ? d0.RequiredLife * d0.Speed * 60 : 1e8;
                    double kLife = Math.Max(0.6, Math.Cbrt(cycles / 1e8));
                    double kWear = 1.4 * (j.Mobility == SplineMobility.SlidingLoaded ? 1.5 : 1);
                    double allowWear = ShaftStandards.SplineWearPressure(d0.SplineHardness) / (kWear * kLife);
                    bool ok = crush <= allowCrush && wear <= allowWear;
                    string mob = j.Mobility switch { SplineMobility.SlidingUnloaded => "подвижное без нагрузки", SplineMobility.SlidingLoaded => "подвижное под нагрузкой", _ => "неподвижное" };
                    list.Add(new ShaftJointCheck
                    {
                        Name = $"{name}, z = {z}", Kind = j.Kind, Index = ji, X = j.Start, Torque = T, WorkingLength = j.Length,
                        Crush = crush, AllowableCrush = allowCrush, WearPressure = wear, AllowableWear = allowWear, Ok = ok,
                        Detail = $"Соединение {mob}. Смятие: σсм = 2T/(ψ·z·h·l·dср), ψ = 0.75, h = {h / Mm:0.##} мм, dср = {dm / Mm:0.#} мм, [σ]см = {allowCrush / 1e6:0}. " +
                                 $"Износ: σ = {wear / 1e6:0.0} МПа ≤ [σ]изн = σусл/(Kизн·Kдолг) = {ShaftStandards.SplineWearPressure(d0.SplineHardness) / 1e6:0}/({kWear:0.##}·{kLife:0.##}) = {allowWear / 1e6:0.0} МПа " +
                                 $"(HRC {d0.SplineHardness:0}, {cycles:0.#e0} циклов)." +
                                 (ok ? "" : " Увеличьте длину ступицы, твёрдость шлицев или перейдите на больший диаметр."),
                    });
                    break;
                }
                case JointKind.PressFit:
                {
                    double fa = Math.Abs(s.Loads.Where(l => l.X >= j.Start - 1e-9 && l.X <= j.End + 1e-9).Sum(l => l.Fa));
                    double ft = 2 * T / d, force = Math.Sqrt(ft * ft + fa * fa);
                    double p = j.Length > 0 ? d0.FitSafety * force / (Math.PI * d * j.Length * d0.FitFriction) : double.PositiveInfinity;
                    double d2 = j.HubDiameter > d ? j.HubDiameter : 1.6 * d, d1 = step.Bore;
                    double nu = d0.Poisson, e = s.Material.E;
                    double c1 = (1 + Math.Pow(d1 / d, 2)) / (1 - Math.Pow(d1 / d, 2)) - nu;
                    double c2 = (1 + Math.Pow(d / d2, 2)) / (1 - Math.Pow(d / d2, 2)) + nu;
                    double delta = p * d * (c1 + c2) / e;
                    double u = 5.5 * (ShaftStandards.Ra(d0.Finish) + 1.6) * 1e-6;   // смятие микронеровностей (ступица Ra 1.6)
                    double pHub = 0.5 * s.Material.YieldStrength * (1 - Math.Pow(d / d2, 2));
                    double pShaft = 0.5 * s.Material.YieldStrength * (1 - Math.Pow(d1 / d, 2));
                    // Наибольший натяг, при котором ступица и вал остаются упругими (давление ≤ допустимого).
                    double deltaMax = Math.Min(pHub, pShaft) * d * (c1 + c2) / e + u;
                    var fit = FitTables.Select(d, delta + u, deltaMax);
                    bool ok = p <= pHub && fit is not null;
                    string fitText = fit is not null
                        ? $"Посадка {fit.Name}: натяг {fit.Min * 1e6:0}…{fit.Max * 1e6:0} мкм (нужно ≥ {(delta + u) * 1e6:0}, допустимо ≤ {deltaMax * 1e6:0})."
                        : d < 0.01 || d > 0.18 ? $"Диаметр вне таблиц 10…180 мм — подберите посадку с натягом {(delta + u) * 1e6:0}…{deltaMax * 1e6:0} мкм."
                        : $"Нет посадки из ряда H7/p6…H8/u8 с натягом {(delta + u) * 1e6:0}…{deltaMax * 1e6:0} мкм: увеличьте длину ступицы или добавьте шпонку.";
                    list.Add(new ShaftJointCheck
                    {
                        Name = name, Kind = j.Kind, Index = ji, X = j.Start, Torque = T, AxialForce = fa, WorkingLength = j.Length,
                        Pressure = p, Interference = delta, MeasuredInterference = delta + u, HubAllowablePressure = pHub,
                        MaxInterference = deltaMax, Fit = fit, Ok = ok,
                        Detail = fitText + $" p = K·√(Ft² + Fa²)/(π·d·l·f), K = {d0.FitSafety:0.##}, f = {d0.FitFriction:0.###}; δ = p·d·(C1 + C2)/E, ступица ⌀{d2 / Mm:0.#}." +
                                 (p <= pHub ? "" : " Ступица не выдержит такого давления: увеличьте длину или наружный диаметр ступицы, добавьте шпонку."),
                    });
                    break;
                }
            }
        }
        return list;
    }

    /// <summary>
    /// Осевые нагрузки на подшипники. Пара радиально-упорных: осевые составляющие Sᵢ = k·e·Frᵢ и внешняя сила Fa
    /// распределяются по правилу: подшипник, к которому направлена результирующая, нагружен S другого + Fa,
    /// другой — своей S. Иначе — вся внешняя осевая сила на осевую (фиксирующую) опору.
    /// </summary>
    internal static double[] AxialLoads(Shaft s, IReadOnlyList<ShaftReaction> reactions, out double[] induced)
    {
        int n = reactions.Count;
        var a = new double[n];
        induced = new double[n];
        bool pair = n == 2 && s.Bearings.All(b => b.IsAngular);
        if (!pair)
        {
            for (int i = 0; i < n; i++) a[i] = Math.Abs(reactions[i].Ra);
            return a;
        }
        double faExt = s.Loads.Sum(l => l.Fa);                     // вдоль +x
        int left = s.Bearings[0].X <= s.Bearings[1].X ? 0 : 1, right = 1 - left;
        // «Враспор»: правая опора держит вал от смещения вправо (+x); «врастяжку» — левая.
        int plus = s.Design.Arrangement == BearingArrangement.FaceToFace ? right : left, minus = 1 - plus;
        // e у шариковых 12° зависит от осевой нагрузки — уточняем итерациями.
        double ap = 0, am = 0;
        for (int it = 0; it < 6; it++)
        {
            for (int i = 0; i < 2; i++)
            {
                var (e, _, _, _, k) = ShaftStandards.Factors(s.Bearings[i], i == plus ? ap : am);
                induced[i] = k * e * reactions[i].R;
            }
            if (induced[minus] + faExt >= induced[plus]) { am = induced[minus]; ap = induced[minus] + faExt; }
            else { ap = induced[plus]; am = induced[plus] - faExt; }
        }
        a[plus] = ap; a[minus] = am;
        return a;
    }

    public static List<ShaftBearingCheck> Bearings(Shaft s, IReadOnlyList<ShaftReaction> reactions)
    {
        var d0 = s.Design;
        var axial = AxialLoads(s, reactions, out var induced);
        bool pair = reactions.Count == 2 && s.Bearings.All(b => b.IsAngular);
        return reactions.Select(r =>
        {
            var b = s.Bearings[r.Index];
            double fr = r.R, fa = axial[r.Index];
            string name = $"{(char)('A' + r.Index)}" + (b.Designation.Length > 0 ? $" — {b.Designation}" : "");
            var notes = new List<string>();
            var (e, xa, ya, exp, _) = ShaftStandards.Factors(b, fa);
            double x = 1, y = 0;
            if (fa > 0 && (fr <= 0 || fa / fr > e)) { x = xa; y = ya; }
            else if (fa > 0 && b.Kind == BearingKind.SphericalRoller) y = ShaftStandards.SphericalY1(e);
            if (fa > 0 && b.C0 <= 0 && b.Kind is BearingKind.BallRadial or BearingKind.AngularBall12) notes.Add("для осевой силы задайте C0");
            if (ShaftStandards.NoAxial(b.Kind) && fa > 1) notes.Add($"{ShaftStandards.KindName(b.Kind)} подшипник не воспринимает осевую силу — сделайте осевой другую опору");
            if (b.IsAngular && !pair) notes.Add("радиально-упорные подшипники ставят парой — осевые составляющие не учтены");
            if (pair) notes.Add($"S = {induced[r.Index]:0} Н, установка {(d0.Arrangement == BearingArrangement.FaceToFace ? "враспор" : "врастяжку")}");
            bool axialOk = !(ShaftStandards.NoAxial(b.Kind) && fa > 1);
            // Эквивалентная нагрузка по режимам: P = P(наибольшего режима) · Kэ.
            double ke = ShaftAnalysis.EquivalenceFactor(d0, exp);
            double p = (x * fr + y * fa) * d0.BearingLoadFactor * ke;
            if (d0.Modes.Count > 0) notes.Add($"по режимам Kэ = {ke:0.###}");
            double l10 = b.C > 0 && p > 0 ? Math.Pow(b.C / p, exp) : b.C > 0 ? double.PositiveInfinity : double.NaN;
            double lh = d0.Speed > 0 && !double.IsNaN(l10) ? l10 * 1e6 / (60 * d0.Speed) : double.NaN;
            double a1 = ShaftStandards.A1(d0.BearingReliability), a23 = ShaftStandards.A23(b.Kind, d0.BearingConditions);
            double lhAdj = double.IsNaN(lh) ? double.NaN : a1 * a23 * lh;
            // Статика: при перегрузке Kп (пуск, удар) — P0 = max(Fr, X0·Fr + Y0·Fa), s0 = C0/P0.
            double peak = d0.PeakFactor;
            var (x0, y0) = ShaftStandards.StaticFactors(b);
            double p0 = peak * Math.Max(fr, x0 * fr + y0 * fa);
            double s0 = b.C0 > 0 && p0 > 0 ? b.C0 / p0 : double.PositiveInfinity;
            if (s0 < d0.BearingStaticSafety) notes.Add($"статическая грузоподъёмность мала: s0 = {s0:0.##} < {d0.BearingStaticSafety:0.##}");
            if (a1 != 1 || a23 != 1) notes.Add($"Lnah = a1·a23·Lh, a1 = {a1:0.##}, a23 = {a23:0.##}");
            var fits = ShaftStandards.RingFits(p, b.C, s.DiameterAt(Math.Clamp(s.Bearings[r.Index].X, 0, s.Length - 1e-12)) * 1e3);
            if (b.C <= 0) notes.Add("задайте C — ресурс не считается");
            else if (d0.Speed <= 0) notes.Add("задайте частоту вращения — ресурс в часах не считается");
            return new ShaftBearingCheck
            {
                Index = r.Index, Name = name, Kind = b.Kind, Fr = fr, Fa = fa, Induced = induced[r.Index], E = e, X = x, Y = y, P = p, C = b.C,
                L10 = l10, Lh = lh, RequiredLh = d0.RequiredLife, AxialOk = axialOk, Slope = r.Slope, AllowableSlope = ShaftStandards.AllowableSlope(b.Kind),
                LhAdjusted = lhAdj, A1 = a1, A23 = a23, P0 = p0, S0 = s0, RequiredS0 = d0.BearingStaticSafety, ShaftFit = fits.shaft, HousingFit = fits.housing,
                Note = string.Join("; ", notes),
            };
        }).ToList();
    }

    public static ShaftStiffness Stiffness(Shaft s, IReadOnlyList<ShaftStation> stations, double? criticalSpeed)
    {
        var d0 = s.Design;
        var checks = new List<ShaftDeflectionCheck>();
        var bx = s.Bearings.Select(b => b.X).OrderBy(x => x).ToList();
        for (int i = 0; i + 1 < bx.Count; i++)
        {
            var span = stations.Where(p => p.X >= bx[i] - 1e-9 && p.X <= bx[i + 1] + 1e-9).ToList();
            if (span.Count == 0) continue;
            var worst = span.MaxBy(p => p.W);
            checks.Add(new ShaftDeflectionCheck($"Пролёт {bx[i] / Mm:0.#}…{bx[i + 1] / Mm:0.#} мм", worst.X, worst.W, d0.DeflectionRatio * (bx[i + 1] - bx[i])));
        }
        foreach (var l in s.Loads.Where(l => l.Module > 0))
        {
            var at = stations.MinBy(p => Math.Abs(p.X - l.X));
            checks.Add(new ShaftDeflectionCheck($"Под колесом{(l.Note.Length > 0 ? " «" + l.Note + "»" : "")} (m = {l.Module / Mm:0.##})", l.X, at.W, 0.01 * l.Module));
        }

        double g = s.Material.E / (2 * (1 + d0.Poisson));
        double rate = stations.Max(p =>
        {
            var st = s.Steps[s.StepAt(Math.Min(p.X, s.Length - 1e-12))];
            double ip = Math.PI * (Math.Pow(st.Diameter, 4) - Math.Pow(st.Bore, 4)) / 32;
            return Math.Abs(p.T) / (g * ip);
        });
        double total = stations.Max(p => p.Phi) - stations.Min(p => p.Phi);
        return new ShaftStiffness
        {
            Deflections = checks, TwistRate = rate, AllowableTwist = d0.AllowableTwist, TotalTwist = total,
            CriticalSpeed = criticalSpeed, Speed = d0.Speed,
        };
    }

    /// <summary>
    /// Первая критическая частота по Рэлею: ω² = g·Σm·y / Σm·y², где y — прогиб от собственного веса вала и масс деталей
    /// (опоры жёсткие — частота получается с запасом вверх).
    /// </summary>
    public static double? CriticalSpeed(Shaft s, IReadOnlyList<(double x, double y)> gravityDeflection)
    {
        if (gravityDeflection.Count < 2) return null;
        double rho = Math.Max(s.Material.Density, 0);   // без плотности — только массы деталей
        double num = 0, den = 0;
        for (int i = 0; i + 1 < gravityDeflection.Count; i++)
        {
            var (x0, y0) = gravityDeflection[i]; var (x1, y1) = gravityDeflection[i + 1];
            double dx = x1 - x0;
            if (dx <= 0) continue;
            var st = s.Steps[s.StepAt(Math.Min((x0 + x1) / 2, s.Length - 1e-12))];
            double m = rho * Math.PI * (st.Diameter * st.Diameter - st.Bore * st.Bore) / 4 * dx;
            double y = Math.Abs(y0 + y1) / 2;
            num += m * y; den += m * y * y;
        }
        foreach (var l in s.Loads.Where(l => l.Mass > 0))
        {
            double y = Math.Abs(gravityDeflection.MinBy(p => Math.Abs(p.x - l.X)).y);
            num += l.Mass * y; den += l.Mass * y * y;
        }
        if (den <= 0) return null;
        double omega = Math.Sqrt(9.81 * num / den);
        return omega * 60 / (2 * Math.PI);
    }
}
