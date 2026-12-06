using Sopromat.Core.Shafts;

namespace Sopromat.Core.Reducers;

/// <summary>Сосредоточенная масса цепной модели: момент инерции, приведённый к входному валу, кг·м².</summary>
public sealed record TorsionMass(string Name, double J);

/// <summary>Упругое звено между соседними массами: жёсткость, приведённая к входному валу, Н·м/рад.</summary>
public sealed record TorsionSpring(string Name, double K);

/// <summary>Возбуждение: частота вращения вала или зубцовая частота, Гц.</summary>
public sealed record TorsionExcitation(string Name, double Frequency, double Margin);

/// <summary>Собственная частота и ближайшее возбуждение.</summary>
public sealed record TorsionMode(int Number, double Frequency, TorsionExcitation? Nearest);

public sealed class TorsionResult
{
    public required IReadOnlyList<TorsionMass> Masses { get; init; }
    public required IReadOnlyList<TorsionSpring> Springs { get; init; }
    public required IReadOnlyList<TorsionMode> Modes { get; init; }
    public required IReadOnlyList<TorsionExcitation> Excitations { get; init; }
    /// <summary>Требуемая отстройка собственных частот от возбуждающих (доля).</summary>
    public double RequiredMargin { get; init; } = 0.15;
    /// <summary>Совпадения (с отстройкой меньше требуемой) — по каждой паре «частота — возбуждение».</summary>
    public required IReadOnlyList<string> Resonances { get; init; }
    /// <summary>Совпадения с частотами вращения валов — слабое возбуждение: предупреждение, на итог не влияет.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
    public bool Ok => Resonances.Count == 0;
}

/// <summary>
/// Крутильные колебания привода «двигатель — муфта — редуктор — муфта — машина»: цепная модель с сосредоточенными
/// массами, приведённая к входному валу (J/i², k/i², i — передаточное число от входного вала). Валы — упругие участки
/// между колёсами и концами (k = G·Ip/l по ступеням), зацепления — жёсткие (массы шестерни и колеса — одна приведённая),
/// масса участка вала делится пополам между концами. Собственные частоты — по K·φ = ω²·J (метод Якоби),
/// нулевая (вращение как целого) отбрасывается. Возбуждение — частоты вращения валов и зубцовые частоты z1·n1/60.
/// </summary>
public static class TorsionAnalysis
{
    private const double Rigid = 1e12;

    /// <summary>Крутильная жёсткость участка вала [a; b], Н·м/рад: 1/k = Σ l/(G·Ip).</summary>
    public static double ShaftStiffness(Shaft s, double a, double b)
    {
        if (b < a) (a, b) = (b, a);
        double g = s.Material.E / (2 * (1 + s.Design.Poisson)), compliance = 0, x = 0;
        foreach (var st in s.Steps)
        {
            double lo = Math.Max(a, x), hi = Math.Min(b, x + st.Length);
            if (hi > lo)
            {
                double ip = Math.PI * (Math.Pow(st.Diameter, 4) - Math.Pow(st.Bore, 4)) / 32;
                compliance += (hi - lo) / (g * ip);
            }
            x += st.Length;
        }
        return compliance > 0 ? 1 / compliance : Rigid;
    }

    /// <summary>Момент инерции участка вала [a; b], кг·м².</summary>
    public static double ShaftInertia(Shaft s, double a, double b)
    {
        if (b < a) (a, b) = (b, a);
        double j = 0, x = 0;
        foreach (var st in s.Steps)
        {
            double lo = Math.Max(a, x), hi = Math.Min(b, x + st.Length);
            if (hi > lo) j += s.Material.Density * Math.PI * (Math.Pow(st.Diameter, 4) - Math.Pow(st.Bore, 4)) / 32 * (hi - lo);
            x += st.Length;
        }
        return j;
    }

    /// <summary>Момент инерции колеса (диск d × b, мм; колёса облегчены — 0.7), кг·м².</summary>
    private static double GearInertia(double d, double b, bool wheel) => ReducerAnalysis.GearMass(d, b, wheel) * Math.Pow(d * 1e-3, 2) / 8;

    public static TorsionResult Run(Reducer r, IReadOnlyList<ShaftKinematics> kin, IReadOnlyList<StageResult> gears, IReadOnlyList<Shaft> shafts)
    {
        if (shafts.Count != r.Stages.Count + 1) throw new ArgumentException("Число валов не соответствует числу ступеней.");
        // Передаточное отношение от входного вала до вала i: ρi = n1/ni.
        var rho = kin.Select(k => kin[0].N / k.N).ToList();
        var masses = new List<(string name, double j)>();
        var springs = new List<(string name, double k)>();
        void Mass(string name, double j) => masses.Add((name, j));
        void Spring(string name, double k) => springs.Add((name, k));

        // Двигатель и входная муфта.
        Mass("Ротор двигателя", r.MotorInertia);
        Spring("Входная муфта", r.InputCouplingStiffness > 0 ? r.InputCouplingStiffness : Rigid);
        for (int i = 0; i < shafts.Count; i++)
        {
            var s = shafts[i];
            double f = 1 / (rho[i] * rho[i]);
            double start = i == 0 ? r.InputX : r.Stages[i - 1].WheelX;
            double end = i == shafts.Count - 1 ? r.OutputX : r.Stages[i].PinionX;
            double jShaft = ShaftInertia(s, start, end) * f;
            if (i == 0) Mass($"Входной конец вала 1", jShaft / 2);
            else masses[^1] = (masses[^1].name, masses[^1].j + jShaft / 2);   // к зацеплению — половина участка
            Spring($"Вал {i + 1}: участок {Math.Min(start, end) * 1e3:0}…{Math.Max(start, end) * 1e3:0} мм", ShaftStiffness(s, start, end) * f);
            if (i < r.Stages.Count)
            {
                // Зацепление ступени i: шестерня (вал i) и колесо (вал i + 1) — одна приведённая масса.
                var g = gears[i];
                double jp = g.Kind == StageKind.Worm ? 0 : GearInertia(g.D1, g.B1, wheel: false);
                double jw = GearInertia(g.D2, g.B2, wheel: true);
                double fNext = 1 / (rho[i + 1] * rho[i + 1]);
                Mass($"Зацепление {i + 1} ({g.KindName})", jp * f + jw * fNext + jShaft / 2);
            }
            else Mass($"Выходной конец вала {i + 1}", jShaft / 2);
        }
        double fOut = 1 / (rho[^1] * rho[^1]);
        Spring("Выходная муфта", (r.OutputCouplingStiffness > 0 ? r.OutputCouplingStiffness : Rigid) * fOut);
        Mass("Приводимая машина", r.LoadInertia * fOut);

        // Почти безынерционные узлы (концы валов) дают нефизические частоты в килогерцах: исключаем их,
        // а соседние упругие звенья складываем последовательно, 1/k = 1/k1 + 1/k2.
        double jMax = masses.Max(m => m.j);
        for (int idx = masses.Count - 1; idx >= 0; idx--)
        {
            if (masses.Count <= 2 || masses[idx].j >= 1e-2 * jMax) continue;
            if (idx == 0 || idx == masses.Count - 1)
            {
                int nb = idx == 0 ? 1 : idx - 1;
                masses[nb] = (masses[nb].name, masses[nb].j + masses[idx].j);
                springs.RemoveAt(idx == 0 ? 0 : idx - 1);
                masses.RemoveAt(idx);
                continue;
            }
            var (n1, k1) = springs[idx - 1]; var (n2, k2) = springs[idx];
            springs[idx - 1] = ($"{n1} + {n2}", 1 / (1 / k1 + 1 / k2));
            springs.RemoveAt(idx);
            masses[idx - 1] = (masses[idx - 1].name, masses[idx - 1].j + masses[idx].j / 2);
            masses[idx + 1] = (masses[idx + 1].name, masses[idx + 1].j + masses[idx].j / 2);
            masses.RemoveAt(idx);
        }

        int n = masses.Count;
        var J = masses.Select(m => Math.Max(m.j, 1e-9)).ToArray();
        var K = new double[n, n];
        for (int e = 0; e < springs.Count; e++)
        {
            double k = springs[e].k;
            K[e, e] += k; K[e + 1, e + 1] += k; K[e, e + 1] -= k; K[e + 1, e] -= k;
        }
        // A = J^-1/2 · K · J^-1/2 — симметричная; её собственные значения — ω².
        var A = new double[n, n];
        for (int a = 0; a < n; a++)
            for (int b = 0; b < n; b++) A[a, b] = K[a, b] / Math.Sqrt(J[a] * J[b]);
        var omega2 = Jacobi(A);
        double wMax = omega2.Max();
        // Частоты «жёстких» звеньев (≈ 10¹² Н·м/рад) — нефизические, их не показываем.
        var freqs = omega2.Where(w => w > 1e-9 * wMax).Select(w => Math.Sqrt(w) / (2 * Math.PI))
            .Where(f => f < 2e4).OrderBy(f => f).ToList();

        var exc = new List<(string name, double f)>();
        for (int i = 0; i < kin.Count; i++) exc.Add(($"Вращение вала {i + 1}", kin[i].N / 60));
        for (int k = 0; k < gears.Count; k++) exc.Add(($"Зубцовая частота ступени {k + 1}", gears[k].Z1 * kin[k].N / 60));
        const double required = 0.15;
        var resonances = new List<string>();
        var warnings = new List<string>();
        var modes = new List<TorsionMode>();
        for (int m = 0; m < freqs.Count; m++)
        {
            double fn = freqs[m];
            TorsionExcitation? nearest = null;
            foreach (var (name, fe) in exc)
            {
                double margin = Math.Abs(fe - fn) / fn;
                if (nearest is null || margin < nearest.Margin) nearest = new TorsionExcitation(name, fe, margin);
                if (margin < required)
                {
                    // Зубцовая частота — основной источник крутильного возбуждения (пересопряжение зубьев): резонанс.
                    // Частота вращения возбуждает слабо (биение, погрешность изготовления) — предупреждение.
                    string text = $"Собственная частота {m + 1}: {fn:0.#} Гц совпадает с «{name.ToLowerInvariant()}» {fe:0.#} Гц (отстройка {100 * margin:0} % < {100 * required:0} %).";
                    (name.StartsWith("Зубцовая") ? resonances : warnings).Add(text);
                }
            }
            modes.Add(new TorsionMode(m + 1, fn, nearest));
        }
        return new TorsionResult
        {
            Masses = masses.Select(x => new TorsionMass(x.name, x.j)).ToList(),
            Springs = springs.Select(x => new TorsionSpring(x.name, x.k)).ToList(),
            Modes = modes, Excitations = exc.Select(e => new TorsionExcitation(e.name, e.f, 0)).ToList(),
            RequiredMargin = required, Resonances = resonances, Warnings = warnings,
        };
    }

    /// <summary>Собственные значения симметричной матрицы (метод вращений Якоби).</summary>
    public static double[] Jacobi(double[,] a)
    {
        int n = a.GetLength(0);
        var m = (double[,])a.Clone();
        for (int sweep = 0; sweep < 100; sweep++)
        {
            double off = 0;
            for (int p = 0; p < n; p++) for (int q = p + 1; q < n; q++) off += m[p, q] * m[p, q];
            double diag = 0;
            for (int p = 0; p < n; p++) diag += m[p, p] * m[p, p];
            if (off <= 1e-28 * Math.Max(diag, 1e-300)) break;
            for (int p = 0; p < n; p++)
                for (int q = p + 1; q < n; q++)
                {
                    if (Math.Abs(m[p, q]) < 1e-300) continue;
                    double theta = (m[q, q] - m[p, p]) / (2 * m[p, q]);
                    double t = Math.Sign(theta == 0 ? 1 : theta) / (Math.Abs(theta) + Math.Sqrt(theta * theta + 1));
                    double c = 1 / Math.Sqrt(t * t + 1), s = t * c;
                    for (int k = 0; k < n; k++)
                    {
                        double mkp = m[k, p], mkq = m[k, q];
                        m[k, p] = c * mkp - s * mkq; m[k, q] = s * mkp + c * mkq;
                    }
                    for (int k = 0; k < n; k++)
                    {
                        double mpk = m[p, k], mqk = m[q, k];
                        m[p, k] = c * mpk - s * mqk; m[q, k] = s * mpk + c * mqk;
                    }
                }
        }
        return Enumerable.Range(0, n).Select(i => m[i, i]).ToArray();
    }
}
