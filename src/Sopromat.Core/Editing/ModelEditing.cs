using Sopromat.Core.Model;

namespace Sopromat.Core.Editing;

/// <summary>
/// Операции редактирования модели, сохраняющие её целостность (каскадное удаление,
/// разбиение стержня с переносом нагрузок). Используются редактором; не зависят от UI.
/// </summary>
public static class ModelEditing
{
    /// <summary>Узел в пределах допуска от точки или null.</summary>
    public static Node? FindNode(this StructuralModel m, double x, double y, double tolerance) =>
        m.Nodes
            .Select(n => (n, d: Math.Sqrt((n.X - x) * (n.X - x) + (n.Y - y) * (n.Y - y))))
            .Where(t => t.d <= tolerance)
            .OrderBy(t => t.d)
            .Select(t => t.n)
            .FirstOrDefault();

    /// <summary>Существующий узел в точке или новый.</summary>
    public static Node GetOrAddNode(this StructuralModel m, double x, double y, double tolerance = 1e-6) =>
        m.FindNode(x, y, tolerance) ?? m.AddNode(x, y);

    /// <summary>Стержень между узлами (в любом направлении) или null.</summary>
    public static Bar? FindBar(this StructuralModel m, int nodeA, int nodeB) =>
        m.Bars.FirstOrDefault(b => (b.StartNodeId == nodeA && b.EndNodeId == nodeB) ||
                                   (b.StartNodeId == nodeB && b.EndNodeId == nodeA));

    public static (double x1, double y1, double x2, double y2) Geometry(this StructuralModel m, Bar bar)
    {
        var a = m.Nodes.First(n => n.Id == bar.StartNodeId);
        var b = m.Nodes.First(n => n.Id == bar.EndNodeId);
        return (a.X, a.Y, b.X, b.Y);
    }

    public static double Length(this StructuralModel m, Bar bar)
    {
        var (x1, y1, x2, y2) = m.Geometry(bar);
        return Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
    }

    /// <summary>
    /// Ближайший к точке стержень: (стержень, расстояние от начала вдоль оси, расстояние до оси).
    /// Только если проекция точки попадает внутрь стержня.
    /// </summary>
    public static (Bar bar, double position, double distance)? FindBar(this StructuralModel m, double x, double y, double tolerance)
    {
        (Bar, double, double)? best = null;
        var index = new ModelIndex(m);   // O(n) один раз, а не поиск узлов для каждого стержня
        foreach (var bar in m.Bars)
        {
            if (!index.TryGeometry(bar, out var g)) continue;
            var (x1, y1, x2, y2) = g;
            double dx = x2 - x1, dy = y2 - y1, len2 = dx * dx + dy * dy;
            if (len2 == 0) continue;
            double t = ((x - x1) * dx + (y - y1) * dy) / len2;
            if (t < 0 || t > 1) continue;
            double px = x1 + t * dx, py = y1 + t * dy;
            double d = Math.Sqrt((x - px) * (x - px) + (y - py) * (y - py));
            if (d <= tolerance && (best is null || d < best.Value.Item3))
                best = (bar, t * Math.Sqrt(len2), d);
        }
        return best;
    }

    /// <summary>
    /// Добавляет стержень между точками; узлы берутся существующие или создаются.
    /// Если такой стержень уже есть — возвращает null.
    /// </summary>
    public static Bar? AddBar(this StructuralModel m, double x1, double y1, double x2, double y2,
        int materialId, int sectionId, double tolerance = 1e-6, bool truss = false)
    {
        var a = m.GetOrAddNode(x1, y1, tolerance);
        var b = m.GetOrAddNode(x2, y2, tolerance);
        if (a.Id == b.Id || m.FindBar(a.Id, b.Id) is not null) return null;
        var bar = new Bar(NextId(m.Bars.Select(x => x.Id)), a.Id, b.Id, materialId, sectionId, truss, truss);
        m.Bars.Add(bar);
        return bar;
    }

    /// <summary>Ставит опору в узел, заменяя существующую.</summary>
    public static void SetSupport(this StructuralModel m, Support support)
    {
        m.Supports.RemoveAll(s => s.NodeId == support.NodeId);
        m.Supports.Add(support);
    }

    /// <summary>Удаляет узел вместе с примыкающими стержнями, опорой и нагрузками.</summary>
    public static void DeleteNode(this StructuralModel m, int nodeId)
    {
        foreach (var bar in m.Bars.Where(b => b.StartNodeId == nodeId || b.EndNodeId == nodeId).ToList())
            m.DeleteBar(bar.Id, removeOrphanNodes: false);
        m.RemoveSupport(nodeId);
        foreach (var lc in m.LoadCases) lc.Loads.RemoveAll(l => l is NodalLoad n && n.NodeId == nodeId);
        m.Nodes.RemoveAll(n => n.Id == nodeId);
    }

    /// <summary>Снимает опору с узла вместе с заданными смещениями этой опоры (иначе они остались бы «без опоры»).</summary>
    public static void RemoveSupport(this StructuralModel m, int nodeId)
    {
        m.Supports.RemoveAll(s => s.NodeId == nodeId);
        foreach (var lc in m.LoadCases) lc.Loads.RemoveAll(l => l is SupportDisplacement d && d.NodeId == nodeId);
    }

    /// <summary>Удаляет стержень и его нагрузки; узлы, оставшиеся без стержней, тоже удаляются.</summary>
    public static void DeleteBar(this StructuralModel m, int barId, bool removeOrphanNodes = true)
    {
        var bar = m.Bars.FirstOrDefault(b => b.Id == barId);
        if (bar is null) return;
        m.Bars.Remove(bar);
        foreach (var lc in m.LoadCases) lc.Loads.RemoveAll(l => BarOf(l) == barId);
        if (!removeOrphanNodes) return;
        foreach (int nodeId in new[] { bar.StartNodeId, bar.EndNodeId })
            if (!m.Bars.Any(b => b.StartNodeId == nodeId || b.EndNodeId == nodeId))
                m.DeleteNode(nodeId);
    }

    /// <summary>Удаляет загружение и упоминания о нём в сочетаниях; опустевшие сочетания удаляются.</summary>
    public static void DeleteLoadCase(this StructuralModel m, int loadCaseId)
    {
        m.LoadCases.RemoveAll(c => c.Id == loadCaseId);
        foreach (var c in m.Combinations) c.Terms.RemoveAll(t => t.LoadCaseId == loadCaseId);
        m.Combinations.RemoveAll(c => c.Terms.Count == 0);
    }

    /// <summary>
    /// Делит стержень узлом на расстоянии <paramref name="position"/> от начала.
    /// Нагрузки переносятся на соответствующие части; сила точно в точке деления становится узловой.
    /// Возвращает новый узел.
    /// </summary>
    public static Node SplitBar(this StructuralModel m, int barId, double position)
    {
        var bar = m.Bars.First(b => b.Id == barId);
        double len = m.Length(bar);
        if (position <= 1e-9 * len || position >= len * (1 - 1e-9))
            throw new ArgumentOutOfRangeException(nameof(position), "Точка деления должна лежать внутри стержня.");

        var (x1, y1, x2, y2) = m.Geometry(bar);
        double t = position / len, c = (x2 - x1) / len, s = (y2 - y1) / len;
        var node = m.GetOrAddNode(x1 + t * (x2 - x1), y1 + t * (y2 - y1));
        var second = new Bar(NextId(m.Bars.Select(b => b.Id)), node.Id, bar.EndNodeId, bar.MaterialId, bar.SectionId,
            startHinge: false, endHinge: bar.EndHinge);
        bar.EndNodeId = node.Id;
        bar.EndHinge = false;
        m.Bars.Insert(m.Bars.IndexOf(bar) + 1, second);
        double eps = 1e-9 * len;

        foreach (var lc in m.LoadCases)
        {
            var result = new List<Load>();
            foreach (var load in lc.Loads)
            {
                switch (load)
                {
                    case BarPointLoad p when p.BarId == barId:
                        if (Math.Abs(p.Position - position) <= eps)
                        {
                            var (gx, gy) = LoadGeometry.GlobalForce(p, c, s);
                            result.Add(new NodalLoad(node.Id, gx, gy, p.Mz));
                        }
                        else if (p.Position > position)
                            result.Add(new BarPointLoad(second.Id, p.Position - position, p.Fx, p.Fy, p.Mz, p.Axes));
                        else result.Add(p);
                        break;
                    case BarDistributedLoad d when d.BarId == barId:
                    {
                        double a = d.Start, b = d.End ?? len;
                        double Q(double x) => b > a ? d.Q1 + (d.Q2 - d.Q1) * (x - a) / (b - a) : d.Q1;
                        if (a < position - eps)
                            result.Add(new BarDistributedLoad(barId, d.Q1, Q(Math.Min(b, position)), d.Direction,
                                a, b >= position - eps ? null : b, d.Projected));
                        if (b > position + eps)
                        {
                            double a2 = Math.Max(a, position);
                            result.Add(new BarDistributedLoad(second.Id, Q(a2), d.Q2, d.Direction,
                                a2 - position, d.End is null ? null : b - position, d.Projected));
                        }
                        break;
                    }
                    case BarTemperatureLoad tl when tl.BarId == barId:
                        result.Add(tl);
                        result.Add(new BarTemperatureLoad(second.Id, tl.DeltaT, tl.Gradient));
                        break;
                    default:
                        result.Add(load);
                        break;
                }
            }
            lc.Loads = result;
        }
        return node;
    }

    /// <summary>Номер стержня, к которому относится нагрузка, или null для узловой.</summary>
    public static int? BarOf(Load load) => load switch
    {
        BarPointLoad p => p.BarId,
        BarDistributedLoad d => d.BarId,
        BarTemperatureLoad t => t.BarId,
        _ => null,
    };

    private static int NextId(IEnumerable<int> ids) => ids.DefaultIfEmpty(0).Max() + 1;
}
