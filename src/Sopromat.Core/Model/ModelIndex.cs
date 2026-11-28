namespace Sopromat.Core.Model;

/// <summary>
/// Индекс объектов модели по номерам: поиск за O(1) вместо перебора списков.
/// Строится за O(n); после изменения модели индекс нужно построить заново.
/// </summary>
public sealed class ModelIndex
{
    public ModelIndex(StructuralModel model)
    {
        Model = model;
        Nodes = Unique(model.Nodes, n => n.Id);
        Bars = Unique(model.Bars, b => b.Id);
        Sections = Unique(model.Sections, s => s.Id);
        Materials = Unique(model.Materials, m => m.Id);
        SupportsByNode = Unique(model.Supports, s => s.NodeId);
        LoadCases = Unique(model.LoadCases, c => c.Id);
        Combinations = Unique(model.Combinations, c => c.Id);
    }

    public StructuralModel Model { get; }
    public IReadOnlyDictionary<int, Node> Nodes { get; }
    public IReadOnlyDictionary<int, Bar> Bars { get; }
    public IReadOnlyDictionary<int, Section> Sections { get; }
    public IReadOnlyDictionary<int, Material> Materials { get; }
    public IReadOnlyDictionary<int, Support> SupportsByNode { get; }
    public IReadOnlyDictionary<int, LoadCase> LoadCases { get; }
    public IReadOnlyDictionary<int, LoadCombination> Combinations { get; }

    /// <summary>Координаты концов стержня; false, если узла нет (модель ещё не согласована).</summary>
    public bool TryGeometry(Bar bar, out (double x1, double y1, double x2, double y2) g)
    {
        if (Nodes.TryGetValue(bar.StartNodeId, out var a) && Nodes.TryGetValue(bar.EndNodeId, out var b))
        {
            g = (a.X, a.Y, b.X, b.Y);
            return true;
        }
        g = default;
        return false;
    }

    /// <summary>Стержень можно рисовать и считать: оба узла есть и не совпадают.</summary>
    public bool IsDrawable(Bar bar) =>
        TryGeometry(bar, out var g) && Math.Abs(g.x2 - g.x1) + Math.Abs(g.y2 - g.y1) > 1e-9;

    public double Length(Bar bar) =>
        TryGeometry(bar, out var g) ? Math.Sqrt((g.x2 - g.x1) * (g.x2 - g.x1) + (g.y2 - g.y1) * (g.y2 - g.y1)) : 0;

    // При повторе номеров (ошибка, о которой сообщит проверка модели) берётся первый объект.
    private static Dictionary<int, T> Unique<T>(IEnumerable<T> items, Func<T, int> key)
    {
        var d = new Dictionary<int, T>();
        foreach (var x in items) d.TryAdd(key(x), x);
        return d;
    }
}
