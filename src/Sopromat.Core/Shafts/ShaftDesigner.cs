namespace Sopromat.Core.Shafts;

/// <summary>Предложение для ступени: текущий, требуемый по прочности и предлагаемый (стандартный) диаметры, м.</summary>
public sealed record StepProposal(int Index, double Current, double Required, double Proposed, string Reason);

/// <summary>Предложение для опоры: подшипник из каталога и его ресурс, ч (NaN — частота вращения не задана).</summary>
public sealed record BearingProposal(int Index, BearingSize? Size, double Life, string Reason);

public sealed record ShaftProposal(IReadOnlyList<StepProposal> Steps, IReadOnlyList<BearingProposal> Bearings, double AllowBending, double AllowTorsion);

/// <summary>
/// Проектировочный расчёт вала: по нагрузкам и раскладке ступеней (длины, опоры, детали) — диаметры ступеней.
/// <list type="bullet">
/// <item>по эквивалентному моменту Mэкв = √(M² + 0.75·T²): d ≥ ∛(32·Mэкв / (π·[σ]и)), [σ]и = σ−1 / (2·[S]);</item>
/// <item>по кручению с пониженным допускаемым напряжением: d ≥ ∛(16·T / (π·[τ])), [τ] = 20…30 МПа;</item>
/// <item>под шпонку и шлицы — +10 %; округление до ряда Ra40 ГОСТ 6636, посадочные места подшипников — кратно 5 мм;</item>
/// <item>заплечики сохраняются: высота 2…3.5 мм по диаметру; посадки одинаковых подшипников — одного диаметра;</item>
/// <item>подшипники того же типа — наименьший из каталога с ресурсом не меньше требуемого.</item>
/// </list>
/// Результат — отправная точка: после применения вал проверяется полным расчётом.
/// </summary>
public static class ShaftDesigner
{
    private const double Mm = 1e-3;

    /// <summary>Нормальные линейные размеры, ряд Ra40 (ГОСТ 6636), мм.</summary>
    public static readonly double[] Ra40 =
    {
        10, 10.5, 11, 11.5, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 24, 25, 26, 28, 30, 32, 34, 36, 38, 40, 42, 45, 48, 50,
        53, 56, 60, 63, 67, 71, 75, 80, 85, 90, 95, 100, 105, 110, 120, 125, 130, 140, 150, 160, 170, 180, 190, 200, 210, 220, 240, 250,
    };

    public static double RoundUp(double dmm) => Ra40.Cast<double?>().FirstOrDefault(v => v >= dmm - 1e-9) ?? Math.Ceiling(dmm / 10) * 10;
    private static double RoundUp5(double dmm) => Math.Max(20, Math.Ceiling(dmm / 5 - 1e-9) * 5);

    public static ShaftProposal Propose(Shaft shaft, double allowTorsion = 25e6)
    {
        var r = ShaftAnalysis.Run(shaft);
        double allowBend = r.SigmaMinus1 / (2 * shaft.Design.FatigueSafety);
        int n = shaft.Steps.Count;
        var req = new double[n];
        var reasons = new string[n];
        var seat = new bool[n];
        for (int i = 0; i < n; i++)
        {
            double a = shaft.StepStart(i), b = a + shaft.Steps[i].Length;
            var inside = r.Stations.Where(p => p.X >= a - 1e-9 && p.X <= b + 1e-9).ToList();
            double meq = inside.Select(p => Math.Sqrt(p.M * p.M + 0.75 * p.T * p.T)).DefaultIfEmpty(0).Max();
            double tmax = inside.Select(p => Math.Abs(p.T)).DefaultIfEmpty(0).Max();
            double dBend = Math.Cbrt(32 * meq / (Math.PI * allowBend)), dTors = Math.Cbrt(16 * tmax / (Math.PI * allowTorsion));
            // Жёсткость при кручении: φ0 = T/(G·Ip) ≤ [φ0] — с тем же G = E/(2(1 + ν)), что и проверка вала.
            double g = shaft.Material.E / (2 * (1 + shaft.Design.Poisson));
            double dTwist = tmax > 0 ? Math.Pow(32 * tmax / (Math.PI * g * shaft.Design.AllowableTwist), 0.25) : 0;
            double d = Math.Max(dBend, Math.Max(dTors, dTwist));
            reasons[i] = d <= 0 ? "нагрузки нет" : dTwist >= Math.Max(dBend, dTors) ? $"жёсткость при кручении, T = {tmax:0} Н·м"
                : dTors >= dBend ? $"кручение, T = {tmax:0} Н·м" : $"Mэкв = {meq:0} Н·м";
            bool weakened = shaft.Joints.Any(j => j.Kind is JointKind.Keyway or JointKind.StraightSpline or JointKind.InvoluteSpline &&
                                                  j.Start < b - 1e-9 && j.End > a + 1e-9);
            if (weakened) { d *= 1.1; reasons[i] += ", паз/шлицы +10 %"; }
            seat[i] = shaft.Bearings.Any(br => br.X >= a - 1e-9 && br.X <= b + 1e-9);
            if (seat[i]) reasons[i] += ", под подшипник";
            req[i] = d;
        }

        // Стандартные диаметры и заплечики по исходной форме вала.
        var prop = req.Select((d, i) => seat[i] ? RoundUp5(d / Mm) : RoundUp(Math.Max(d / Mm, 10))).ToArray();
        // Высота заплечика (буртика) — по диаметру ступени: 2…3.5 мм (упор подшипника, ступицы).
        static double Shoulder(double dmm) => dmm < 30 ? 2 : dmm < 50 ? 2.5 : dmm < 80 ? 3 : 3.5;
        for (int pass = 0; pass < 4; pass++)
        {
            for (int i = 0; i + 1 < n; i++)
                if (shaft.Steps[i + 1].Diameter > shaft.Steps[i].Diameter + 1e-9 && prop[i + 1] < prop[i] + 2 * Shoulder(prop[i]))
                    prop[i + 1] = Fit(prop[i] + 2 * Shoulder(prop[i]), seat[i + 1]);
            for (int i = n - 1; i > 0; i--)
                if (shaft.Steps[i - 1].Diameter > shaft.Steps[i].Diameter + 1e-9 && prop[i - 1] < prop[i] + 2 * Shoulder(prop[i]))
                    prop[i - 1] = Fit(prop[i] + 2 * Shoulder(prop[i]), seat[i - 1]);
            for (int i = 0; i + 1 < n; i++)   // равные соседние ступени остаются равными
                if (Math.Abs(shaft.Steps[i + 1].Diameter - shaft.Steps[i].Diameter) < 1e-9) prop[i] = prop[i + 1] = Math.Max(prop[i], prop[i + 1]);
            // Посадочные места одинаковых подшипников (одного исходного диаметра) — одинаковые.
            for (int i = 0; i < n; i++)
                for (int k = i + 1; k < n; k++)
                    if (seat[i] && seat[k] && Math.Abs(shaft.Steps[i].Diameter - shaft.Steps[k].Diameter) < 1e-9)
                        prop[i] = prop[k] = Math.Max(prop[i], prop[k]);
        }
        static double Fit(double dmm, bool bearingSeat) => bearingSeat ? RoundUp5(dmm) : RoundUp(dmm);

        var steps = Enumerable.Range(0, n).Select(i => new StepProposal(i, shaft.Steps[i].Diameter, req[i], prop[i] * Mm, reasons[i])).ToList();

        // Подшипники: тот же тип, внутренний диаметр — предлагаемый диаметр ступени; наименьший по C с ресурсом ≥ [Lh].
        var bearings = new List<BearingProposal>();
        for (int k = 0; k < shaft.Bearings.Count; k++)
        {
            var b = shaft.Bearings[k];
            int step = shaft.StepAt(Math.Min(b.X, shaft.Length - 1e-12));
            double dmm = prop[step];
            var check = r.Bearings.FirstOrDefault(c => c.Index == k);
            var candidates = ShaftStandards.Bearings.Where(s => s.Kind == b.Kind && Math.Abs(s.D - dmm) < 0.01).OrderBy(s => s.C).ToList();
            if (candidates.Count == 0)
            {
                bearings.Add(new BearingProposal(k, null, double.NaN, $"в каталоге нет «{ShaftStandards.KindName(b.Kind)}» для d = {dmm:0} мм"));
                continue;
            }
            double p = check?.P ?? 0, exp = b.Kind is BearingKind.BallRadial or BearingKind.AngularBall12 or BearingKind.AngularBall26 ? 3 : 10.0 / 3;
            double Life(BearingSize sz) => shaft.Design.Speed > 0 && p > 0 ? Math.Pow(sz.C / p, exp) * 1e6 / (60 * shaft.Design.Speed) : double.NaN;
            var pick = candidates.FirstOrDefault(c => !(Life(c) < shaft.Design.RequiredLife)) ?? candidates[^1];
            double life = Life(pick);
            bearings.Add(new BearingProposal(k, pick, life,
                double.IsNaN(life) ? "частота вращения не задана — взят лёгкий" : life >= shaft.Design.RequiredLife ? "ресурс достаточен" : "ресурс меньше требуемого даже у самого тяжёлого"));
        }
        return new ShaftProposal(steps, bearings, allowBend, allowTorsion);
    }

    /// <summary>
    /// Применить предложение: диаметры ступеней, подшипники из каталога, шпонки по ГОСТ 23360 для новых диаметров
    /// (длина шпонки сохраняется), глубина шлицев — в той же доле диаметра.
    /// </summary>
    public static void Apply(Shaft shaft, ShaftProposal proposal)
    {
        var old = shaft.Steps.Select(s => s.Diameter).ToArray();
        foreach (var s in proposal.Steps) shaft.Steps[s.Index].Diameter = s.Proposed;
        foreach (var b in proposal.Bearings.Where(b => b.Size is not null))
        {
            var t = shaft.Bearings[b.Index]; var sz = b.Size!;
            t.Designation = sz.Designation; t.Kind = sz.Kind; t.C = sz.C; t.C0 = sz.C0; t.E = sz.E; t.Y = sz.Y;
        }
        for (int i = 0; i < shaft.Joints.Count; i++)
        {
            var j = shaft.Joints[i];
            int step = shaft.StepAt(Math.Clamp(j.Start + j.Length / 2, 0, shaft.Length - 1e-12));
            double d = shaft.Steps[step].Diameter;
            if (j.Kind == JointKind.Keyway)
            {
                // Шпонка нового сечения длиннее: рабочая длина lр = l − b, а b растёт с диаметром. Длина — не меньше
                // прежней и до 1.5·d, но в пределах ступени (по 2 мм от краёв). Раньше длина сохранялась, и на ⌀60
                // шпонка 18 мм при l = 30 мм работала на 12 мм — смятие в 3…4 раза выше допускаемого.
                var (bw, _, t1) = ShaftStandards.Key(d / Mm);
                double a = shaft.StepStart(step), len = shaft.Steps[step].Length, room = len - 4 * Mm;
                double target = Math.Ceiling(1.5 * d / Mm / 2) * 2 * Mm;
                if (j.Length >= room || target <= j.Length) { shaft.Joints[i] = j with { Width = bw * Mm, Depth = t1 * Mm, KeyHeight = 0 }; continue; }
                double l = Math.Min(target, room), center = j.Start + j.Length / 2;
                double lo = a + 2 * Mm, hi = Math.Max(lo, a + len - 2 * Mm - l);   // при l = room границы равны (с точностью округления)
                double start = Math.Clamp(center - l / 2, lo, hi);
                shaft.Joints[i] = j with { Width = bw * Mm, Depth = t1 * Mm, KeyHeight = 0, Start = start, Length = l };
            }
            else if (j.Kind is JointKind.StraightSpline or JointKind.InvoluteSpline or JointKind.RingGroove && old[step] > 0)
                shaft.Joints[i] = j with { Depth = j.Depth * d / old[step] };
        }
    }
}
