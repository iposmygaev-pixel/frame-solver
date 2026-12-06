using Sopromat.Core.Analysis;
using Sopromat.Core.Machine;
using Sopromat.Core.Model;
using Sopromat.Core.Shafts;

namespace Sopromat.Core.Reducers;

/// <summary>Компоновка валов редуктора по умолчанию: диаметры концов, подшипники, ступени, шпонки.</summary>
public static partial class ReducerAnalysis
{
    /// <summary>
    /// Наименьший диаметр конца вала: по прочности при кручении d ≥ ∛(T/(0.2·[τ])), [τ] = 20 МПа,
    /// и по жёсткости φ0 ≤ 1 °/м: d ≥ ⁴√(32·T/(π·G·[φ0])); по ряду Ra40.
    /// </summary>
    public static double EndDiameter(double t)
    {
        double strength = Math.Cbrt(t / (0.2 * 20e6));
        // G — как в проверке вала: E/(2·(1 + ν)) для стали (E = 2·10¹¹ Па, ν = 0.3) = 7.69·10¹⁰ Па. С G = 8·10¹⁰
        // подобранный конец закручивался на 1.01…1.04 °/м и не проходил собственную проверку.
        double g = 2e11 / (2 * (1 + new ShaftDesign().Poisson));
        double stiffness = Math.Pow(32 * t / (Math.PI * g * new ShaftDesign().AllowableTwist), 0.25);
        return ShaftDesigner.RoundUp(Math.Max(16, Math.Max(strength, stiffness) * 1e3)) * 1e-3;
    }

    /// <summary>
    /// Подшипники на диаметр d (мм) от лёгкой серии к тяжёлой: шариковые 200, 300, 400 или (для валов конических
    /// и червячных передач — большая осевая сила) конические роликовые 7200, если есть на этот диаметр.
    /// </summary>
    private static List<BearingSize> Series(double dmm, bool tapered)
    {
        if (tapered)
        {
            var t = ShaftStandards.BearingsFor(dmm).Where(b => b.Kind == BearingKind.TaperedRoller).OrderBy(b => b.Designation).ToList();
            if (t.Count > 0) return t;
        }
        return ShaftStandards.BearingsFor(dmm).Where(b => b.Kind == BearingKind.BallRadial && !b.Designation.StartsWith('1'))
            .OrderBy(b => b.Designation[0]).ToList();
    }

    /// <summary>
    /// Валы по умолчанию по кинематике и размерам колёс. Входной и выходной — консольный конец под муфту, подшипник,
    /// колесо, буртик, подшипник; промежуточные — подшипник, колесо, буртик, шестерня, подшипник. Коническая шестерня —
    /// консольно за двумя близкими опорами; червяк — заодно с валом, опоры на расстоянии ≈ 0.9·d2. Шпонки по ГОСТ 23360,
    /// подшипники — шариковые 200 или конические 7200 (валы конических и червячных передач), при нехватке ресурса —
    /// следующая серия. Положения колёс и муфт в редукторе обновляются.
    /// </summary>
    /// <summary>Длина ступицы колеса не меньше 1.2·d вала (Дунаев: lст = 0.8…1.5·d) — иначе шпонка коротка для момента.</summary>
    private static double HubLength(double d) => Math.Ceiling(1.2 * d * 1e3 / 2) * 2 * 1e-3;

    public static void CreateShafts(Reducer r)
    {
        var (kin, gears) = Gears(r);
        const double mm = 1e-3;
        r.Shafts.Clear();
        var tapered = new bool[r.Stages.Count + 1];
        for (int i = 0; i <= r.Stages.Count; i++)
        {
            bool first = i == 0, last = i == r.Stages.Count;
            StageResult? wheelStage = i > 0 ? gears[i - 1] : null, pinionStage = i < r.Stages.Count ? gears[i] : null;
            tapered[i] = wheelStage?.Kind is StageKind.Bevel or StageKind.Worm || pinionStage?.Kind is StageKind.Bevel or StageKind.Worm;
            double dEnd = EndDiameter(kin[i].T);
            double dB = Math.Max(20, Math.Ceiling((dEnd / mm + 4) / 5) * 5) * mm;                 // под подшипник — кратно 5
            var bearing = Series(dB / mm, tapered[i]).FirstOrDefault();
            double bw = (bearing?.B ?? 0.4 * dB / mm) * mm;
            double dG = ShaftDesigner.RoundUp(dB / mm + 5) * mm, dC = ShaftDesigner.RoundUp(dG / mm + 8) * mm;
            var s = new Shaft
            {
                Name = first ? "Входной вал" : last ? "Выходной вал" : $"Промежуточный вал {i}",
                Material = new Material(1, "Сталь 45 (улучшение)", 2e11, 540e6, 780e6, 7850),
            };
            var steps = new List<ShaftStep>();
            void Step(double len, double d) => steps.Add(new ShaftStep(len, d) { FilletRight = 1.5 * mm, ChamferLeft = steps.Count == 0 ? 1 * mm : 0 });
            double x = 0;
            double Mid(double len) => x + len / 2;
            void Joint(double start, double len, double d)
            {
                var (kb, kh, t1) = ShaftStandards.Key(d / mm);
                double l = Math.Max(len - 8 * mm, 10 * mm);
                s.Joints.Add(new ShaftJoint { Kind = JointKind.Keyway, Start = start + (len - l) / 2, Length = l, Width = kb * mm, Depth = t1 * mm, KeyHeight = kh * mm });
            }
            var bearingXs = new List<double>();
            void Bearing(double len, bool atEnd) { Step(len, dB); bearingXs.Add(atEnd ? x + len - bw / 2 : x + bw / 2); x += len; }
            // Ведущий элемент ступени i на этом валу: шестерня под шпонку или червяк заодно с валом.
            void PinionPart()
            {
                var g = pinionStage!;
                if (g.Kind == StageKind.Worm)
                {
                    double gap = Math.Max(10 * mm, (0.9 * g.D2 * mm - g.B1 * mm) / 2 - bw);
                    double df1 = Math.Max(dB, (g.D1 - 2.4 * g.Module) * mm);
                    Step(gap, dG); x += gap;
                    Step(g.B1 * mm, df1); r.Stages[i].PinionX = Mid(g.B1 * mm); x += g.B1 * mm;
                    Step(gap, dG); x += gap;
                }
                else
                {
                    double lP = Math.Max(g.B1 * mm + 10 * mm, HubLength(dG));
                    Step(lP, dG); Joint(x, lP, dG); r.Stages[i].PinionX = Mid(lP); x += lP;
                }
            }
            void WheelPart()
            {
                double lW = Math.Max(wheelStage!.B2 * mm + 10 * mm, HubLength(dG));
                Step(lW, dG); Joint(x, lW, dG); r.Stages[i - 1].WheelX = Mid(lW); x += lW;
            }

            if (first || last)
            {
                double lEnd = Math.Round(1.5 * dEnd / mm) * mm;
                Step(lEnd, dEnd); Joint(x, lEnd, dEnd);
                if (first) r.InputX = Mid(lEnd); else r.OutputX = Mid(lEnd);
                x += lEnd;
                if (first && pinionStage!.Kind == StageKind.Bevel)
                {
                    // Консольная коническая шестерня: две опоры на расстоянии ≈ 2.5·dB, шестерня — за правой.
                    Bearing(bw + 20 * mm, atEnd: true);
                    Step(Math.Max(1.5 * dB, 2.5 * dB - bw), dG); x += Math.Max(1.5 * dB, 2.5 * dB - bw);
                    Bearing(bw + 5 * mm, atEnd: false);
                    Step(10 * mm, dC); x += 10 * mm;
                    PinionPart();
                }
                else if (first)
                {
                    Bearing(bw + 20 * mm, atEnd: true);   // уплотнение и подшипник
                    PinionPart();
                    if (pinionStage!.Kind != StageKind.Worm) { Step(10 * mm, dC); x += 10 * mm; }
                    Bearing(bw + 5 * mm, atEnd: true);
                }
                else
                {
                    Bearing(bw + 20 * mm, atEnd: true);
                    WheelPart();
                    Step(10 * mm, dC); x += 10 * mm;
                    Bearing(bw + 5 * mm, atEnd: true);
                }
            }
            else
            {
                Bearing(bw + 5 * mm, atEnd: false);
                WheelPart();
                Step(10 * mm, dC); x += 10 * mm;
                PinionPart();
                Bearing(bw + 5 * mm, atEnd: true);
            }
            s.Steps = steps;
            s.Steps[^1].FilletRight = 0;
            foreach (var (bx, k) in bearingXs.Select((v, k) => (v, k)))
                s.Bearings.Add(new ShaftBearing
                {
                    X = bx, Axial = k == 0, Designation = bearing?.Designation ?? "", Kind = bearing?.Kind ?? BearingKind.BallRadial,
                    C = bearing?.C ?? 0, C0 = bearing?.C0 ?? 0, E = bearing?.E ?? 0, Y = bearing?.Y ?? 0,
                });
            r.Shafts.Add(s);
        }

        // Ресурс подшипников: при нехватке — следующая, более тяжёлая серия того же диаметра,
        // а если серии кончились — посадочный диаметр под подшипник больше на 5 мм.
        // Ресурс подшипников и шпонки: до 20 шагов (серия → диаметр +5 мм; одна шпонка → две).
        for (int pass = 0; pass < 20; pass++)
        {
            var res = Run(r);
            bool changed = false;
            for (int i = 0; i < r.Shafts.Count; i++)
            {
                if (res.Shafts[i] is not { } sr) continue;
                var shaft = r.Shafts[i];
                foreach (var bc in sr.Bearings.Where(b => !b.LifeOk))
                {
                    var b = shaft.Bearings[bc.Index];
                    int step = shaft.StepAt(Math.Clamp(b.X, 0, shaft.Length - 1e-12));
                    double d = shaft.Steps[step].Diameter / mm;
                    var series = Series(d, tapered[i]);
                    int k = series.FindIndex(x => x.Designation == b.Designation);
                    BearingSize? next = k >= 0 && k + 1 < series.Count ? series[k + 1] : null;
                    if (next is null && d + 5 <= 100)
                    {
                        next = Series(d + 5, tapered[i]).FirstOrDefault();
                        if (next is not null) shaft.Steps[step].Diameter = (d + 5) * mm;
                    }
                    if (next is null) continue;
                    b.Designation = next.Designation; b.Kind = next.Kind; b.C = next.C; b.C0 = next.C0; b.E = next.E; b.Y = next.Y;
                    changed = true;
                }
            }
            for (int i = 0; i < r.Shafts.Count; i++)
                if (res.Shafts[i] is { } sr)
                    foreach (var jc in sr.Joints.Where(j => !j.Ok))
                        if (r.Shafts[i].Joints.ElementAtOrDefault(jc.Index) is { Kind: JointKind.Keyway, Count: 1 } j) { j.Count = 2; changed = true; }
            if (!changed) break;
        }
    }
}
