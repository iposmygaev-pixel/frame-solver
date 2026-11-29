using Sopromat.Core.Model;

namespace Sopromat.Core.Analysis;

/// <summary>
/// Сборка системы уравнений метода перемещений, общая для статики и устойчивости:
/// конечные элементы, нумерация степеней свободы (перенумерация узлов для узкой ленты),
/// опоры (оси наклонных опор, связи, пружины), исключение неактивных поворотов,
/// ленточная матрица жёсткости свободных степеней свободы и разреженные строки закреплённых (для реакций).
/// Модель должна быть проверена (<see cref="ModelValidator"/>).
/// </summary>
internal sealed class SystemAssembly
{
    private static readonly string[] DofNames = { "перемещения по X", "перемещения по Y", "повороты" };

    public List<Node> Nodes { get; }
    public Dictionary<int, int> NodeIndex { get; } = new();
    public Dictionary<int, Node> NodeById { get; }
    public List<FrameElement> Elements { get; }
    public List<(int n1, int n2)> ElementNodes { get; }
    public List<int[]> ElementDofs { get; }
    public (double c, double s)[] NodeAxes { get; }
    public bool[] Restrained { get; }
    public double[] Springs { get; }
    public bool[] Inactive { get; }
    public int[] FreeIndex { get; }
    public List<int> FreeDofs { get; } = new();
    public int Bandwidth { get; }
    public BandedCholesky Kff { get; }
    public Dictionary<int, Dictionary<int, double>> RestrainedRows { get; } = new();
    public int[] NodeAt { get; }
    private readonly int[] _position;

    public SystemAssembly(StructuralModel model)
    {
        Nodes = model.Nodes;
        int nn = Nodes.Count, ndof = 3 * nn;
        for (int i = 0; i < nn; i++) NodeIndex[Nodes[i].Id] = i;
        NodeById = Nodes.ToDictionary(n => n.Id);
        var materials = model.Materials.ToDictionary(m => m.Id);
        var sections = model.Sections.ToDictionary(s => s.Id);

        Elements = model.Bars.Select(b => new FrameElement(b, NodeById[b.StartNodeId], NodeById[b.EndNodeId],
            materials[b.MaterialId], sections[b.SectionId])).ToList();
        ElementNodes = Elements.Select(e => (NodeIndex[e.Bar.StartNodeId], NodeIndex[e.Bar.EndNodeId])).ToList();

        // Нумерация степеней свободы: узлы упорядочены для узкой ленты.
        _position = NodeOrdering.ReverseCuthillMcKee(nn, ElementNodes.Select(x => (x.n1, x.n2)));
        ElementDofs = ElementNodes.Select(x => new[]
        {
            Dof(x.n1, 0), Dof(x.n1, 1), Dof(x.n1, 2), Dof(x.n2, 0), Dof(x.n2, 1), Dof(x.n2, 2),
        }).ToList();
        NodeAt = new int[nn];
        for (int i = 0; i < nn; i++) NodeAt[_position[i]] = i;

        // Опоры: оси узлов (наклонные опоры), связи, пружины.
        NodeAxes = new (double c, double s)[nn];
        for (int i = 0; i < nn; i++) NodeAxes[i] = (1, 0);
        Restrained = new bool[ndof];
        Springs = new double[ndof];
        foreach (var s in model.Supports)
        {
            int i = NodeIndex[s.NodeId];
            if (s.Angle != 0)
            {
                double a = s.Angle * Math.PI / 180;
                NodeAxes[i] = (Math.Cos(a), Math.Sin(a));
            }
            Restrained[Dof(i, 0)] = s.FixX; Restrained[Dof(i, 1)] = s.FixY; Restrained[Dof(i, 2)] = s.FixRz;
            Springs[Dof(i, 0)] = s.SpringX; Springs[Dof(i, 1)] = s.SpringY; Springs[Dof(i, 2)] = s.SpringRz;
        }

        // Матрицы элементов в осях узлов (для узлов с наклонной опорой — в осях опоры).
        var stiffness = Elements.Select((el, e) => ToNodeAxes(el.GlobalStiffness(), e)).ToList();
        var diagonal = new double[ndof];
        for (int e = 0; e < Elements.Count; e++)
            for (int i = 0; i < 6; i++) diagonal[ElementDofs[e][i]] += stiffness[e][i, i];

        // Узлы, где все стержни примыкают шарнирно (фермы): поворот узла не имеет жёсткости
        // и ни на что не влияет — исключаем его из системы.
        Inactive = new bool[ndof];
        for (int i = 0; i < nn; i++)
        {
            int d = Dof(i, 2);
            if (!Restrained[d] && diagonal[d] == 0 && Springs[d] == 0) Inactive[d] = true;
        }

        // Свободные степени свободы сохраняют порядок — ширина ленты не растёт.
        FreeIndex = new int[ndof];
        for (int d = 0; d < ndof; d++)
        {
            if (Restrained[d] || Inactive[d]) { FreeIndex[d] = -1; continue; }
            FreeIndex[d] = FreeDofs.Count;
            FreeDofs.Add(d);
        }
        foreach (var dofs in ElementDofs)
        {
            var f = dofs.Select(d => FreeIndex[d]).Where(x => x >= 0).ToList();
            if (f.Count > 1) Bandwidth = Math.Max(Bandwidth, f.Max() - f.Min());
        }

        // Лента для свободных степеней свободы, разреженные строки — для закреплённых (реакции).
        Kff = new BandedCholesky(FreeDofs.Count, Bandwidth);
        for (int e = 0; e < Elements.Count; e++)
        {
            var ke = stiffness[e];
            var dofs = ElementDofs[e];
            AddToBand(Kff, ke, dofs);
            for (int i = 0; i < 6; i++)
            {
                if (!Restrained[dofs[i]]) continue;
                if (!RestrainedRows.TryGetValue(dofs[i], out var row)) RestrainedRows[dofs[i]] = row = new Dictionary<int, double>();
                for (int j = 0; j < 6; j++) row[dofs[j]] = row.GetValueOrDefault(dofs[j]) + ke[i, j];
            }
        }
        for (int d = 0; d < ndof; d++)
            if (Springs[d] > 0 && FreeIndex[d] >= 0) Kff.Add(FreeIndex[d], FreeIndex[d], Springs[d]);
    }

    public int Dof(int node, int c) => 3 * _position[node] + c;
    public bool Rotated(int node) => NodeAxes[node] != (1, 0);

    /// <summary>Матрица элемента в глобальных осях → в осях узлов (наклонные опоры).</summary>
    public double[,] ToNodeAxes(double[,] ke, int element)
    {
        var (n1, n2) = ElementNodes[element];
        if (Rotated(n1)) StaticAnalysis.RotateNodeAxes(ke, 0, NodeAxes[n1].c, NodeAxes[n1].s);
        if (Rotated(n2)) StaticAnalysis.RotateNodeAxes(ke, 3, NodeAxes[n2].c, NodeAxes[n2].s);
        return ke;
    }

    /// <summary>Добавить вклад элемента в ленточную матрицу свободных степеней свободы.</summary>
    public void AddToBand(BandedCholesky band, double[,] ke, int[] dofs)
    {
        for (int i = 0; i < 6; i++)
        {
            int fi = FreeIndex[dofs[i]];
            if (fi < 0) continue;
            for (int j = 0; j < 6; j++)
            {
                int fj = FreeIndex[dofs[j]];
                if (fj >= 0 && fj <= fi) band.Add(fi, fj, ke[i, j]);
            }
        }
    }

    /// <summary>Разложение матрицы жёсткости; изменяемая система → <see cref="MechanismException"/>.</summary>
    public void Factor() => Kff.Factor(row =>
    {
        int dof = FreeDofs[row];
        throw new MechanismException(Nodes[NodeAt[dof / 3]].Id, DofNames[dof % 3]);
    });
}
