using Sopromat.Core.Model;
using Sopromat.Core.Results;

namespace Sopromat.Core.Analysis;

/// <summary>
/// Линейный статический расчёт плоской стержневой системы методом перемещений (МКЭ).
/// Статически определимые и неопределимые системы решаются одинаково.
/// </summary>
public static class StaticAnalysis
{

    public static AnalysisResult Run(StructuralModel model)
    {
        ModelValidator.Validate(model);

        var sys = new SystemAssembly(model);
        sys.Factor();
        var nodes = sys.Nodes;
        int nn = nodes.Count, ndof = 3 * nn;
        var nodeIndex = sys.NodeIndex;
        var nodeById = sys.NodeById;
        var elements = sys.Elements;
        var elementDofs = sys.ElementDofs;
        var nodeAxes = sys.NodeAxes;
        var restrained = sys.Restrained;
        var springs = sys.Springs;
        var inactive = sys.Inactive;
        var freeDofs = sys.FreeDofs;
        var kff = sys.Kff;
        var restrainedRows = sys.RestrainedRows;
        var nodeAt = sys.NodeAt;
        int Dof(int node, int c) => sys.Dof(node, c);
        bool Rotated(int node) => sys.Rotated(node);

        // ---- Загружения и сочетания ----
        var cases = model.LoadCases.Select(c => (c.Id, c.Name, combo: false, loads: LoadsOf(model, c))).ToList();
        var caseById = model.LoadCases.ToDictionary(c => c.Id);
        foreach (var c in model.Combinations)
        {
            var loads = c.Terms.SelectMany(t => LoadsOf(model, caseById[t.LoadCaseId]).Select(l => l.Scaled(t.Factor))).ToList();
            cases.Add((c.Id, c.Name, true, (IReadOnlyList<Load>)loads));
        }

        var warnings = new List<string>();
        var caseResults = new List<LoadCaseResult>();
        var comboResults = new List<LoadCaseResult>();
        var noLoads = Array.Empty<Load>();

        foreach (var (id, name, combo, loads) in cases)
        {
            var f = new double[ndof];
            foreach (var n in loads.OfType<NodalLoad>())
            {
                int i = nodeIndex[n.NodeId];
                f[Dof(i, 0)] += n.Fx; f[Dof(i, 1)] += n.Fy; f[Dof(i, 2)] += n.Mz;
            }

            // Нагрузки на стержни, сгруппированные по стержню (а не перебор всех нагрузок для каждого стержня).
            var byBar = loads.Where(l => Editing.ModelEditing.BarOf(l) is not null)
                .GroupBy(l => Editing.ModelEditing.BarOf(l)!.Value)
                .ToDictionary(g => g.Key, g => (IEnumerable<Load>)g.ToList());
            var localLoads = new LocalLoadSet[elements.Count];
            var fullLocal = new double[elements.Count][];
            for (int e = 0; e < elements.Count; e++)
            {
                localLoads[e] = elements[e].BuildLocalLoads(byBar.GetValueOrDefault(elements[e].Bar.Id, noLoads));
                fullLocal[e] = elements[e].EquivalentLoads(localLoads[e]);
                var fg = elements[e].GlobalLoads(fullLocal[e]);
                for (int i = 0; i < 6; i++) f[elementDofs[e][i]] += fg[i];
            }

            for (int d = 0; d < ndof; d++)
                if (inactive[d] && f[d] != 0)
                    throw new ModelValidationException(new[]
                    {
                        $"Загружение «{name}»: сосредоточенный момент приложен к узлу {nodes[nodeAt[d / 3]].Id}, " +
                        "в котором все стержни примыкают шарнирно. Приложите момент к стержню или уберите шарнир.",
                    });

            for (int i = 0; i < nn; i++)
                if (Rotated(i)) RotateVector(f, Dof(i, 0), nodeAxes[i].c, nodeAxes[i].s);

            // Заданные смещения опор: перемещения закреплённых направлений известны, их влияние — в правую часть.
            var u = new double[ndof];
            foreach (var sd in loads.OfType<SupportDisplacement>())
            {
                int i = nodeIndex[sd.NodeId];
                var given = new[] { sd.Dx, sd.Dy, sd.Rz };
                if (Rotated(i)) RotateVector(given, 0, nodeAxes[i].c, nodeAxes[i].s);
                for (int c = 0; c < 3; c++)
                {
                    if (Math.Abs(given[c]) < 1e-15) continue;
                    int d = Dof(i, c);
                    if (!restrained[d])
                        throw new ModelValidationException(new[]
                        {
                            $"Загружение «{name}»: смещение опоры в узле {sd.NodeId} задано по незакреплённому направлению " +
                            $"({(c == 0 ? "X" : c == 1 ? "Y" : "поворот")} в осях опоры).",
                        });
                    u[d] += given[c];
                }
            }
            foreach (var (d, row) in restrainedRows)
                if (u[d] != 0)
                    foreach (var (j, kdj) in row)
                        if (sys.FreeIndex[j] >= 0) f[j] -= kdj * u[d];

            var uf = kff.Solve(freeDofs.Select(d => f[d]).ToArray());
            for (int i = 0; i < freeDofs.Count; i++) u[freeDofs[i]] = uf[i];

            // Реакции в осях опор: R = K·U − F по закреплённым направлениям, −k·u по пружинам.
            var reactions = new List<SupportReaction>();
            foreach (var s in model.Supports)
            {
                int i = nodeIndex[s.NodeId];
                var r = new double[3];
                for (int c = 0; c < 3; c++)
                {
                    int d = Dof(i, c);
                    if (restrained[d])
                    {
                        double v = -f[d];
                        if (restrainedRows.TryGetValue(d, out var row))
                            foreach (var (j, kij) in row) v += kij * u[j];
                        r[c] = v;
                    }
                    else if (springs[d] > 0) r[c] = -springs[d] * u[d];
                }
                var (cs, sn) = nodeAxes[i];
                reactions.Add(new SupportReaction(s.NodeId, cs * r[0] - sn * r[1], sn * r[0] + cs * r[1], r[2], r[0], r[1]));
            }

            // Перемещения узлов обратно в глобальные оси.
            for (int i = 0; i < nn; i++)
                if (Rotated(i)) RotateVector(u, Dof(i, 0), nodeAxes[i].c, -nodeAxes[i].s);

            var displacements = new Dictionary<int, NodeDisplacement>();
            for (int i = 0; i < nn; i++)
                displacements[nodes[i].Id] = new NodeDisplacement(nodes[i].Id, u[Dof(i, 0)], u[Dof(i, 1)], u[Dof(i, 2)]);

            var bars = new Dictionary<int, BarResult>();
            for (int e = 0; e < elements.Count; e++)
            {
                var ug = elementDofs[e].Select(d => u[d]).ToArray();
                var (ul, endForces) = elements[e].Recover(ug, fullLocal[e]);
                bars[elements[e].Bar.Id] = new BarResult(elements[e], localLoads[e], ul, endForces);
            }

            var eq = Equilibrium(loads, nodeById, elements, localLoads, reactions);
            // Мгновенно изменяемая система проходит разложение (ведущий элемент — шум округления, но не ноль) и даёт
            // «решение» с огромными усилиями, которое не уравновешивает нагрузку. Невязка больше 0.1 % приложенной
            // нагрузки — не погрешность, а отказ: сообщаем об изменяемости вместо неверных чисел.
            double applied = AppliedMagnitude(loads, elements, localLoads);
            double size = Math.Max(1, nodes.Max(n => Math.Max(Math.Abs(n.X), Math.Abs(n.Y))));
            if (applied > 0 && (Math.Abs(eq.Fx) + Math.Abs(eq.Fy) > 1e-3 * applied || Math.Abs(eq.Mz) > 1e-3 * applied * size))
                throw new MechanismException($"Система мгновенно изменяема: при загружении «{name}» реакции не уравновешивают нагрузку " +
                    $"(невязка {Math.Abs(eq.Fx) + Math.Abs(eq.Fy):0.#} Н, {Math.Abs(eq.Mz):0.#} Н·м). Проверьте опоры и шарниры: " +
                    "узел на одном шарнирном стержне, три шарнира на одной прямой, опорные связи, пересекающиеся в одной точке.");
            // Масштаб невязки — наибольшие силы в схеме: и реакции, и усилия в стержнях (у длинных ферм пояса
            // нагружены в сотни раз сильнее опор, и округление считается от них).
            double internalMax = bars.Values.Count == 0 ? 0 : bars.Values.Max(b => Math.Max(Math.Abs(b.Start.N) + Math.Abs(b.Start.Q), Math.Abs(b.End.N) + Math.Abs(b.End.Q)));
            double scale = Math.Max(1, loads.Count == 0 ? 1 : Math.Max(reactions.Sum(r => Math.Abs(r.Rx) + Math.Abs(r.Ry)), internalMax));
            if (Math.Abs(eq.Fx) + Math.Abs(eq.Fy) > 1e-6 * scale)
                warnings.Add($"«{name}»: невязка равновесия {eq.Fx:E2} / {eq.Fy:E2} Н — проверьте схему (возможна плохая обусловленность).");

            var result = new LoadCaseResult
            {
                Id = id, Name = name, IsCombination = combo,
                Displacements = displacements, Reactions = reactions, Bars = bars, Equilibrium = eq,
            };
            (combo ? comboResults : caseResults).Add(result);
        }

        return new AnalysisResult(caseResults, comboResults, warnings);
    }

    /// <summary>Ускорение свободного падения, м/с².</summary>
    public const double Gravity = 9.81;

    /// <summary>
    /// Все нагрузки загружения, включая собственный вес (если он включён):
    /// q = −ρ·g·A по глобальной Y на каждом стержне.
    /// </summary>
    public static IReadOnlyList<Load> LoadsOf(StructuralModel model, LoadCase loadCase)
    {
        if (!loadCase.SelfWeight) return loadCase.Loads;
        var materials = model.Materials.ToDictionary(m => m.Id);
        var sections = model.Sections.ToDictionary(s => s.Id);
        var loads = new List<Load>(loadCase.Loads);
        foreach (var bar in model.Bars)
        {
            double q = materials[bar.MaterialId].Density * Gravity * sections[bar.SectionId].A;
            if (q > 0) loads.Add(BarDistributedLoad.Uniform(bar.Id, -q));
        }
        return loads;
    }

    /// <summary>K ← Rᵀ·K·R для поступательных степеней свободы узла (оси опоры повёрнуты на угол α).</summary>
    internal static void RotateNodeAxes(double[,] k, int p, double c, double s)
    {
        int n = k.GetLength(0), q = p + 1;
        for (int r = 0; r < n; r++)
        {
            double a = k[r, p], b = k[r, q];
            k[r, p] = a * c + b * s; k[r, q] = -a * s + b * c;
        }
        for (int r = 0; r < n; r++)
        {
            double a = k[p, r], b = k[q, r];
            k[p, r] = a * c + b * s; k[q, r] = -a * s + b * c;
        }
    }

    /// <summary>Поворот пары компонент вектора: (a, b) → (c·a + s·b, −s·a + c·b).</summary>
    internal static void RotateVector(double[] v, int p, double c, double s)
    {
        double a = v[p], b = v[p + 1];
        v[p] = a * c + b * s; v[p + 1] = -a * s + b * c;
    }

    /// <summary>Сумма модулей приложенных сил загружения, Н (масштаб для проверки равновесия).</summary>
    private static double AppliedMagnitude(IReadOnlyList<Load> loads, List<FrameElement> elements, LocalLoadSet[] localLoads)
    {
        double sum = loads.OfType<NodalLoad>().Sum(n => Math.Abs(n.Fx) + Math.Abs(n.Fy));
        for (int e = 0; e < elements.Count; e++)
        {
            sum += localLoads[e].Points.Sum(p => Math.Abs(p.Px) + Math.Abs(p.Py));
            foreach (var d in localLoads[e].Distributed)
                sum += Gauss.Integrate(d.A, d.B, s => Math.Abs(d.Qx(s)) + Math.Abs(d.Qy(s)));
        }
        return sum;
    }

    private static EquilibriumResidual Equilibrium(IReadOnlyList<Load> loads, Dictionary<int, Node> nodes,
        List<FrameElement> elements, LocalLoadSet[] localLoads, List<SupportReaction> reactions)
    {
        double fx = 0, fy = 0, mz = 0;
        void Add(double x, double y, double gx, double gy, double m)
        {
            fx += gx; fy += gy; mz += x * gy - y * gx + m;
        }

        foreach (var n in loads.OfType<NodalLoad>())
            Add(nodes[n.NodeId].X, nodes[n.NodeId].Y, n.Fx, n.Fy, n.Mz);
        foreach (var r in reactions)
            Add(nodes[r.NodeId].X, nodes[r.NodeId].Y, r.Rx, r.Ry, r.Mz);

        for (int e = 0; e < elements.Count; e++)
        {
            var el = elements[e];
            foreach (var p in localLoads[e].Points)
            {
                var (gx, gy) = el.ToGlobal(p.Px, p.Py);
                Add(el.X1 + p.A * el.Cos, el.Y1 + p.A * el.Sin, gx, gy, p.M);
            }
            foreach (var d in localLoads[e].Distributed)
            {
                double Gx(double s) => el.ToGlobal(d.Qx(s), d.Qy(s)).x;
                double Gy(double s) => el.ToGlobal(d.Qx(s), d.Qy(s)).y;
                fx += Gauss.Integrate(d.A, d.B, Gx);
                fy += Gauss.Integrate(d.A, d.B, Gy);
                mz += Gauss.Integrate(d.A, d.B, s =>
                    (el.X1 + s * el.Cos) * Gy(s) - (el.Y1 + s * el.Sin) * Gx(s));
            }
        }
        return new EquilibriumResidual(fx, fy, mz);
    }
}
