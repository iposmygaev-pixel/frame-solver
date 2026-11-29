using Sopromat.Core.Analysis;
using Sopromat.Core.Machine;
using Sopromat.Core.Model;
using Sopromat.Core.Shafts;

namespace Sopromat.Core.Reducers;

/// <summary>Ступень редуктора — цилиндрическая передача: параметры (как в <see cref="GearInput"/>) и места колёс на валах.</summary>
public sealed record ReducerStage
{
    public double U { get; set; } = 4;
    public double Beta { get; set; }
    public double PsiBa { get; set; } = 0.315;
    public GearMaterial Pinion { get; set; } = new(GearTreatment.Improvement, 280);
    public GearMaterial Wheel { get; set; } = new(GearTreatment.Improvement, 250);
    public GearPlacement Placement { get; set; } = GearPlacement.Symmetric;
    /// <summary>Заданная геометрия (проверочный расчёт); 0 — подобрать.</summary>
    public double Module { get; set; }
    public int Z1 { get; set; }
    public int Z2 { get; set; }
    public double Width { get; set; }
    public double X1 { get; set; }
    public double X2 { get; set; }
    /// <summary>Положение середины шестерни на ведущем валу и колеса на ведомом, м от левого торца вала.</summary>
    public double PinionX { get; set; }
    public double WheelX { get; set; }
    /// <summary>Направление осевой силы на шестерне: +1 — вправо (+x), −1 — влево (по направлению зуба и вращения).</summary>
    public int AxialSign { get; set; } = 1;

    public GearInput Input(double t1, double n1, double life, double ka) => new()
    {
        T1 = t1, N1 = n1, U = U, Life = life, KA = ka, Beta = Beta, PsiBa = PsiBa, Pinion = Pinion, Wheel = Wheel, Placement = Placement,
        Module = Module, Z1 = Z1, Z2 = Z2, Width = Width, X1 = X1, X2 = X2,
    };
}

/// <summary>
/// Цилиндрический редуктор: входной момент и частота, ступени-передачи, валы (на один больше ступеней).
/// Нагрузки валов от передач и муфт формируются автоматически (подпись «[авто]»); геометрия валов — своя у каждого.
/// </summary>
public sealed class Reducer
{
    public string Name { get; set; } = "Редуктор";
    /// <summary>Момент на входном валу, Н·м, и его частота вращения, об/мин.</summary>
    public double T1 { get; set; } = 120;
    public double N1 { get; set; } = 960;
    public double Life { get; set; } = 15000;
    public double KA { get; set; } = 1;
    /// <summary>КПД пары подшипников и зацепления (на ступень).</summary>
    public double StageEfficiency { get; set; } = 0.97;
    /// <summary>Входной и выходной концы — с муфтой (консольная сила от несоосности); иначе шкив/звёздочка задаются вручную.</summary>
    public bool InputCoupling { get; set; } = true;
    public bool OutputCoupling { get; set; } = true;
    /// <summary>Положения середины входного и выходного концов (муфты), м от левого торца своих валов.</summary>
    public double InputX { get; set; }
    public double OutputX { get; set; }
    public List<ReducerStage> Stages { get; set; } = new();
    public List<Shaft> Shafts { get; set; } = new();

    public Reducer Clone() => new()
    {
        Name = Name, T1 = T1, N1 = N1, Life = Life, KA = KA, StageEfficiency = StageEfficiency,
        InputCoupling = InputCoupling, OutputCoupling = OutputCoupling, InputX = InputX, OutputX = OutputX,
        Stages = Stages.Select(s => s with { }).ToList(), Shafts = Shafts.Select(s => s.Clone()).ToList(),
    };
}

/// <summary>Кинематика вала: момент, частота, мощность.</summary>
public sealed record ShaftKinematics(int Index, double T, double N)
{
    public double Power => T * N * Math.PI / 30;
}

/// <summary>Результат расчёта редуктора: кинематика, передачи, валы (результат или ошибка каждого).</summary>
public sealed class ReducerResult
{
    public required IReadOnlyList<ShaftKinematics> Kinematics { get; init; }
    public required IReadOnlyList<GearResult> Gears { get; init; }
    /// <summary>Валы с автоматическими нагрузками — то, что считалось.</summary>
    public required IReadOnlyList<Shaft> LoadedShafts { get; init; }
    public required IReadOnlyList<ShaftResult?> Shafts { get; init; }
    public required IReadOnlyList<string?> ShaftErrors { get; init; }
    public double TotalRatio => Gears.Aggregate(1.0, (p, g) => p * g.U);
    public double Efficiency => Kinematics[^1].Power / Kinematics[0].Power;
    public bool GearsOk => Gears.All(g => g.Ok);
    public bool ShaftsOk => Shafts.All(s => s is { AllOk: true });
    public bool AllOk => GearsOk && ShaftsOk;
}

public static class ReducerAnalysis
{
    public const string AutoTag = "[авто]";

    public static void Validate(Reducer r)
    {
        var e = new List<string>();
        if (!(r.T1 > 0) || !double.IsFinite(r.T1)) e.Add("Момент на входном валу должен быть положительным.");
        if (!(r.N1 > 0)) e.Add("Частота вращения входного вала должна быть положительной.");
        if (r.Stages.Count == 0) e.Add("Нет ни одной ступени.");
        if (r.Stages.Count > 3) e.Add("Не больше трёх ступеней.");
        if (r.Shafts.Count != r.Stages.Count + 1) e.Add($"Валов должно быть на один больше ступеней: {r.Stages.Count + 1}.");
        if (!(r.StageEfficiency > 0.5 && r.StageEfficiency <= 1)) e.Add("КПД ступени — от 0.5 до 1.");
        for (int k = 0; k < r.Stages.Count && k + 1 < r.Shafts.Count; k++)
        {
            var st = r.Stages[k];
            if (st.PinionX < 0 || st.PinionX > r.Shafts[k].Length) e.Add($"Ступень {k + 1}: шестерня вне вала {k + 1}.");
            if (st.WheelX < 0 || st.WheelX > r.Shafts[k + 1].Length) e.Add($"Ступень {k + 1}: колесо вне вала {k + 2}.");
        }
        if (r.Shafts.Count > 0 && (r.InputX < 0 || r.InputX > r.Shafts[0].Length)) e.Add("Входной конец вне вала 1.");
        if (r.Shafts.Count > 0 && (r.OutputX < 0 || r.OutputX > r.Shafts[^1].Length)) e.Add("Выходной конец вне последнего вала.");
        if (e.Count > 0) throw new ModelValidationException(e);
    }

    /// <summary>Передачи всех ступеней и кинематика (без валов) — нужны и для создания валов по умолчанию.</summary>
    public static (List<ShaftKinematics> kin, List<GearResult> gears) Gears(Reducer r)
    {
        var kin = new List<ShaftKinematics> { new(0, r.T1, r.N1) };
        var gears = new List<GearResult>();
        for (int k = 0; k < r.Stages.Count; k++)
        {
            var g = Machine.Gears.Run(r.Stages[k].Input(kin[k].T, kin[k].N, r.Life, r.KA));
            gears.Add(g);
            kin.Add(new ShaftKinematics(k + 1, kin[k].T * g.U * r.StageEfficiency, kin[k].N / g.U));
        }
        return (kin, gears);
    }

    /// <summary>Масса колеса, кг (сплошной диск d × b, сталь, с облегчением 0.7 у колёс).</summary>
    private static double GearMass(double d, double b, bool wheel) => 7850 * Math.PI / 4 * Math.Pow(d * 1e-3, 2) * b * 1e-3 * (wheel ? 0.7 : 1);

    public static ReducerResult Run(Reducer r)
    {
        Validate(r);
        var (kin, gears) = Gears(r);
        var loaded = new List<Shaft>();
        var results = new List<ShaftResult?>();
        var errors = new List<string?>();
        for (int i = 0; i < r.Shafts.Count; i++)
        {
            var s = r.Shafts[i].Clone();
            s.Loads.RemoveAll(l => l.Note.StartsWith(AutoTag));
            s.Design = s.Design with { Speed = kin[i].N, RequiredLife = r.Life };
            double t = kin[i].T;
            if (i == 0)
            {
                var input = new ShaftLoad { X = r.InputX, T = t, Note = AutoTag + " вход" };
                if (r.InputCoupling) (input.Fv, input.Fh) = (-ShaftGearing.Coupling(t, lowSpeed: false), 0);
                s.Loads.Add(input);
            }
            if (i > 0)
            {
                // Колесо ступени i−1: окружная сила по вращению (+), радиальная — к оси колеса (вниз), осевая — против шестерни.
                var st = r.Stages[i - 1]; var g = gears[i - 1];
                double fa = -st.AxialSign * g.Fa;
                s.Loads.Add(new ShaftLoad
                {
                    X = st.WheelX, T = t, Fh = g.Ft, Fv = -g.Fr, Fa = fa, Mv = fa * g.D2 / 2 * 1e-3,
                    Mass = GearMass(g.D2, g.B2, wheel: true), Module = g.Module * 1e-3, Note = AutoTag + $" колесо {i}",
                });
            }
            if (i < r.Stages.Count)
            {
                // Шестерня ступени i: окружная сила против вращения (−), радиальная — от колеса (вверх).
                var st = r.Stages[i]; var g = gears[i];
                double fa = st.AxialSign * g.Fa;
                s.Loads.Add(new ShaftLoad
                {
                    X = st.PinionX, T = -t, Fh = -g.Ft, Fv = g.Fr, Fa = fa, Mv = fa * g.D1 / 2 * 1e-3,
                    Mass = GearMass(g.D1, g.B1, wheel: false), Module = g.Module * 1e-3, Note = AutoTag + $" шестерня {i + 1}",
                });
            }
            if (i == r.Shafts.Count - 1)
            {
                var output = new ShaftLoad { X = r.OutputX, T = -t, Note = AutoTag + " выход" };
                if (r.OutputCoupling) output.Fv = -ShaftGearing.Coupling(t, lowSpeed: true);
                s.Loads.Add(output);
            }
            loaded.Add(s);
            try { results.Add(ShaftAnalysis.Run(s)); errors.Add(null); }
            catch (ModelValidationException ex) { results.Add(null); errors.Add(string.Join(" ", ex.Errors)); }
            catch (MechanismException ex) { results.Add(null); errors.Add(ex.Message); }
        }
        return new ReducerResult { Kinematics = kin, Gears = gears, LoadedShafts = loaded, Shafts = results, ShaftErrors = errors };
    }

    /// <summary>
    /// Наименьший диаметр конца вала: по прочности при кручении d ≥ ∛(T/(0.2·[τ])), [τ] = 20 МПа,
    /// и по жёсткости φ0 ≤ 1 °/м: d ≥ ⁴√(32·T/(π·G·[φ0])); по ряду Ra40.
    /// </summary>
    public static double EndDiameter(double t)
    {
        double strength = Math.Cbrt(t / (0.2 * 20e6));
        double stiffness = Math.Pow(32 * t / (Math.PI * 8e10 * (Math.PI / 180)), 0.25);
        return ShaftDesigner.RoundUp(Math.Max(16, Math.Max(strength, stiffness) * 1e3)) * 1e-3;
    }

    /// <summary>Шариковые радиальные на диаметр d (мм) — от лёгкой серии к тяжёлой: 200, 300, 400.</summary>
    private static List<BearingSize> BallSeries(double dmm) => ShaftStandards.BearingsFor(dmm)
        .Where(b => b.Kind == BearingKind.BallRadial && !b.Designation.StartsWith('1'))
        .OrderBy(b => b.Designation[0]).ToList();

    /// <summary>
    /// Валы по умолчанию по кинематике и размерам колёс: входной и выходной — консольный конец под муфту,
    /// подшипник, ступень под колесо, буртик, подшипник; промежуточные — подшипник, колесо, буртик, шестерня, подшипник.
    /// Шариковые подшипники серии 200 по диаметру, шпонки по ГОСТ 23360. Положения колёс и муфт в редукторе обновляются.
    /// </summary>
    public static void CreateShafts(Reducer r)
    {
        var (kin, gears) = Gears(r);
        const double mm = 1e-3;
        r.Shafts.Clear();
        for (int i = 0; i <= r.Stages.Count; i++)
        {
            bool first = i == 0, last = i == r.Stages.Count;
            double dEnd = EndDiameter(kin[i].T);
            double dB = Math.Max(20, Math.Ceiling((dEnd / mm + 4) / 5) * 5) * mm;                 // под подшипник — кратно 5
            var bearing = BallSeries(dB / mm).FirstOrDefault();
            double bw = (bearing?.B ?? 0.4 * dB / mm) * mm;
            double dG = ShaftDesigner.RoundUp(dB / mm + 5) * mm, dC = ShaftDesigner.RoundUp(dG / mm + 8) * mm;
            var s = new Shaft
            {
                Name = first ? "Входной вал" : last ? "Выходной вал" : $"Промежуточный вал {i}",
                Material = new Material(1, "Сталь 45 (улучшение)", 2e11, 540e6, 780e6, 7850),
            };
            var steps = new List<ShaftStep>();
            void Step(double len, double d, string? what = null) => steps.Add(new ShaftStep(len, d) { FilletRight = 1.5 * mm, ChamferLeft = steps.Count == 0 ? 1 * mm : 0 });
            double x = 0;
            double Mid(double len) => x + len / 2;
            void Joint(double start, double len, double d)
            {
                var (kb, kh, t1) = ShaftStandards.Key(d / mm);
                double l = Math.Max(len - 8 * mm, 10 * mm);
                s.Joints.Add(new ShaftJoint { Kind = JointKind.Keyway, Start = start + (len - l) / 2, Length = l, Width = kb * mm, Depth = t1 * mm, KeyHeight = kh * mm });
            }
            var bearingXs = new List<double>();
            if (first || last)
            {
                double lEnd = Math.Round(1.5 * dEnd / mm) * mm;
                Step(lEnd, dEnd); Joint(x, lEnd, dEnd);
                if (first) r.InputX = Mid(lEnd); else r.OutputX = Mid(lEnd);
                x += lEnd;
                double lSeal = bw + 20 * mm;                       // уплотнение и подшипник
                Step(lSeal, dB); bearingXs.Add(x + lSeal - bw / 2); x += lSeal;
                var g = first ? gears[0] : gears[^1];
                double lG = (first ? g.B1 : g.B2) * mm + 10 * mm;
                Step(lG, dG); Joint(x, lG, dG);
                if (first) r.Stages[0].PinionX = Mid(lG); else r.Stages[^1].WheelX = Mid(lG);
                x += lG;
                Step(10 * mm, dC); x += 10 * mm;
                Step(bw + 5 * mm, dB); bearingXs.Add(x + 5 * mm + bw / 2); x += bw + 5 * mm;
            }
            else
            {
                Step(bw + 5 * mm, dB); bearingXs.Add(x + bw / 2); x += bw + 5 * mm;
                double lW = gears[i - 1].B2 * mm + 10 * mm;
                Step(lW, dG); Joint(x, lW, dG); r.Stages[i - 1].WheelX = Mid(lW); x += lW;
                Step(10 * mm, dC); x += 10 * mm;
                double lP = gears[i].B1 * mm + 10 * mm;
                Step(lP, dG); Joint(x, lP, dG); r.Stages[i].PinionX = Mid(lP); x += lP;
                Step(bw + 5 * mm, dB); bearingXs.Add(x + 5 * mm + bw / 2); x += bw + 5 * mm;
            }
            s.Steps = steps;
            s.Steps[^1].FilletRight = 0;
            foreach (var (bx, k) in bearingXs.Select((v, k) => (v, k)))
                s.Bearings.Add(new ShaftBearing
                {
                    X = bx, Axial = k == 0, Designation = bearing?.Designation ?? "", Kind = BearingKind.BallRadial,
                    C = bearing?.C ?? 0, C0 = bearing?.C0 ?? 0,
                });
            r.Shafts.Add(s);
        }

        // Ресурс подшипников: при нехватке — следующая, более тяжёлая серия того же диаметра (ширина — по каталогу).
        for (int pass = 0; pass < 3; pass++)
        {
            var res = Run(r);
            bool changed = false;
            for (int i = 0; i < r.Shafts.Count; i++)
            {
                if (res.Shafts[i] is not { } sr) continue;
                foreach (var bc in sr.Bearings.Where(b => !b.LifeOk))
                {
                    var b = r.Shafts[i].Bearings[bc.Index];
                    var series = BallSeries(r.Shafts[i].DiameterAt(Math.Clamp(b.X, 0, r.Shafts[i].Length - 1e-12)) / mm);
                    int k = series.FindIndex(x => x.Designation == b.Designation);
                    if (k < 0 || k + 1 >= series.Count) continue;
                    var next = series[k + 1];
                    b.Designation = next.Designation; b.C = next.C; b.C0 = next.C0;
                    changed = true;
                }
            }
            if (!changed) break;
        }
    }

    /// <summary>Пример: одноступенчатый цилиндрический редуктор, косозубая передача, вход 120 Н·м при 960 об/мин.</summary>
    public static Reducer Example(int stages = 1)
    {
        var r = new Reducer { Name = stages == 1 ? "Редуктор цилиндрический одноступенчатый" : "Редуктор цилиндрический двухступенчатый", T1 = stages == 1 ? 120 : 40 };
        r.Stages.Add(new ReducerStage { U = stages == 1 ? 4 : 3.55, Beta = 12 });
        if (stages > 1) r.Stages.Add(new ReducerStage { U = 4, Beta = 10, Pinion = new GearMaterial(GearTreatment.Improvement, 290), Wheel = new GearMaterial(GearTreatment.Improvement, 260) });
        CreateShafts(r);
        return r;
    }
}
