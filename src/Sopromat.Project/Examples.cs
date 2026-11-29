using Sopromat.Core.Catalogs;
using Sopromat.Core.Model;

namespace Sopromat.Project;

/// <summary>Готовые примеры схем — для CLI, для меню «Файл → Примеры» в редакторе и для проверки.</summary>
public static class Examples
{
    public static IReadOnlyDictionary<string, Func<StructuralModel>> All { get; } = new Dictionary<string, Func<StructuralModel>>
    {
        ["beam"] = ContinuousBeam,
        ["frame"] = PortalFrame,
        ["truss"] = Truss,
        ["shaft"] = Shaft,
    };

    /// <summary>
    /// Ступенчатый вал на двух подшипниках (шарнирные опоры), сталь 45:
    /// ⌀35 под подшипниками, ⌀45 в средней части; сила от зубчатого колеса и консольная сила от шкива.
    /// </summary>
    public static StructuralModel Shaft()
    {
        var m = new StructuralModel { Units = UnitPreset.Mechanical };
        var steel = m.AddMaterial(Catalog.Materials.First(x => x.Name.StartsWith("Сталь 45")).Clone());
        var d35 = m.AddSection(Section.Circle(0, 0.035));
        var d45 = m.AddSection(Section.Circle(0, 0.045));
        var a = m.AddNode(0, 0);          // левый подшипник
        var b = m.AddNode(0.06, 0);       // уступ
        var c = m.AddNode(0.24, 0);       // уступ
        var d = m.AddNode(0.30, 0);       // правый подшипник
        var e = m.AddNode(0.38, 0);       // шкив на консоли
        m.AddBar(a, b, steel, d35);
        var mid = m.AddBar(b, c, steel, d45);
        m.AddBar(c, d, steel, d35);
        m.AddBar(d, e, steel, d35);
        m.AddSupport(Support.Pinned(a.Id));
        m.AddSupport(Support.Roller(d.Id));
        m.AddLoadCase("Колесо: радиальная сила").Add(new BarPointLoad(mid.Id, 0.06, fy: -4000));
        m.AddLoadCase("Шкив: натяжение ремня").Add(new NodalLoad(e.Id, fy: -1500));
        m.AddCombination("Работа", (m.LoadCases[0], 1.0), (m.LoadCases[1], 1.0));
        return m;
    }

    /// <summary>Двухпролётная неразрезная балка с консолью, два загружения и сочетание.</summary>
    public static StructuralModel ContinuousBeam()
    {
        var m = new StructuralModel { Units = UnitPreset.Structural };
        var steel = m.AddMaterial(Catalog.Materials[0].Clone());
        var i20 = m.AddSection(Profile("Двутавр 20"));
        var a = m.AddNode(0, 0); var b = m.AddNode(6, 0); var c = m.AddNode(12, 0); var d = m.AddNode(14, 0);
        var b1 = m.AddBar(a, b, steel, i20); var b2 = m.AddBar(b, c, steel, i20); var b3 = m.AddBar(c, d, steel, i20);
        m.AddSupport(Support.Fixed(a.Id));
        m.AddSupport(Support.Roller(b.Id));
        m.AddSupport(Support.Roller(c.Id));

        var dead = m.AddLoadCase("Постоянная");
        foreach (var bar in new[] { b1, b2, b3 }) dead.Add(BarDistributedLoad.Uniform(bar.Id, -8e3));
        var live = m.AddLoadCase("Временная");
        live.Add(new BarPointLoad(b2.Id, 3, fy: -20e3)).Add(new NodalLoad(d.Id, fy: -5e3));
        m.AddCombination("1.1·П + 1.2·В", (dead, 1.1), (live, 1.2));
        return m;
    }

    /// <summary>Однопролётная рама с жёсткими узлами, заделками и ветровой нагрузкой.</summary>
    public static StructuralModel PortalFrame()
    {
        var m = new StructuralModel { Units = UnitPreset.Structural };
        var steel = m.AddMaterial(Catalog.Materials[0].Clone());
        var col = m.AddSection(Profile("Двутавр 30"));
        var beam = m.AddSection(Profile("Двутавр 36"));
        var a = m.AddNode(0, 0); var c = m.AddNode(0, 5); var d = m.AddNode(12, 5); var b = m.AddNode(12, 0);
        var left = m.AddBar(a, c, steel, col); var top = m.AddBar(c, d, steel, beam); m.AddBar(d, b, steel, col);
        m.AddSupport(Support.Fixed(a.Id));
        m.AddSupport(Support.Pinned(b.Id));

        m.AddLoadCase("Снег").Add(BarDistributedLoad.Uniform(top.Id, -15e3));
        m.AddLoadCase("Ветер").Add(BarDistributedLoad.Uniform(left.Id, 2.5e3, LoadDirection.GlobalX));
        m.AddCombination("Снег + 0.9·Ветер", (m.LoadCases[0], 1.0), (m.LoadCases[1], 0.9));
        return m;
    }

    /// <summary>Ферма с параллельными поясами, 4 панели по 3 м, высота 3 м.</summary>
    public static StructuralModel Truss()
    {
        var m = new StructuralModel { Units = UnitPreset.Structural };
        var steel = m.AddMaterial(Catalog.Materials[0].Clone());
        var chord = m.AddSection(Section.Pipe(0, 0.159, 0.006));
        var web = m.AddSection(Section.Pipe(0, 0.102, 0.004));
        var bottom = Enumerable.Range(0, 5).Select(i => m.AddNode(3 * i, 0)).ToArray();
        var top = Enumerable.Range(0, 5).Select(i => m.AddNode(3 * i, 3)).ToArray();
        for (int i = 0; i < 4; i++)
        {
            m.AddBar(bottom[i], bottom[i + 1], steel, chord, true, true);
            m.AddBar(top[i], top[i + 1], steel, chord, true, true);
            m.AddBar(i < 2 ? bottom[i] : bottom[i + 1], i < 2 ? top[i + 1] : top[i], steel, web, true, true);
        }
        for (int i = 0; i < 5; i++) m.AddBar(bottom[i], top[i], steel, web, true, true);
        m.AddSupport(Support.Pinned(bottom[0].Id));
        m.AddSupport(Support.Roller(bottom[4].Id));

        var lc = m.AddLoadCase("Узловая нагрузка");
        for (int i = 0; i < 5; i++) lc.Add(new NodalLoad(top[i].Id, fy: i is 0 or 4 ? -15e3 : -30e3));
        return m;
    }

    private static Section Profile(string name) =>
        Catalog.Families.SelectMany(f => f.Profiles).First(p => p.Name == name).Clone(0);
}
