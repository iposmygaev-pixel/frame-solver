using Sopromat.Core.Analysis;
using Sopromat.Core.Machine;
using Sopromat.Core.Model;
using Sopromat.Core.Shafts;

namespace Sopromat.Core.Reducers;

/// <summary>Вид передачи ступени.</summary>
public enum StageKind
{
    Cylindrical,
    /// <summary>Коническая прямозубая, Σ = 90° (вал колеса перпендикулярен валу шестерни).</summary>
    Bevel,
    /// <summary>Червячная: «шестерня» — червяк, колесо — червячное.</summary>
    Worm,
}

/// <summary>Ступень редуктора — передача (цилиндрическая, коническая или червячная) и места её колёс на валах.</summary>
public sealed record ReducerStage
{
    public StageKind Kind { get; set; } = StageKind.Cylindrical;
    public double U { get; set; } = 4;
    /// <summary>Коническая: коэффициент ширины Kbe = b/Re.</summary>
    public double Kbe { get; set; } = 0.285;
    /// <summary>Червячная: коэффициент диаметра червяка q и материал венца колеса.</summary>
    public double Q { get; set; } = 10;
    public WormWheelMaterial WormMaterial { get; set; } = WormWheelMaterial.TinBronze;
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

    public BevelInput BevelInput(double t1, double n1, double life, double ka) => new()
    {
        T1 = t1, N1 = n1, U = U, Life = life, KA = ka, Pinion = Pinion, Wheel = Wheel, Kbe = Kbe, Placement = Placement,
        Module = Module, Z1 = Z1, Z2 = Z2,
    };

    public WormInput WormInput(double t1, double n1, double life) => new()
    {
        T1 = t1, N1 = n1, U = U, Life = life, Q = Q, Material = WormMaterial, Module = Module, Z1 = Z1, Z2 = Z2, X = X2,
    };
}

/// <summary>Силы зацепления на одном колесе: окружная, радиальная, осевая, Н.</summary>
public sealed record MeshForces(double Ft, double Fr, double Fa);

/// <summary>
/// Результат ступени — общий для всех видов передач: кинематика, размеры для схемы и валов, силы на шестерне (червяке)
/// и колесе; подробный результат — в <see cref="Cylindrical"/>, <see cref="Bevel"/> или <see cref="Worm"/>.
/// </summary>
public sealed record StageResult
{
    public required StageKind Kind { get; init; }
    public required bool Ok { get; init; }
    public required bool Designed { get; init; }
    /// <summary>Фактическое передаточное число и КПД ступени (с подшипниками).</summary>
    public required double U { get; init; }
    public required double Efficiency { get; init; }
    /// <summary>Межосевое расстояние, мм (коническая — внешнее конусное расстояние Re).</summary>
    public required double Aw { get; init; }
    public required double Module { get; init; }
    public required int Z1 { get; init; }
    public required int Z2 { get; init; }
    public double Beta { get; init; }
    public double X1 { get; init; }
    public double X2 { get; init; }
    /// <summary>Диаметры для моментов от осевых сил (делительные, у конической — средние), мм.</summary>
    public required double D1 { get; init; }
    public required double D2 { get; init; }
    /// <summary>Наружные диаметры (вершин, внешние у конической), мм, и ширины венцов, мм.</summary>
    public required double Da1 { get; init; }
    public required double Da2 { get; init; }
    public required double B1 { get; init; }
    public required double B2 { get; init; }
    public required MeshForces Pinion { get; init; }
    public required MeshForces Wheel { get; init; }
    public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();
    public GearResult? Cylindrical { get; init; }
    public BevelResult? Bevel { get; init; }
    public WormResult? Worm { get; init; }

    // Для совместимости с цилиндрической передачей.
    public double Ft => Pinion.Ft;
    public double Fr => Pinion.Fr;
    public double Fa => Pinion.Fa;

    public string KindName => Kind switch { StageKind.Bevel => "коническая", StageKind.Worm => "червячная", _ => "цилиндрическая" };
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
    /// <summary>Крутильные колебания привода: моменты инерции ротора двигателя и приводимой машины, кг·м².</summary>
    public double MotorInertia { get; set; } = 0.02;
    public double LoadInertia { get; set; } = 1;
    /// <summary>Крутильная жёсткость муфт, Н·м/рад (0 — жёсткая; упругие втулочно-пальцевые — 10³…10⁵).</summary>
    public double InputCouplingStiffness { get; set; } = 3e3;
    public double OutputCouplingStiffness { get; set; } = 3e4;
    /// <summary>Привод: двигатель (пусто — T1 и n1 заданы вручную), мощность на выходе, Вт, и частота выходного вала, об/мин.</summary>
    public string Motor { get; set; } = "";
    /// <summary>Муфты: вид и принятый типоразмер (пусто — не подбирались; жёсткость тогда задана вручную).</summary>
    public CouplingKind InputCouplingKind { get; set; } = CouplingKind.Elastic;
    public CouplingKind OutputCouplingKind { get; set; } = CouplingKind.Elastic;
    public string InputCouplingName { get; set; } = "";
    public string OutputCouplingName { get; set; } = "";
    public double OutputPower { get; set; }
    public double OutputSpeed { get; set; }

    public Reducer Clone() => new()
    {
        Name = Name, T1 = T1, N1 = N1, Life = Life, KA = KA, StageEfficiency = StageEfficiency,
        InputCoupling = InputCoupling, OutputCoupling = OutputCoupling, InputX = InputX, OutputX = OutputX,
        MotorInertia = MotorInertia, LoadInertia = LoadInertia, InputCouplingStiffness = InputCouplingStiffness, OutputCouplingStiffness = OutputCouplingStiffness,
        Motor = Motor, OutputPower = OutputPower, OutputSpeed = OutputSpeed,
        InputCouplingKind = InputCouplingKind, OutputCouplingKind = OutputCouplingKind, InputCouplingName = InputCouplingName, OutputCouplingName = OutputCouplingName,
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
    public required IReadOnlyList<StageResult> Gears { get; init; }
    /// <summary>Крутильные колебания привода (null — не удалось построить модель).</summary>
    public TorsionResult? Torsion { get; init; }
    public string? TorsionError { get; init; }
    /// <summary>Валы с автоматическими нагрузками — то, что считалось.</summary>
    public required IReadOnlyList<Shaft> LoadedShafts { get; init; }
    public required IReadOnlyList<ShaftResult?> Shafts { get; init; }
    public required IReadOnlyList<string?> ShaftErrors { get; init; }
    public double TotalRatio => Gears.Aggregate(1.0, (p, g) => p * g.U);
    public double Efficiency => Kinematics[^1].Power / Kinematics[0].Power;
    public bool GearsOk => Gears.All(g => g.Ok);
    public bool ShaftsOk => Shafts.All(s => s is { AllOk: true });
    public bool TorsionOk => Torsion is not { Ok: false };
    /// <summary>Смазка и тепловой режим (null — не удалось рассчитать).</summary>
    public LubricationResult? Lubrication { get; init; }
    public bool LubricationOk => Lubrication is not { Ok: false };
    public bool AllOk => GearsOk && ShaftsOk && TorsionOk && LubricationOk;
}

public static partial class ReducerAnalysis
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
            if (st.Kind == StageKind.Worm && !(st.U >= 8 && st.U <= 80)) e.Add($"Ступень {k + 1}: червячная — u от 8 до 80.");
            if (st.Kind == StageKind.Bevel && !(st.U >= 1 && st.U <= 6.3)) e.Add($"Ступень {k + 1}: коническая — u от 1 до 6.3.");
            if (st.PinionX < 0 || st.PinionX > r.Shafts[k].Length) e.Add($"Ступень {k + 1}: шестерня вне вала {k + 1}.");
            if (st.WheelX < 0 || st.WheelX > r.Shafts[k + 1].Length) e.Add($"Ступень {k + 1}: колесо вне вала {k + 2}.");
        }
        if (r.Shafts.Count > 0 && (r.InputX < 0 || r.InputX > r.Shafts[0].Length)) e.Add("Входной конец вне вала 1.");
        if (!(r.MotorInertia > 0) || !(r.LoadInertia > 0)) e.Add("Моменты инерции двигателя и машины должны быть положительными.");
        if (r.InputCouplingStiffness < 0 || r.OutputCouplingStiffness < 0) e.Add("Жёсткость муфт не может быть отрицательной.");
        if (r.Shafts.Count > 0 && (r.OutputX < 0 || r.OutputX > r.Shafts[^1].Length)) e.Add("Выходной конец вне последнего вала.");
        if (e.Count > 0) throw new ModelValidationException(e);
    }

    /// <summary>Передачи всех ступеней и кинематика (без валов) — нужны и для создания валов по умолчанию.</summary>
    public static (List<ShaftKinematics> kin, List<StageResult> gears) Gears(Reducer r)
    {
        var kin = new List<ShaftKinematics> { new(0, r.T1, r.N1) };
        var gears = new List<StageResult>();
        for (int k = 0; k < r.Stages.Count; k++)
        {
            var g = Stage(r, r.Stages[k], kin[k].T, kin[k].N);
            gears.Add(g);
            kin.Add(new ShaftKinematics(k + 1, kin[k].T * g.U * g.Efficiency, kin[k].N / g.U));
        }
        return (kin, gears);
    }

    /// <summary>Расчёт одной ступени любого вида и приведение к общему результату.</summary>
    public static StageResult Stage(Reducer r, ReducerStage st, double t, double n)
    {
        switch (st.Kind)
        {
            case StageKind.Bevel:
            {
                var b = BevelGears.Run(st.BevelInput(t, n, r.Life, r.KA));
                double dm2 = b.Dm1 * b.U;
                return new StageResult
                {
                    Kind = st.Kind, Ok = b.Ok, Designed = b.Designed, U = b.U, Efficiency = r.StageEfficiency - 0.01, Aw = b.Re, Module = b.Me,
                    Z1 = b.Z1, Z2 = b.Z2, D1 = b.Dm1, D2 = dm2, Da1 = b.De1, Da2 = b.De2, B1 = b.B, B2 = b.B,
                    Pinion = new MeshForces(b.Ft, b.Fr1, b.Fa1), Wheel = new MeshForces(b.Ft, b.Fa1, b.Fr1), Notes = b.Notes, Bevel = b,
                };
            }
            case StageKind.Worm:
            {
                var w = WormGears.Run(st.WormInput(t, n, r.Life));
                return new StageResult
                {
                    Kind = st.Kind, Ok = w.Ok, Designed = w.Designed, U = w.U, Efficiency = w.Efficiency * 0.99, Aw = w.Aw, Module = w.Module,
                    Z1 = w.Z1, Z2 = w.Z2, X2 = w.X, D1 = w.D1, D2 = w.D2, Da1 = w.Da1, Da2 = w.Da2,
                    B1 = Math.Ceiling((11 + 0.06 * w.Z2) * w.Module), B2 = w.B2,
                    Pinion = new MeshForces(w.Ft1, w.Fr, w.Ft2), Wheel = new MeshForces(w.Ft2, w.Fr, w.Ft1), Notes = w.Notes, Worm = w,
                };
            }
            default:
            {
                var g = Machine.Gears.Run(st.Input(t, n, r.Life, r.KA));
                return new StageResult
                {
                    Kind = st.Kind, Ok = g.Ok, Designed = g.Designed, U = g.U, Efficiency = r.StageEfficiency, Aw = g.Aw, Module = g.Module,
                    Z1 = g.Z1, Z2 = g.Z2, Beta = g.Beta, X1 = g.X1, X2 = g.X2, D1 = g.D1, D2 = g.D2, Da1 = g.Da1, Da2 = g.Da2, B1 = g.B1, B2 = g.B2,
                    Pinion = new MeshForces(g.Ft, g.Fr, g.Fa), Wheel = new MeshForces(g.Ft, g.Fr, g.Fa), Notes = g.Notes, Cylindrical = g,
                };
            }
        }
    }

    /// <summary>Масса колеса, кг (сплошной диск d × b, сталь, с облегчением 0.7 у колёс).</summary>
    internal static double GearMass(double d, double b, bool wheel) => 7850 * Math.PI / 4 * Math.Pow(d * 1e-3, 2) * b * 1e-3 * (wheel ? 0.7 : 1);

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
                double fa = -st.AxialSign * g.Wheel.Fa;
                s.Loads.Add(new ShaftLoad
                {
                    X = st.WheelX, T = t, Fh = g.Wheel.Ft, Fv = -g.Wheel.Fr, Fa = fa, Mv = fa * g.D2 / 2 * 1e-3,
                    Mass = GearMass(g.D2, g.B2, wheel: true), Module = g.Module * 1e-3, Note = AutoTag + $" колесо {i}",
                });
            }
            if (i < r.Stages.Count)
            {
                // Шестерня ступени i: окружная сила против вращения (−), радиальная — от колеса (вверх).
                var st = r.Stages[i]; var g = gears[i];
                double fa = st.AxialSign * g.Pinion.Fa;
                s.Loads.Add(new ShaftLoad
                {
                    X = st.PinionX, T = -t, Fh = -g.Pinion.Ft, Fv = g.Pinion.Fr, Fa = fa, Mv = fa * g.D1 / 2 * 1e-3,
                    Mass = g.Kind == StageKind.Worm ? 0 : GearMass(g.D1, g.B1, wheel: false), Module = g.Module * 1e-3,
                    Note = AutoTag + (g.Kind == StageKind.Worm ? $" червяк {i + 1}" : $" шестерня {i + 1}"),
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
        TorsionResult? torsion = null; string? torsionError = null;
        try { torsion = TorsionAnalysis.Run(r, kin, gears, loaded); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { torsionError = ex.Message; }
        return new ReducerResult
        {
            Kinematics = kin, Gears = gears, LoadedShafts = loaded, Shafts = results, ShaftErrors = errors, Torsion = torsion, TorsionError = torsionError,
            Lubrication = Sopromat.Core.Reducers.Lubrication.Analyze(r, kin, gears),
        };
    }

    /// <summary>Примеры: коническо-цилиндрический и червячный редукторы.</summary>
    public static Reducer Example(StageKind first)
    {
        Reducer r = first switch
        {
            StageKind.Bevel => new Reducer
            {
                Name = "Редуктор коническо-цилиндрический", T1 = 40,
                Stages =
                {
                    new ReducerStage { Kind = StageKind.Bevel, U = 2.5, Placement = GearPlacement.Cantilever },
                    new ReducerStage { U = 4, Beta = 10, Pinion = new GearMaterial(GearTreatment.Improvement, 290), Wheel = new GearMaterial(GearTreatment.Improvement, 260) },
                },
            },
            StageKind.Worm => new Reducer
            {
                Name = "Редуктор червячный", T1 = 20, N1 = 1450, OutputCouplingStiffness = 6e4,
                Stages = { new ReducerStage { Kind = StageKind.Worm, U = 20 } },
            },
            _ => Example(1),
        };
        if (r.Shafts.Count == 0) CreateShafts(r);
        return r;
    }

    /// <summary>Пример: одноступенчатый цилиндрический редуктор, косозубая передача, вход 120 Н·м при 960 об/мин.</summary>
    /// <summary>
    /// Кинематический расчёт привода: двигатель, передаточные числа ступеней (геометрия подбирается заново), момент и
    /// частота входного вала, момент инерции ротора; валы строятся заново под новые нагрузки.
    /// </summary>
    public static DriveResult ApplyDrive(Reducer r, double outputPower, double outputSpeed)
    {
        var d = Drive.Select(outputPower, outputSpeed, r.Stages.Select(s => s.Kind).ToList());
        var c = d.Chosen;
        r.Motor = c.Motor.Designation; r.OutputPower = outputPower; r.OutputSpeed = outputSpeed;
        r.N1 = c.Motor.Speed;
        r.T1 = Math.Round(d.RequiredPower * Drive.CouplingEfficiency / (c.Motor.Speed * Math.PI / 30), 2);   // через входную муфту
        r.MotorInertia = c.Motor.J;
        for (int k = 0; k < r.Stages.Count; k++)
            r.Stages[k] = r.Stages[k] with { U = Math.Round(c.StageRatios[k], 2), Module = 0, Z1 = 0, Z2 = 0, Width = 0, X1 = 0, X2 = 0 };
        // КПД червячной ступени при подборе двигателя — справочная оценка; после подбора передач момент входного
        // вала уточняется по их фактическому КПД, чтобы на выходе была заданная мощность.
        for (int it = 0; it < 3; it++)
        {
            var (kin, _) = Gears(r);
            double pOut = kin[^1].T * kin[^1].N * Math.PI / 30;
            if (Math.Abs(pOut - outputPower) < 0.005 * outputPower) break;
            r.T1 = Math.Round(r.T1 * outputPower / pOut, 2);
        }
        CreateShafts(r);
        SelectCouplings(r);
        return d;
    }

    /// <summary>
    /// Подбор входной и выходной муфт по моменту и диаметрам концов (вход — ещё и вал двигателя, если он подобран);
    /// крутильная жёсткость принятых муфт — в расчёт крутильных колебаний. Возвращает замечания (пусто — всё подобрано).
    /// </summary>
    public static List<string> SelectCouplings(Reducer r)
    {
        var notes = new List<string>();
        if (r.Shafts.Count != r.Stages.Count + 1 || r.Stages.Count == 0) { notes.Add("Сначала постройте валы."); return notes; }
        var (kin, _) = Gears(r);
        double EndD(Sopromat.Core.Shafts.Shaft s, double x) => s.DiameterAt(Math.Clamp(x, 0, s.Length - 1e-9)) * 1e3;
        var inD = new List<double> { EndD(r.Shafts[0], r.InputX) };
        if (Drive.Motors.FirstOrDefault(m => m.Designation == r.Motor) is { } motor) inD.Add(motor.ShaftD);
        string why;
        if (r.InputCoupling)
        {
            var c = Couplings.Select(r.InputCouplingKind, kin[0].T, kin[0].N, inD, out why);
            r.InputCouplingName = c?.Designation ?? "";
            if (c is not null) r.InputCouplingStiffness = Math.Round(c.Stiffness / 10) * 10;
            if (why.Length > 0) notes.Add("Входная муфта: " + why);
        }
        if (r.OutputCoupling)
        {
            var c = Couplings.Select(r.OutputCouplingKind, kin[^1].T, kin[^1].N, new[] { EndD(r.Shafts[^1], r.OutputX) }, out why);
            r.OutputCouplingName = c?.Designation ?? "";
            if (c is not null) r.OutputCouplingStiffness = Math.Round(c.Stiffness / 10) * 10;
            if (why.Length > 0) notes.Add("Выходная муфта: " + why);
        }
        return notes;
    }

    public static Reducer Example(int stages = 1)
    {
        var r = new Reducer { Name = stages == 1 ? "Редуктор цилиндрический одноступенчатый" : "Редуктор цилиндрический двухступенчатый", T1 = stages == 1 ? 120 : 40 };
        r.Stages.Add(new ReducerStage { U = stages == 1 ? 4 : 3.55, Beta = 12 });
        if (stages > 1) r.Stages.Add(new ReducerStage { U = 4, Beta = 10, Pinion = new GearMaterial(GearTreatment.Improvement, 290), Wheel = new GearMaterial(GearTreatment.Improvement, 260) });
        CreateShafts(r);
        return r;
    }
}
