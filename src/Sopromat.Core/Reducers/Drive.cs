namespace Sopromat.Core.Reducers;

/// <summary>
/// Асинхронный двигатель серии АИР (ГОСТ 31606): мощность, Вт; синхронная и номинальная частота, об/мин; диаметр
/// конца вала, мм; момент инерции ротора, кг·м² (ориентировочно — уточняется по каталогу изготовителя);
/// кратность максимального момента Tmax/Tном.
/// </summary>
public sealed record Motor(string Designation, double Power, int SyncSpeed, double Speed, double ShaftD, double J, double MaxTorqueRatio = 2.2)
{
    /// <summary>Номинальный момент, Н·м.</summary>
    public double Torque => Power / (Speed * Math.PI / 30);
}

/// <summary>Вариант привода с двигателем одной синхронной частоты.</summary>
public sealed record DriveOption(Motor Motor, double U, IReadOnlyList<double> StageRatios, bool Recommended, bool Feasible);

public sealed class DriveResult
{
    public required double OutputPower { get; init; }
    public required double OutputSpeed { get; init; }
    /// <summary>КПД привода: ступени редуктора и две муфты.</summary>
    public required double Efficiency { get; init; }
    public required double RequiredPower { get; init; }
    public required IReadOnlyList<DriveOption> Options { get; init; }
    public required DriveOption Chosen { get; init; }
    public required IReadOnlyList<string> Notes { get; init; }
}

/// <summary>
/// Кинематический расчёт привода (П. Ф. Дунаев, О. П. Леликов «Конструирование узлов и деталей машин»):
/// требуемая мощность двигателя Pтр = Pвых/η, η = Πηступ·ηмуфт²; двигатель — наименьший с P ≥ Pтр для каждой
/// синхронной частоты; общее u = nдв/nвых разбивается по ступеням; выбирается частота, при которой u ступеней
/// лежат в рекомендуемых пределах (предпочтительно 1500, затем 1000, 3000, 750 об/мин).
/// </summary>
public static class Drive
{
    public const double CouplingEfficiency = 0.98;

    private static Motor M(string d, double kw, int sync, double n, double shaft, double j) => new(d, kw * 1e3, sync, n, shaft, j);

    public static IReadOnlyList<Motor> Motors { get; } = new[]
    {
        M("АИР71A2", 0.75, 3000, 2820, 19, 0.0009), M("АИР71B2", 1.1, 3000, 2805, 19, 0.0011), M("АИР80A2", 1.5, 3000, 2850, 22, 0.0018),
        M("АИР80B2", 2.2, 3000, 2850, 22, 0.0021), M("АИР90L2", 3, 3000, 2850, 24, 0.0035), M("АИР100S2", 4, 3000, 2850, 28, 0.0059),
        M("АИР100L2", 5.5, 3000, 2850, 28, 0.0075), M("АИР112M2", 7.5, 3000, 2900, 32, 0.010), M("АИР132M2", 11, 3000, 2900, 38, 0.023),
        M("АИР160S2", 15, 3000, 2940, 42, 0.055), M("АИР160M2", 18.5, 3000, 2940, 42, 0.065), M("АИР180S2", 22, 3000, 2940, 48, 0.070),
        M("АИР180M2", 30, 3000, 2950, 48, 0.085),
        M("АИР71A4", 0.55, 1500, 1357, 19, 0.0013), M("АИР71B4", 0.75, 1500, 1350, 19, 0.0014), M("АИР80A4", 1.1, 1500, 1395, 22, 0.0032),
        M("АИР80B4", 1.5, 1500, 1395, 22, 0.0033), M("АИР90L4", 2.2, 1500, 1395, 24, 0.0056), M("АИР100S4", 3, 1500, 1410, 28, 0.0087),
        M("АИР100L4", 4, 1500, 1410, 28, 0.011), M("АИР112M4", 5.5, 1500, 1430, 32, 0.017), M("АИР132S4", 7.5, 1500, 1440, 38, 0.028),
        M("АИР132M4", 11, 1500, 1450, 38, 0.040), M("АИР160S4", 15, 1500, 1455, 48, 0.10), M("АИР160M4", 18.5, 1500, 1455, 48, 0.13),
        M("АИР180S4", 22, 1500, 1462, 55, 0.19), M("АИР180M4", 30, 1500, 1470, 55, 0.23),
        M("АИР71A6", 0.37, 1000, 915, 19, 0.0017), M("АИР71B6", 0.55, 1000, 915, 19, 0.0019), M("АИР80A6", 0.75, 1000, 920, 22, 0.0031),
        M("АИР80B6", 1.1, 1000, 920, 22, 0.0046), M("АИР90L6", 1.5, 1000, 925, 24, 0.0074), M("АИР100L6", 2.2, 1000, 945, 28, 0.013),
        M("АИР112MA6", 3, 1000, 950, 32, 0.017), M("АИР112MB6", 4, 1000, 950, 32, 0.021), M("АИР132S6", 5.5, 1000, 960, 38, 0.040),
        M("АИР132M6", 7.5, 1000, 960, 38, 0.058), M("АИР160S6", 11, 1000, 970, 48, 0.14), M("АИР160M6", 15, 1000, 970, 48, 0.18),
        M("АИР180M6", 18.5, 1000, 980, 55, 0.22),
        M("АИР90LA8", 0.75, 750, 700, 24, 0.0071), M("АИР90LB8", 1.1, 750, 700, 24, 0.0086), M("АИР100L8", 1.5, 750, 700, 28, 0.013),
        M("АИР112MA8", 2.2, 750, 700, 32, 0.017), M("АИР112MB8", 3, 750, 700, 32, 0.025), M("АИР132S8", 4, 750, 716, 38, 0.042),
        M("АИР132M8", 5.5, 750, 712, 38, 0.057), M("АИР160S8", 7.5, 750, 727, 48, 0.14), M("АИР160M8", 11, 750, 727, 48, 0.18),
        M("АИР180M8", 15, 750, 731, 55, 0.25),
    };

    /// <summary>Рекомендуемые и допускаемые передаточные числа ступени.</summary>
    public static ((double lo, double hi) recommended, (double lo, double hi) allowed) Range(StageKind k) => k switch
    {
        StageKind.Worm => ((10, 50), (8, 80)),
        StageKind.Bevel => ((2, 4), (1, 6.3)),
        _ => ((2.5, 5.6), (1.6, 8)),
    };

    /// <summary>КПД ступени (с парой подшипников): цилиндрическая 0.97, коническая 0.96, червячная — по заходности.</summary>
    public static double StageEfficiency(StageKind k, double u) => k switch
    {
        StageKind.Worm => WormEfficiency(u),
        StageKind.Bevel => 0.96,
        _ => 0.97,
    };

    private static double WormEfficiency(double u) => Machine.WormGears.Starts(u) switch { 1 => 0.75, 2 => 0.82, _ => 0.87 } * 0.99;

    /// <summary>
    /// Разбивка общего u по ступеням (Дунаев): двухступенчатый цилиндрический — uт = 0.88·√u; коническо-цилиндрический —
    /// uт = 1.1·√u, но коническая не больше 4; червячно-цилиндрический — цилиндрическая 2…3.15; трёхступенчатый — близко к ∛u
    /// с понижением к быстроходной.
    /// </summary>
    public static IReadOnlyList<double> Split(double u, IReadOnlyList<StageKind> kinds)
    {
        if (kinds.Count == 0) throw new ArgumentException("Нет ступеней.");
        if (kinds.Count == 1) return new[] { u };
        if (kinds.Count == 2)
        {
            double low = kinds[0] switch
            {
                StageKind.Worm => Math.Clamp(u / 25, 2, 3.15),
                StageKind.Bevel => Math.Max(1.1 * Math.Sqrt(u), u / 4),
                _ => 0.88 * Math.Sqrt(u),
            };
            return new[] { u / low, low };
        }
        double c = Math.Pow(u, 1.0 / kinds.Count);
        var r = Enumerable.Range(0, kinds.Count).Select(k => c * Math.Pow(1.1, (kinds.Count - 1) / 2.0 - k)).ToArray();   // быстроходная — больше
        double prod = r.Aggregate(1.0, (a, b) => a * b);
        r[^1] *= u / prod;
        return r;
    }

    public static DriveResult Select(double outputPower, double outputSpeed, IReadOnlyList<StageKind> kinds)
    {
        if (!(outputPower > 0) || !double.IsFinite(outputPower)) throw new ArgumentException("Мощность на выходе должна быть положительной.");
        if (!(outputSpeed > 0) || !double.IsFinite(outputSpeed)) throw new ArgumentException("Частота вращения на выходе должна быть положительной.");
        if (kinds.Count == 0) throw new ArgumentException("Нет ступеней.");
        var notes = new List<string>();
        var options = new List<DriveOption>();
        double eta = 0, required = 0;
        foreach (int sync in new[] { 1500, 1000, 3000, 750 })
        {
            // КПД зависит от u (червячная) — уточняем по частоте двигателя.
            double nGuess = sync * 0.95, u0 = nGuess / outputSpeed;
            var split0 = Split(u0, kinds);
            double e = kinds.Select((k, i) => StageEfficiency(k, split0[i])).Aggregate(1.0, (a, b) => a * b) * CouplingEfficiency * CouplingEfficiency;
            double p = outputPower / e;
            var motor = Motors.Where(m => m.SyncSpeed == sync && m.Power >= p * (1 - 1e-9)).OrderBy(m => m.Power).FirstOrDefault();
            if (motor is null) continue;
            double u = motor.Speed / outputSpeed;
            var split = Split(u, kinds);
            bool recommended = kinds.Select((k, i) => (k, i)).All(x => split[x.i] >= Range(x.k).recommended.lo - 1e-9 && split[x.i] <= Range(x.k).recommended.hi + 1e-9);
            bool feasible = kinds.Select((k, i) => (k, i)).All(x => split[x.i] >= Range(x.k).allowed.lo - 1e-9 && split[x.i] <= Range(x.k).allowed.hi + 1e-9);
            options.Add(new DriveOption(motor, u, split, recommended, feasible));
            if (sync == 1500 || eta == 0) { eta = e; required = p; }
        }
        if (options.Count == 0)
            throw new ArgumentException($"Требуемая мощность больше, чем у двигателей каталога АИР (до {Motors.Max(m => m.Power) / 1e3:0} кВт): разделите привод или задайте T1 и n1 вручную.");
        var chosen = options.FirstOrDefault(o => o.Recommended) ?? options.FirstOrDefault(o => o.Feasible)
            ?? throw new ArgumentException($"Общее передаточное число {options[0].U:0.#} не укладывается в возможности ступеней ({string.Join(" + ", kinds.Select(KindName))}): " +
                "измените число или вид ступеней.");
        // КПД и мощность — для выбранного варианта.
        eta = kinds.Select((k, i) => StageEfficiency(k, chosen.StageRatios[i])).Aggregate(1.0, (a, b) => a * b) * CouplingEfficiency * CouplingEfficiency;
        required = outputPower / eta;
        if (!chosen.Recommended) notes.Add("Передаточные числа ступеней вне рекомендуемых пределов — проверьте компоновку или число ступеней.");
        if (chosen.Motor.Power > 1.5 * required) notes.Add($"Двигатель недогружен: {required / chosen.Motor.Power * 100:0} % номинальной мощности.");
        return new DriveResult
        {
            OutputPower = outputPower, OutputSpeed = outputSpeed, Efficiency = eta, RequiredPower = required,
            Options = options, Chosen = chosen, Notes = notes,
        };
    }

    public static string KindName(StageKind k) => k switch { StageKind.Worm => "червячная", StageKind.Bevel => "коническая", _ => "цилиндрическая" };
}
