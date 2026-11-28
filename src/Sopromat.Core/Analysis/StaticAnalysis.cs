using Sopromat.Core.Model;
using Sopromat.Core.Results;

namespace Sopromat.Core.Analysis;

/// <summary>
/// Линейный статический расчёт плоской стержневой системы методом перемещений (МКЭ).
/// Статически определимые и неопределимые системы решаются одинаково.
/// </summary>
public static class StaticAnalysis
{
    private static readonly string[] DofNames = { "перемещение по X", "перемещение по Y", "поворот" };

    public static AnalysisResult Run(StructuralModel model)
    {
        ModelValidator.Validate(model);

        var nodes = model.Nodes;
        int nn = nodes.Count, ndof = 3 * nn;
        var nodeIndex = new Dictionary<int, int>();
        for (int i = 0; i < nn; i++) nodeIndex[nodes[i].Id] = i;
        var nodeById = nodes.ToDictionary(n => n.Id);
        var materials = model.Materials.ToDictionary(m => m.Id);
        var sections = model.Sections.ToDictionary(s => s.Id);

        var elements = model.Bars.Select(b => new FrameElement(b, nodeById[b.StartNodeId], nodeById[b.EndNodeId],
            materials[b.MaterialId], sections[b.SectionId])).ToList();
        var elementNodes = elements.Select(e => (n1: nodeIndex[e.Bar.StartNodeId], n2: nodeIndex[e.Bar.EndNodeId])).ToList();

        // ---- Нумерация степеней свободы: узлы упорядочены для узкой ленты ----
        var position = NodeOrdering.ReverseCuthillMcKee(nn, elementNodes.Select(x => (x.n1, x.n2)));
        int Dof(int node, int c) => 3 * position[node] + c;
        var elementDofs = elementNodes.Select(x => new[]
        {
            Dof(x.n1, 0), Dof(x.n1, 1), Dof(x.n1, 2), Dof(x.n2, 0), Dof(x.n2, 1), Dof(x.n2, 2),
        }).ToList();

        // ---- Опоры: оси узлов (наклонные опоры), связи, пружины ----
        var nodeAxes = new (double c, double s)[nn];
        for (int i = 0; i < nn; i++) nodeAxes[i] = (1, 0);
        var restrained = new bool[ndof];
        var springs = new double[ndof];
        foreach (var s in model.Supports)
        {
            int i = nodeIndex[s.NodeId];
            if (s.Angle != 0)
            {
                double a = s.Angle * Math.PI / 180;
                nodeAxes[i] = (Math.Cos(a), Math.Sin(a));
            }
            restrained[Dof(i, 0)] = s.FixX; restrained[Dof(i, 1)] = s.FixY; restrained[Dof(i, 2)] = s.FixRz;
            springs[Dof(i, 0)] = s.SpringX; springs[Dof(i, 1)] = s.SpringY; springs[Dof(i, 2)] = s.SpringRz;
        }
        bool Rotated(int node) => nodeAxes[node] != (1, 0);

        // Матрицы элементов в осях узлов (для узлов с наклонной опорой — в осях опоры).
        var stiffness = new double[elements.Count][,];
        var diagonal = new double[ndof];
        for (int e = 0; e < elements.Count; e++)
        {
            var ke = elements[e].GlobalStiffness();
            var (n1, n2) = elementNodes[e];
            if (Rotated(n1)) RotateNodeAxes(ke, 0, nodeAxes[n1].c, nodeAxes[n1].s);
            if (Rotated(n2)) RotateNodeAxes(ke, 3, nodeAxes[n2].c, nodeAxes[n2].s);
            stiffness[e] = ke;
            for (int i = 0; i < 6; i++) diagonal[elementDofs[e][i]] += ke[i, i];
        }

        // Узлы, где все стержни примыкают шарнирно (фермы): поворот узла не имеет жёсткости
        // и ни на что не влияет — исключаем его из системы.
        var inactive = new bool[ndof];
        for (int i = 0; i < nn; i++)
        {
            int d = Dof(i, 2);
            if (!restrained[d] && diagonal[d] == 0 && springs[d] == 0) inactive[d] = true;
        }

        // Свободные степени свободы сохраняют порядок — ширина ленты не растёт.
        var freeIndex = new int[ndof];
        var freeDofs = new List<int>();
        for (int d = 0; d < ndof; d++)
        {
            if (restrained[d] || inactive[d]) { freeIndex[d] = -1; continue; }
            freeIndex[d] = freeDofs.Count;
            freeDofs.Add(d);
        }
        int bandwidth = 0;
        foreach (var dofs in elementDofs)
        {
            var f = dofs.Select(d => freeIndex[d]).Where(x => x >= 0).ToList();
            if (f.Count > 1) bandwidth = Math.Max(bandwidth, f.Max() - f.Min());
        }

        // ---- Сборка: лента для свободных степеней свободы, разреженные строки — для закреплённых (реакции) ----
        var kff = new BandedCholesky(freeDofs.Count, bandwidth);
        var restrainedRows = new Dictionary<int, Dictionary<int, double>>();
        for (int e = 0; e < elements.Count; e++)
        {
            var ke = stiffness[e];
            var dofs = elementDofs[e];
            for (int i = 0; i < 6; i++)
            {
                int di = dofs[i];
                if (restrained[di])
                {
                    if (!restrainedRows.TryGetValue(di, out var row)) restrainedRows[di] = row = new Dictionary<int, double>();
                    for (int j = 0; j < 6; j++) row[dofs[j]] = row.GetValueOrDefault(dofs[j]) + ke[i, j];
                    continue;
                }
                int fi = freeIndex[di];
                if (fi < 0) continue;
                for (int j = 0; j <= 5; j++)
                {
                    int fj = freeIndex[dofs[j]];
                    if (fj >= 0 && fj <= fi) kff.Add(fi, fj, ke[i, j]);
                }
            }
        }
        for (int d = 0; d < ndof; d++)
            if (springs[d] > 0 && freeIndex[d] >= 0) kff.Add(freeIndex[d], freeIndex[d], springs[d]);

        var nodeAt = new int[nn];
        for (int i = 0; i < nn; i++) nodeAt[position[i]] = i;
        kff.Factor(row =>
        {
            int dof = freeDofs[row];
            throw new MechanismException(nodes[nodeAt[dof / 3]].Id, DofNames[dof % 3]);
        });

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

            var uf = kff.Solve(freeDofs.Select(d => f[d]).ToArray());
            var u = new double[ndof];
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
            double scale = Math.Max(1, loads.Count == 0 ? 1 : reactions.Sum(r => Math.Abs(r.Rx) + Math.Abs(r.Ry)));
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
    private static void RotateNodeAxes(double[,] k, int p, double c, double s)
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
    private static void RotateVector(double[] v, int p, double c, double s)
    {
        double a = v[p], b = v[p + 1];
        v[p] = a * c + b * s; v[p + 1] = -a * s + b * c;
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
