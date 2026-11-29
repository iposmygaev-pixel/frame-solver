using Sopromat.Core.Model;

namespace Sopromat.Core.Editing;

/// <summary>Ось зеркального отражения.</summary>
public enum MirrorAxis
{
    /// <summary>Вертикальная прямая x = const.</summary>
    Vertical,
    /// <summary>Горизонтальная прямая y = const.</summary>
    Horizontal,
}

/// <summary>Что переносится вместе с геометрией при копировании.</summary>
public sealed record CopyOptions(bool Loads = true, bool Supports = false);

/// <summary>Новые объекты, созданные копированием.</summary>
public sealed record CopyResult(IReadOnlyList<int> Nodes, IReadOnlyList<int> Bars);

/// <summary>
/// Групповые операции над выделенными узлами и стержнями: массив, зеркало, перемещение, удаление.
/// Узлы, попавшие в существующие узлы, сливаются (соседние пролёты получают общие стойки).
/// </summary>
public static class GroupEditing
{
    private const double MergeTolerance = 1e-6;

    /// <summary>Узлы выделения: выделенные явно и концы выделенных стержней.</summary>
    public static HashSet<int> NodesOf(this StructuralModel m, IEnumerable<int> nodeIds, IEnumerable<int> barIds)
    {
        var set = nodeIds.ToHashSet();
        var bars = barIds.ToHashSet();
        foreach (var b in m.Bars.Where(b => bars.Contains(b.Id))) { set.Add(b.StartNodeId); set.Add(b.EndNodeId); }
        return set;
    }

    /// <summary>Массив: count копий со сдвигом (k·dx, k·dy), k = 1…count.</summary>
    public static CopyResult Array(this StructuralModel m, IEnumerable<int> nodeIds, IEnumerable<int> barIds,
        double dx, double dy, int count, CopyOptions options)
    {
        if (count < 1) throw new ArgumentOutOfRangeException(nameof(count), "Число копий должно быть не меньше 1.");
        if (Math.Abs(dx) + Math.Abs(dy) < MergeTolerance) throw new ArgumentException("Сдвиг копий не может быть нулевым.");
        var nodes = new List<int>(); var bars = new List<int>();
        for (int k = 1; k <= count; k++)
        {
            int kk = k;
            var r = Copy(m, nodeIds, barIds, p => (p.x + kk * dx, p.y + kk * dy), Reflection.None, options);
            nodes.AddRange(r.Nodes); bars.AddRange(r.Bars);
        }
        return new CopyResult(nodes, bars);
    }

    /// <summary>Зеркальная копия относительно оси x = coordinate (вертикальной) или y = coordinate (горизонтальной).</summary>
    public static CopyResult Mirror(this StructuralModel m, IEnumerable<int> nodeIds, IEnumerable<int> barIds,
        MirrorAxis axis, double coordinate, CopyOptions options) =>
        Copy(m, nodeIds, barIds,
            axis == MirrorAxis.Vertical ? p => (2 * coordinate - p.x, p.y) : p => (p.x, 2 * coordinate - p.y),
            axis == MirrorAxis.Vertical ? Reflection.AboutVertical : Reflection.AboutHorizontal, options);

    /// <summary>
    /// Перемещение узлов выделения на (dx, dy). Если узел попадает в другой узел, перемещение отменяется
    /// (возвращается false), чтобы не создать двойных узлов.
    /// </summary>
    public static bool Move(this StructuralModel m, IEnumerable<int> nodeIds, IEnumerable<int> barIds, double dx, double dy)
    {
        var moving = m.NodesOf(nodeIds, barIds);
        var others = m.Nodes.Where(n => !moving.Contains(n.Id)).ToList();
        foreach (var n in m.Nodes.Where(n => moving.Contains(n.Id)))
            if (others.Any(o => Math.Abs(o.X - n.X - dx) < MergeTolerance && Math.Abs(o.Y - n.Y - dy) < MergeTolerance))
                return false;
        foreach (var n in m.Nodes.Where(n => moving.Contains(n.Id))) { n.X += dx; n.Y += dy; }
        return true;
    }

    /// <summary>Удаление выделенных стержней и узлов (с примыкающими стержнями, опорами, нагрузками).</summary>
    public static void DeleteGroup(this StructuralModel m, IEnumerable<int> nodeIds, IEnumerable<int> barIds)
    {
        foreach (int id in barIds.ToList()) m.DeleteBar(id);
        foreach (int id in nodeIds.ToList()) if (m.Nodes.Any(n => n.Id == id)) m.DeleteNode(id);
    }

    private enum Reflection { None, AboutVertical, AboutHorizontal }

    private static CopyResult Copy(StructuralModel m, IEnumerable<int> nodeIds, IEnumerable<int> barIds,
        Func<(double x, double y), (double x, double y)> map, Reflection reflection, CopyOptions options)
    {
        var barSet = barIds.ToHashSet();
        var sourceNodes = m.NodesOf(nodeIds, barSet);
        var nodeById = m.Nodes.ToDictionary(n => n.Id);
        var newNodes = new List<int>();
        var nodeMap = new Dictionary<int, int>();
        foreach (int id in sourceNodes.OrderBy(i => i))
        {
            var n = nodeById[id];
            var (x, y) = map((n.X, n.Y));
            var existing = m.FindNode(x, y, MergeTolerance);
            if (existing is null) { existing = m.AddNode(x, y); newNodes.Add(existing.Id); }
            nodeMap[id] = existing.Id;
        }

        var newBars = new List<int>();
        var barMap = new Dictionary<int, int>();
        foreach (var bar in m.Bars.Where(b => barSet.Contains(b.Id)).ToList())
        {
            int a = nodeMap[bar.StartNodeId], b = nodeMap[bar.EndNodeId];
            if (a == b || m.FindBar(a, b) is not null) continue;
            var copy = new Bar(m.Bars.Select(x => x.Id).DefaultIfEmpty(0).Max() + 1, a, b, bar.MaterialId, bar.SectionId,
                bar.StartHinge, bar.EndHinge) { BucklingFactor = bar.BucklingFactor };
            m.Bars.Add(copy);
            newBars.Add(copy.Id);
            barMap[bar.Id] = copy.Id;
        }

        if (options.Loads)
            foreach (var lc in m.LoadCases)
            {
                var added = new List<Load>();
                foreach (var load in lc.Loads)
                {
                    switch (load)
                    {
                        case NodalLoad nl when nodeMap.ContainsKey(nl.NodeId):
                        {
                            if (!newNodes.Contains(nodeMap[nl.NodeId])) break;   // в слитый узел нагрузку не дублируем
                            var (fx, fy, mz) = ReflectVector(nl.Fx, nl.Fy, nl.Mz, reflection);
                            added.Add(new NodalLoad(nodeMap[nl.NodeId], fx, fy, mz));
                            break;
                        }
                        case BarPointLoad p when barMap.TryGetValue(p.BarId, out int nb):
                        {
                            var (fx, fy, mz) = p.Axes == LoadAxes.Local
                                ? ReflectLocal(p.Fx, p.Fy, p.Mz, reflection)
                                : ReflectVector(p.Fx, p.Fy, p.Mz, reflection);
                            added.Add(new BarPointLoad(nb, p.Position, fx, fy, mz, p.Axes));
                            break;
                        }
                        case BarTemperatureLoad t when barMap.TryGetValue(t.BarId, out int nb):
                            // Отражение меняет направление местной оси y — перепад меняет знак.
                            added.Add(new BarTemperatureLoad(nb, t.DeltaT, reflection == Reflection.None ? t.Gradient : -t.Gradient));
                            break;
                        case BarDistributedLoad d when barMap.TryGetValue(d.BarId, out int nb):
                        {
                            double sign = reflection == Reflection.None ? 1 : d.Direction switch
                            {
                                LoadDirection.GlobalX => reflection == Reflection.AboutVertical ? -1 : 1,
                                LoadDirection.GlobalY => reflection == Reflection.AboutHorizontal ? -1 : 1,
                                LoadDirection.LocalY => -1,
                                _ => 1,
                            };
                            added.Add(new BarDistributedLoad(nb, d.Q1 * sign, d.Q2 * sign, d.Direction, d.Start, d.End, d.Projected));
                            break;
                        }
                    }
                }
                lc.Loads.AddRange(added);
            }

        if (options.Supports)
            foreach (var s in m.Supports.Where(s => sourceNodes.Contains(s.NodeId)).ToList())
            {
                int target = nodeMap[s.NodeId];
                if (m.Supports.Any(x => x.NodeId == target)) continue;
                double angle = reflection switch
                {
                    Reflection.AboutVertical => -s.Angle,
                    Reflection.AboutHorizontal => 180 - s.Angle,
                    _ => s.Angle,
                };
                m.Supports.Add(new Support
                {
                    NodeId = target, FixX = s.FixX, FixY = s.FixY, FixRz = s.FixRz, Angle = Normalize(angle),
                    SpringX = s.SpringX, SpringY = s.SpringY, SpringRz = s.SpringRz,
                });
            }

        return new CopyResult(newNodes, newBars);
    }

    /// <summary>Отражение вектора в глобальных осях; момент меняет знак при любом отражении.</summary>
    private static (double, double, double) ReflectVector(double fx, double fy, double mz, Reflection r) => r switch
    {
        Reflection.AboutVertical => (-fx, fy, -mz),
        Reflection.AboutHorizontal => (fx, -fy, -mz),
        _ => (fx, fy, mz),
    };

    /// <summary>Отражение в местных осях: ось x идёт вдоль отражённого стержня, ось y меняет сторону.</summary>
    private static (double, double, double) ReflectLocal(double fx, double fy, double mz, Reflection r) =>
        r == Reflection.None ? (fx, fy, mz) : (fx, -fy, -mz);

    private static double Normalize(double angle)
    {
        angle %= 360;
        if (angle > 180) angle -= 360;
        if (angle <= -180) angle += 360;
        return angle;
    }
}
