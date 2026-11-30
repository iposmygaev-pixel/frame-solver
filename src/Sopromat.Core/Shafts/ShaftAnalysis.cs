using Sopromat.Core.Analysis;
using Sopromat.Core.Model;
using Sopromat.Core.Results;

namespace Sopromat.Core.Shafts;

/// <summary>
/// Расчёт вала: изгиб в двух плоскостях — метод перемещений (<see cref="StaticAnalysis"/>) для каждой плоскости,
/// кручение — по равновесию моментов вдоль оси; проверка расчётных сечений.
/// </summary>
public static partial class ShaftAnalysis
{
    private const double Tol = 1e-9;

    public static IReadOnlyList<string> Validate(Shaft shaft)
    {
        var e = new List<string>();
        if (shaft.Steps.Count == 0) { e.Add("Задайте ступени вала."); return e; }
        for (int i = 0; i < shaft.Steps.Count; i++)
        {
            var s = shaft.Steps[i];
            if (!(s.Length > 0) || !(s.Diameter > 0)) e.Add($"Ступень {i + 1}: длина и диаметр должны быть положительными.");
            if (s.Bore < 0 || s.Bore >= s.Diameter) e.Add($"Ступень {i + 1}: отверстие должно быть меньше диаметра.");
            if (s.FilletRight < 0 || s.ChamferLeft < 0 || s.ChamferRight < 0) e.Add($"Ступень {i + 1}: галтель и фаски не могут быть отрицательными.");
        }
        if (!(shaft.Material.E > 0)) e.Add("Материал: задайте модуль упругости.");
        double length = shaft.Length;
        if (shaft.Bearings.Count < 2) e.Add("Нужны две опоры (подшипника).");
        foreach (var b in shaft.Bearings.Where(b => b.X < -Tol || b.X > length + Tol))
            e.Add($"Опора в x = {b.X * 1e3:0.#} мм — вне вала.");
        if (shaft.Bearings.GroupBy(b => Math.Round(b.X, 9)).Any(g => g.Count() > 1)) e.Add("Две опоры в одном сечении.");
        if (shaft.Bearings.Count(b => b.Axial) > 1) e.Add("Осевую силу воспринимает только одна опора — отметьте одну.");
        var md = shaft.Design.Modes;
        if (md.Any(m => !(m.Share >= 0) || !(m.Factor > 0)) || md.Count > 0 && !(md.Sum(m => m.Share) > 0))
            e.Add("Режимы нагружения: доли времени — неотрицательные (хотя бы одна больше нуля), коэффициенты — положительные.");
        if (!(shaft.Design.PeakFactor >= 1)) e.Add("Коэффициент перегрузки Kп не может быть меньше 1.");
        foreach (var l in shaft.Loads.Where(l => l.Mass < 0 || l.Module < 0))
            e.Add($"Нагрузка в x = {l.X * 1e3:0.#} мм: масса и модуль не могут быть отрицательными.");
        foreach (var b in shaft.Bearings.Where(b => b.C < 0 || b.C0 < 0))
            e.Add($"Опора в x = {b.X * 1e3:0.#} мм: грузоподъёмность не может быть отрицательной.");
        foreach (var l in shaft.Loads.Where(l => l.X < -Tol || l.X > length + Tol))
            e.Add($"Нагрузка в x = {l.X * 1e3:0.#} мм — вне вала.");
        foreach (var j in shaft.Joints)
        {
            if (j.Start < -Tol || j.End > length + Tol || j.Length < 0) e.Add($"{JointName(j.Kind)} в x = {j.Start * 1e3:0.#} мм выходит за вал.");
            if (j.Kind is JointKind.Keyway or JointKind.RingGroove && !(j.Depth > 0)) e.Add($"{JointName(j.Kind)}: задайте глубину.");
            if (j.Kind == JointKind.Keyway && !(j.Width > 0)) e.Add("Шпоночный паз: задайте ширину.");
            if (j.Start >= -Tol && j.Start <= length + Tol && shaft.Steps.All(s => s.Diameter > 0))
            {
                double d = shaft.DiameterAt(Math.Clamp(j.Start + j.Length / 2, 0, length - 1e-12));
                // Ослабление не может «съесть» сечение: иначе W ≤ 0 и запасы теряют смысл.
                if (j.Kind != JointKind.PressFit && j.Depth >= 0.3 * d)
                    e.Add($"{JointName(j.Kind)} в x = {j.Start * 1e3:0.#} мм: глубина {j.Depth * 1e3:0.#} мм слишком велика для ⌀{d * 1e3:0.#}.");
                if (j.Kind == JointKind.Keyway && j.Width >= d)
                    e.Add($"Шпоночный паз в x = {j.Start * 1e3:0.#} мм шире вала.");
                if (j.Kind == JointKind.PressFit && j.HubDiameter > 0 && j.HubDiameter <= d)
                    e.Add($"Посадка в x = {j.Start * 1e3:0.#} мм: наружный диаметр ступицы ⌀{j.HubDiameter * 1e3:0.#} должен быть больше вала ⌀{d * 1e3:0.#}.");
                if (j.Kind is JointKind.Keyway && j.KeyHeight > 0 && j.KeyHeight <= j.Depth)
                    e.Add($"Шпонка в x = {j.Start * 1e3:0.#} мм: высота h должна быть больше глубины паза t1.");
            }
        }
        double tSum = shaft.Loads.Sum(l => l.T), tMax = shaft.Loads.Select(l => Math.Abs(l.T)).DefaultIfEmpty(0).Max();
        if (Math.Abs(tSum) > 1e-6 * Math.Max(tMax, 1))
            e.Add($"Крутящие моменты не уравновешены (сумма {tSum:0.###} Н·м): подводимый момент должен равняться снимаемому.");
        return e;
    }

    /// <summary>Наибольший коэффициент длительных режимов (1, если режимы не заданы).</summary>
    public static double LongTermFactor(ShaftDesign d) => d.Modes.Count == 0 ? 1 : d.Modes.Where(m => m.Share > 0).Select(m => m.Factor).DefaultIfEmpty(1).Max();

    /// <summary>
    /// Коэффициент эквивалентности для подшипника: (Σ tᵢ·kᵢᵖ / Σ tᵢ)^(1/p) / kmax — во сколько раз эквивалентная
    /// нагрузка меньше нагрузки наибольшего режима.
    /// </summary>
    public static double EquivalenceFactor(ShaftDesign d, double p)
    {
        if (d.Modes.Count == 0) return 1;
        double total = d.Modes.Sum(m => m.Share), kMax = LongTermFactor(d);
        double mean = Math.Pow(d.Modes.Sum(m => m.Share * Math.Pow(m.Factor, p)) / total, 1 / p);
        return mean / kMax;
    }

    public static string JointName(JointKind k) => k switch
    {
        JointKind.Keyway => "Шпоночный паз",
        JointKind.StraightSpline => "Шлицы прямобочные",
        JointKind.InvoluteSpline => "Шлицы эвольвентные",
        JointKind.PressFit => "Посадка с натягом",
        _ => "Канавка под стопорное кольцо",
    };

    public static ShaftResult Run(Shaft shaft)
    {
        var errors = Validate(shaft);
        if (errors.Count > 0) throw new ModelValidationException(errors);

        // Режимы нагружения: расчёт — на наибольшую длительную нагрузку (линейная задача — нагрузки умножаются на k).
        double kMax = LongTermFactor(shaft.Design);
        if (Math.Abs(kMax - 1) > 1e-12)
        {
            var scaled = shaft.Clone();
            foreach (var l in scaled.Loads) { l.Fv *= kMax; l.Fh *= kMax; l.Fa *= kMax; l.Mv *= kMax; l.Mh *= kMax; l.T *= kMax; }
            shaft = scaled;
        }

        // Узлы расчётной схемы: границы ступеней, опоры, нагрузки, границы соединений.
        var xs = new List<double> { 0, shaft.Length };
        for (int i = 1; i < shaft.Steps.Count; i++) xs.Add(shaft.StepStart(i));
        xs.AddRange(shaft.Bearings.Select(b => b.X));
        xs.AddRange(shaft.Loads.Select(l => l.X));
        foreach (var j in shaft.Joints) { xs.Add(j.Start); xs.Add(j.End); }
        xs.Sort();
        var points = new List<double>();
        foreach (var x in xs)
        {
            double c = Math.Clamp(x, 0, shaft.Length);
            if (points.Count == 0 || c - points[^1] > 1e-7) points.Add(c);
        }

        int axial = Math.Max(0, shaft.Bearings.FindIndex(b => b.Axial));
        double[]? springs = null;
        LoadCaseResult rv, rh;
        int NodeOf(double x) => points.FindIndex(p => Math.Abs(p - Math.Clamp(x, 0, shaft.Length)) < 1e-7) + 1;
        void Solve()
        {
            rv = StaticAnalysis.Run(PlaneModel(shaft, points, axial, l => (l.Fa, l.Fv, l.Mv), springs)).LoadCases[0];
            rh = StaticAnalysis.Run(PlaneModel(shaft, points, axial, l => (0, l.Fh, l.Mh), springs)).LoadCases[0];
        }
        Solve();
        // Податливость опор: жёсткость подшипника зависит от нагрузки (контакт Герца) — уточняем по реакциям.
        if (shaft.Design.BearingCompliance)
            for (int it = 0; it < 3; it++)
            {
                springs = shaft.Bearings.Select(b =>
                {
                    int node = NodeOf(b.X);
                    double r = Math.Sqrt(Math.Pow(rv!.Reaction(node).Ry, 2) + Math.Pow(rh!.Reaction(node).Ry, 2));
                    return ShaftStandards.RadialStiffness(b, r, shaft.DiameterAt(Math.Clamp(b.X, 0, shaft.Length - 1e-12)));
                }).ToArray();
                Solve();
            }

        // Крутящий момент в сечении — сумма моментов, приложенных левее.
        var torques = shaft.Loads.Where(l => l.T != 0).OrderBy(l => l.X).ToList();
        double Torque(double x, Side side) => torques.Where(l => side == Side.Right ? l.X <= x + 1e-9 : l.X < x - 1e-9).Sum(l => l.T);

        // Эпюры: на каждом участке — точки по длине, на границах — значения слева и справа.
        var stations = new List<ShaftStation>();
        ShaftStation At(int bar, double local, Side side)
        {
            var bv = rv.Bars[bar + 1]; var bh = rh.Bars[bar + 1];
            double x = points[bar] + local;
            return new ShaftStation(x, bv.Evaluate(Quantity.M, local, side), bh.Evaluate(Quantity.M, local, side), Torque(x, side),
                bv.Evaluate(Quantity.N, local, side), bv.Evaluate(Quantity.Deflection, local), bh.Evaluate(Quantity.Deflection, local));
        }
        const int perBar = 24;
        for (int b = 0; b + 1 < points.Count; b++)
        {
            double len = points[b + 1] - points[b];
            for (int k = 0; k <= perBar; k++)
                stations.Add(At(b, len * k / perBar, k == perBar ? Side.Left : Side.Right));
        }

        // Угол закручивания: φ(x) = ∫ T / (G·Ip) dx от левого торца.
        double gMod = shaft.Material.E / (2 * (1 + shaft.Design.Poisson)), phi = 0;
        for (int i = 0; i < stations.Count; i++)
        {
            if (i > 0)
            {
                double dx = stations[i].X - stations[i - 1].X;
                if (dx > 0)
                {
                    var st = shaft.Steps[shaft.StepAt((stations[i].X + stations[i - 1].X) / 2)];
                    double ip = Math.PI * (Math.Pow(st.Diameter, 4) - Math.Pow(st.Bore, 4)) / 32;
                    phi += stations[i - 1].T / (gMod * ip) * dx;
                }
            }
            stations[i] = stations[i] with { Phi = phi };
        }

        // Значения в сечении x (наибольшие по модулю слева и справа).
        (double m, double t, double n) Forces(double x)
        {
            var near = stations.Where(s => Math.Abs(s.X - x) < 1e-7).ToList();
            if (near.Count == 0)
            {
                int bar = Math.Clamp(points.FindLastIndex(p => p <= x), 0, points.Count - 2);
                near.Add(At(bar, x - points[bar], Side.Right));
            }
            return (near.Max(s => s.M), near.MaxBy(s => Math.Abs(s.T)).T, near.MaxBy(s => Math.Abs(s.N)).N);
        }

        var reactions = shaft.Bearings.Select((b, i) =>
        {
            int node = points.FindIndex(p => Math.Abs(p - Math.Clamp(b.X, 0, shaft.Length)) < 1e-7) + 1;
            var v = rv.Reaction(node); var h = rh.Reaction(node);
            return new ShaftReaction(i, b.X, v.Ry, h.Ry, i == axial ? v.Rx : 0, rv.Displacements[node].Rz, rh.Displacements[node].Rz);
        }).ToList();

        var sections = Sections(shaft, Forces, stations);
        var mat = shaft.Material;
        double ultimate = mat.UltimateStrength;
        double s1 = shaft.Design.SigmaMinus1 > 0 ? shaft.Design.SigmaMinus1 : 0.43 * ultimate;
        double t1 = shaft.Design.TauMinus1 > 0 ? shaft.Design.TauMinus1 : 0.58 * s1;
        var warnings = new List<string>();
        if (!shaft.Bearings.Any(b => b.Axial))
            warnings.Add("Осевая опора не отмечена: осевую силу воспринимает опора A.");
        if (!(ultimate > 0) && shaft.Design.SigmaMinus1 <= 0) warnings.Add("Не задано σв материала — расчёт на выносливость невозможен.");
        if (!(mat.YieldStrength > 0)) warnings.Add("Не задано σт материала — статическая проверка невозможна.");
        foreach (var (s, i) in shaft.Steps.Select((s, i) => (s, i)).Take(shaft.Steps.Count - 1))
            if (Math.Abs(s.Diameter - shaft.Steps[i + 1].Diameter) > 1e-9 && s.FilletRight <= 0)
                warnings.Add($"Переход ступеней {i + 1}–{i + 2} без галтели: принят радиус {StressConcentration.SharpRadius * 1e3:0.#} мм (острый угол).");

        var checkedSections = sections.Select(s => Check(s, shaft, s1, t1)).ToList();

        // Прогиб от собственного веса и масс деталей — для критической частоты (метод Рэлея).
        // Без плотности материала собственный вес не задать — частота считается только по массам деталей (если они есть).
        double? critical = null;
        bool hasDensity = shaft.Material.Density > 0;
        if (hasDensity || shaft.Loads.Any(l => l.Mass > 0))
        {
            var gravity = PlaneModel(shaft, points, axial, l => (0, -l.Mass * StaticAnalysis.Gravity, 0), springs);
            gravity.LoadCases[0].SelfWeight = hasDensity;
            var rg = StaticAnalysis.Run(gravity).LoadCases[0];
            var curve = new List<(double x, double y)>();
            for (int b = 0; b + 1 < points.Count; b++)
            {
                var bar = rg.Bars[b + 1];
                for (int k = 0; k <= 12; k++) curve.Add((points[b] + bar.Length * k / 12, bar.Evaluate(Quantity.Deflection, bar.Length * k / 12)));
            }
            critical = ShaftChecks.CriticalSpeed(shaft, curve);
        }
        if (shaft.Design.Speed <= 0) warnings.Add("Не задана частота вращения — ресурс подшипников в часах и запас по резонансу не проверяются.");

        return new ShaftResult
        {
            Joints = ShaftChecks.Joints(shaft, stations),
            Bearings = ShaftChecks.Bearings(shaft, reactions),
            Stiffness = ShaftChecks.Stiffness(shaft, stations, critical),
            Stations = stations, Reactions = reactions, Sections = checkedSections,
            AllowableStress = mat.YieldStrength / shaft.Design.StaticSafety,
            LoadFactor = kMax, PeakFactor = shaft.Design.PeakFactor,
            RequiredFatigueSafety = shaft.Design.FatigueSafety, SigmaMinus1 = s1, TauMinus1 = t1, Warnings = warnings,
        };
    }

    /// <summary>Модель одной плоскости изгиба: стержни между точками, опоры, узловые нагрузки.</summary>
    private static StructuralModel PlaneModel(Shaft shaft, List<double> points, int axialBearing,
        Func<ShaftLoad, (double fx, double fy, double mz)> component, double[]? springs = null)
    {
        var m = new StructuralModel { Units = UnitPreset.Mechanical };
        var mat = m.AddMaterial(shaft.Material.Clone());
        foreach (var x in points) m.AddNode(x, 0);
        var sections = new Dictionary<int, int>();
        for (int i = 0; i + 1 < points.Count; i++)
        {
            int step = shaft.StepAt((points[i] + points[i + 1]) / 2);
            if (!sections.TryGetValue(step, out int sid))
            {
                var s = shaft.Steps[step];
                sid = sections[step] = m.AddSection(Round(step + 1, s.Diameter, s.Bore)).Id;
            }
            m.Bars.Add(new Bar { Id = i + 1, StartNodeId = i + 1, EndNodeId = i + 2, MaterialId = mat.Id, SectionId = sid });
        }
        for (int i = 0; i < shaft.Bearings.Count; i++)
        {
            int node = points.FindIndex(p => Math.Abs(p - Math.Clamp(shaft.Bearings[i].X, 0, shaft.Length)) < 1e-7) + 1;
            // Жёсткая опора или пружина с радиальной жёсткостью подшипника.
            m.AddSupport(springs is null
                ? new Support { NodeId = node, FixX = i == axialBearing, FixY = true }
                : new Support { NodeId = node, FixX = i == axialBearing, SpringY = springs[i] });
        }
        var lc = m.AddLoadCase("Нагрузки вала");
        foreach (var l in shaft.Loads)
        {
            var (fx, fy, mz) = component(l);
            if (fx == 0 && fy == 0 && mz == 0) continue;
            int node = points.FindIndex(p => Math.Abs(p - Math.Clamp(l.X, 0, shaft.Length)) < 1e-7) + 1;
            lc.Loads.Add(new NodalLoad(node, fx, fy, mz));
        }
        return m;
    }

    /// <summary>Круглое сечение с отверстием.</summary>
    public static Section Round(int id, double d, double bore)
    {
        double a = Math.PI * (d * d - bore * bore) / 4, i = Math.PI * (Math.Pow(d, 4) - Math.Pow(bore, 4)) / 64;
        return new Section(id, bore > 0 ? $"⌀{d * 1e3:0.#}/⌀{bore * 1e3:0.#}" : $"⌀{d * 1e3:0.#}", a, i, i / (d / 2));
    }

    // ---- Расчётные сечения ----

    private sealed record Raw(string Name, ShaftSectionKind Kind, double X, double D, double A, double W, double Wp,
        double KSigma, double KTau, double? Alpha, bool IncludesSize, string Basis);
}
