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
    /// <summary>Параметры проверки прочности.</summary>
    public DesignOptions Design { get; set; } = new();
    /// <summary>Система единиц ввода и вывода (расчёт всегда в СИ).</summary>
    public UnitPreset Units { get; set; } = UnitPreset.Mechanical;

    /// <summary>Полная независимая копия модели (для расчётов «что если», подбора сечений и т. п.).</summary>
    public StructuralModel Clone() => new()
    {
        Nodes = Nodes.Select(n => new Node(n.Id, n.X, n.Y)).ToList(),
        Materials = Materials.Select(m => new Material(m.Id, m.Name, m.E, m.YieldStrength, m.UltimateStrength, m.Density) { ProportionalLimit = m.ProportionalLimit }).ToList(),
        Sections = Sections.Select(x => x.Clone(x.Id)).ToList(),
        Bars = Bars.Select(b => new Bar(b.Id, b.StartNodeId, b.EndNodeId, b.MaterialId, b.SectionId, b.StartHinge, b.EndHinge) { BucklingFactor = b.BucklingFactor }).ToList(),
        Supports = Supports.Select(x => new Support
        {
            NodeId = x.NodeId, FixX = x.FixX, FixY = x.FixY, FixRz = x.FixRz, Angle = x.Angle,
            SpringX = x.SpringX, SpringY = x.SpringY, SpringRz = x.SpringRz,
        }).ToList(),
        LoadCases = LoadCases.Select(c => new LoadCase(c.Id, c.Name) { Loads = c.Loads.Select(l => l.Scaled(1)).ToList(), SelfWeight = c.SelfWeight }).ToList(),
        Combinations = Combinations.Select(c => new LoadCombination
        {
            Id = c.Id, Name = c.Name, Terms = c.Terms.Select(t => new CombinationTerm(t.LoadCaseId, t.Factor)).ToList(),
        }).ToList(),
        Design = new DesignOptions { SafetyFactor = Design.SafetyFactor, StabilitySafetyFactor = Design.StabilitySafetyFactor },
        Units = Units,
    };

    // ---- Удобные методы построения (для кода и тестов) ----

    public Node AddNode(double x, double y)
    {
        var n = new Node(NextId(Nodes.Select(n => n.Id)), x, y);
        Nodes.Add(n);
        return n;
    }

    public Material AddMaterial(string name, double e, double yieldStrength = 0, double ultimateStrength = 0)
    {
        var m = new Material(NextId(Materials.Select(m => m.Id)), name, e, yieldStrength, ultimateStrength);
        Materials.Add(m);
        return m;
    }

    public Material AddMaterial(Material material)
    {
        material.Id = NextId(Materials.Select(m => m.Id));
        Materials.Add(material);
        return material;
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

/// <summary>Параметры проверки прочности по допускаемым напряжениям: [σ] = σт / n.</summary>
public sealed class DesignOptions
{
    /// <summary>Коэффициент запаса по пределу текучести n.</summary>
    public double SafetyFactor { get; set; } = 1.5;
    /// <summary>Требуемый коэффициент запаса устойчивости [nу] (для сталей обычно 1.8–3).</summary>
    public double StabilitySafetyFactor { get; set; } = 2.0;
}

/// <summary>Система единиц интерфейса и отчётов.</summary>
public enum UnitPreset
{
    /// <summary>Машиностроение: мм, Н, Н·м, Н/мм, мм², мм⁴.</summary>
    Mechanical,
    /// <summary>Строительство: м, кН, кН·м, кН/м, см², см⁴.</summary>
    Structural,
}
