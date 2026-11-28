namespace Sopromat.Core.Model;

/// <summary>
/// Расчётная схема плоской стержневой системы. Объекты ссылаются друг на друга по Id,
/// поэтому модель напрямую сериализуется и легко правится из редактора.
/// </summary>
public sealed class StructuralModel
{
    public List<Node> Nodes { get; set; } = new();
    public List<Material> Materials { get; set; } = new();
    public List<Section> Sections { get; set; } = new();
    public List<Bar> Bars { get; set; } = new();
    public List<Support> Supports { get; set; } = new();
    public List<LoadCase> LoadCases { get; set; } = new();
    public List<LoadCombination> Combinations { get; set; } = new();

    // ---- Удобные методы построения (для кода и тестов) ----

    public Node AddNode(double x, double y)
    {
        var n = new Node(NextId(Nodes.Select(n => n.Id)), x, y);
        Nodes.Add(n);
        return n;
    }

    public Material AddMaterial(string name, double e)
    {
        var m = new Material(NextId(Materials.Select(m => m.Id)), name, e);
        Materials.Add(m);
        return m;
    }

    public Section AddSection(Section section)
    {
        section.Id = NextId(Sections.Select(s => s.Id));
        Sections.Add(section);
        return section;
    }

    public Bar AddBar(Node start, Node end, Material material, Section section,
        bool startHinge = false, bool endHinge = false)
    {
        var b = new Bar(NextId(Bars.Select(b => b.Id)), start.Id, end.Id, material.Id, section.Id, startHinge, endHinge);
        Bars.Add(b);
        return b;
    }

    public Support AddSupport(Support support)
    {
        Supports.Add(support);
        return support;
    }

    public LoadCase AddLoadCase(string name)
    {
        var lc = new LoadCase(NextId(LoadCases.Select(c => c.Id)), name);
        LoadCases.Add(lc);
        return lc;
    }

    public LoadCombination AddCombination(string name, params (LoadCase loadCase, double factor)[] terms)
    {
        var c = new LoadCombination(NextId(Combinations.Select(c => c.Id)), name,
            terms.Select(t => (t.loadCase.Id, t.factor)).ToArray());
        Combinations.Add(c);
        return c;
    }

    private static int NextId(IEnumerable<int> ids) => ids.DefaultIfEmpty(0).Max() + 1;
}
