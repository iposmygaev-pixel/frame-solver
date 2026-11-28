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
        var nodeIndex = new Dictionary<int, int>();
        for (int i = 0; i < nodes.Count; i++) nodeIndex[nodes[i].Id] = i;
        var nodeById = nodes.ToDictionary(n => n.Id);
        var materials = model.Materials.ToDictionary(m => m.Id);
        var sections = model.Sections.ToDictionary(s => s.Id);
        int ndof = 3 * nodes.Count;

        var elements = model.Bars.Select(b => new FrameElement(b, nodeById[b.StartNodeId], nodeById[b.EndNodeId],
            materials[b.MaterialId], sections[b.SectionId])).ToList();
        var elementDofs = elements.Select(e =>
        {
            int i1 = 3 * nodeIndex[e.Bar.StartNodeId], i2 = 3 * nodeIndex[e.Bar.EndNodeId];
            return new[] { i1, i1 + 1, i1 + 2, i2, i2 + 1, i2 + 2 };
        }).ToList();

        // ---- Сборка глобальной матрицы жёсткости ----
        var k = new double[ndof, ndof];
        for (int e = 0; e < elements.Count; e++)
        {
            var ke = elements[e].GlobalStiffness();
            var d = elementDofs[e];
            for (int i = 0; i < 6; i++)
                for (int j = 0; j < 6; j++)
                    k[d[i], d[j]] += ke[i, j];
        }

        // ---- Опоры: поворот осей узла для наклонных опор, пружины, связи ----
        var supportByNode = model.Supports.ToDictionary(s => s.NodeId);
        var nodeAxes = new (double c, double s)[nodes.Count];
        for (int i = 0; i < nodes.Count; i++) nodeAxes[i] = (1, 0);
        var restrained = new bool[ndof];
        foreach (var s in model.Supports)
        {
            int i = nodeIndex[s.NodeId], p = 3 * i;
            if (s.Angle != 0)
            {
                double a = s.Angle * Math.PI / 180;
                nodeAxes[i] = (Math.Cos(a), Math.Sin(a));
                RotateNodeAxes(k, p, nodeAxes[i].c, nodeAxes[i].s);
            }
            k[p, p] += s.SpringX; k[p + 1, p + 1] += s.SpringY; k[p + 2, p + 2] += s.SpringRz;
            restrained[p] = s.FixX; restrained[p + 1] = s.FixY; restrained[p + 2] = s.FixRz;
        }

        // Узлы, где все стержни примыкают шарнирно (фермы): поворот узла не имеет жёсткости
        // и ни на что не влияет — исключаем его из системы.
        var inactive = new bool[ndof];
        for (int i = 0; i < nodes.Count; i++)
        {
            int d = 3 * i + 2;
            if (!restrained[d] && k[d, d] == 0) inactive[d] = true;
        }

        var free = Enumerable.Range(0, ndof).Where(d => !restrained[d] && !inactive[d]).ToArray();
        var kff = new double[free.Length, free.Length];
        for (int i = 0; i < free.Length; i++)
            for (int j = 0; j < free.Length; j++)
                kff[i, j] = k[free[i], free[j]];

        var solver = new CholeskySolver(kff, row =>
        {
            int dof = free[row];
            throw new MechanismException(nodes[dof / 3].Id, DofNames[dof % 3]);
        });

        // ---- Загружения и сочетания ----
        var cases = model.LoadCases.Select(c => (c.Id, c.Name, combo: false, loads: (IReadOnlyList<Load>)c.Loads)).ToList();
        var caseById = model.LoadCases.ToDictionary(c => c.Id);
        foreach (var c in model.Combinations)
        {
            var loads = c.Terms.SelectMany(t => caseById[t.LoadCaseId].Loads.Select(l => l.Scaled(t.Factor))).ToList();
            cases.Add((c.Id, c.Name, true, loads));
        }

        var warnings = new List<string>();
        var caseResults = new List<LoadCaseResult>();
        var comboResults = new List<LoadCaseResult>();

        foreach (var (id, name, combo, loads) in cases)
        {
            var f = new double[ndof];
            foreach (var n in loads.OfType<NodalLoad>())
            {
                int p = 3 * nodeIndex[n.NodeId];
                f[p] += n.Fx; f[p + 1] += n.Fy; f[p + 2] += n.Mz;
            }

            var localLoads = new LocalLoadSet[elements.Count];
            var fullLocal = new double[elements.Count][];
            for (int e = 0; e < elements.Count; e++)
            {
                localLoads[e] = elements[e].BuildLocalLoads(loads);
                fullLocal[e] = elements[e].EquivalentLoads(localLoads[e]);
                var fg = elements[e].GlobalLoads(fullLocal[e]);
                for (int i = 0; i < 6; i++) f[elementDofs[e][i]] += fg[i];
            }

            for (int d = 0; d < ndof; d++)
                if (inactive[d] && f[d] != 0)
                    throw new ModelValidationException(new[]
                    {
                        $"Загружение «{name}»: сосредоточенный момент приложен к узлу {nodes[d / 3].Id}, " +
                        "в котором все стержни примыкают шарнирно. Приложите момент к стержню или уберите шарнир.",
                    });

            for (int i = 0; i < nodes.Count; i++)
                if (nodeAxes[i] != (1, 0)) RotateVector(f, 3 * i, nodeAxes[i].c, nodeAxes[i].s);

            var ff = free.Select(d => f[d]).ToArray();
            var uf = solver.Solve(ff);
            var u = new double[ndof];
            for (int i = 0; i < free.Length; i++) u[free[i]] = uf[i];

            // Реакции в осях опор: R = K·U − F по закреплённым направлениям, −k·u по пружинам.
            var reactions = new List<SupportReaction>();
            foreach (var s in model.Supports)
            {
                int i = nodeIndex[s.NodeId], p = 3 * i;
                var r = new double[3];
                double[] springs = { s.SpringX, s.SpringY, s.SpringRz };
                for (int c = 0; c < 3; c++)
                {
                    int d = p + c;
                    if (restrained[d])
                    {
                        double v = -f[d];
                        for (int j = 0; j < ndof; j++) v += k[d, j] * u[j];
                        r[c] = v;
                    }
                    else if (springs[c] > 0) r[c] = -springs[c] * u[d];
                }
                var (cs, sn) = nodeAxes[i];
                reactions.Add(new SupportReaction(s.NodeId, cs * r[0] - sn * r[1], sn * r[0] + cs * r[1], r[2], r[0], r[1]));
            }

            // Перемещения узлов обратно в глобальные оси.
            for (int i = 0; i < nodes.Count; i++)
                if (nodeAxes[i] != (1, 0)) RotateVector(u, 3 * i, nodeAxes[i].c, -nodeAxes[i].s);

            var displacements = new Dictionary<int, NodeDisplacement>();
            for (int i = 0; i < nodes.Count; i++)
                displacements[nodes[i].Id] = new NodeDisplacement(nodes[i].Id, u[3 * i], u[3 * i + 1], u[3 * i + 2]);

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
