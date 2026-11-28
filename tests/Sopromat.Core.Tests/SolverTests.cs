using System.Diagnostics;
using Sopromat.Core.Analysis;
using Sopromat.Core.Catalogs;
using Sopromat.Core.Model;
using Sopromat.Core.Results;
using Sopromat.Project;
using Xunit;
using static Sopromat.Core.Tests.TestKit;

namespace Sopromat.Core.Tests;

/// <summary>Ленточный решатель и перенумерация узлов.</summary>
public class SolverTests
{
    /// <summary>Многоэтажная рама: bays пролётов по 6 м, storeys этажей по 3.5 м, вертикальная и ветровая нагрузки.</summary>
    private static StructuralModel MultiStorey(int bays, int storeys)
    {
        var m = new StructuralModel();
        var mat = m.AddMaterial(Catalog.Materials[0].Clone());
        var sec = m.AddSection(Catalog.IBeams.Profiles[10].Clone(0));
        var n = new Node[bays + 1, storeys + 1];
        for (int i = 0; i <= bays; i++) for (int j = 0; j <= storeys; j++) n[i, j] = m.AddNode(6 * i, 3.5 * j);
        var q = m.AddLoadCase("q"); var w = m.AddLoadCase("w");
        for (int i = 0; i <= bays; i++)
        {
            m.AddSupport(Support.Fixed(n[i, 0].Id));
            for (int j = 0; j < storeys; j++) m.AddBar(n[i, j], n[i, j + 1], mat, sec);
        }
        for (int j = 1; j <= storeys; j++)
            for (int i = 0; i < bays; i++) q.Add(BarDistributedLoad.Uniform(m.AddBar(n[i, j], n[i + 1, j], mat, sec).Id, -20e3));
        for (int j = 1; j <= storeys; j++) w.Add(new NodalLoad(n[0, j].Id, fx: 5e3));
        return m;
    }

    [Fact]
    public void ResultsDoNotDependOnNodeOrder()
    {
        var a = Examples.Truss();
        var b = a.Clone();
        b.Nodes.Reverse();
        var rnd = new Random(1);
        b.Nodes = b.Nodes.OrderBy(_ => rnd.Next()).ToList();
        var ra = StaticAnalysis.Run(a).LoadCases[0];
        var rb = StaticAnalysis.Run(b).LoadCases[0];
        foreach (var bar in a.Bars)
            Close(ra.Bars[bar.Id].Evaluate(Quantity.N, 0.5), rb.Bars[bar.Id].Evaluate(Quantity.N, 0.5), 1e-9);
        foreach (var node in a.Nodes)
            Close(ra.Displacements[node.Id].Uy, rb.Displacements[node.Id].Uy, 1e-9);
    }

    [Fact]
    public void LargeFrame_IsFastAndInEquilibrium()
    {
        var m = MultiStorey(15, 30);          // 496 узлов, 930 стержней, ~1500 степеней свободы
        StaticAnalysis.Run(MultiStorey(2, 2)); // прогрев JIT
        var sw = Stopwatch.StartNew();
        var r = StaticAnalysis.Run(m);
        sw.Stop();
        Assert.True(sw.ElapsedMilliseconds < 3000, $"Расчёт занял {sw.ElapsedMilliseconds} мс");
        foreach (var c in r.All)
        {
            double scale = c.Reactions.Sum(x => Math.Abs(x.Rx) + Math.Abs(x.Ry));
            Assert.True(Math.Abs(c.Equilibrium.Fx) + Math.Abs(c.Equilibrium.Fy) < 1e-8 * scale);
        }
        // Сумма вертикальных реакций = полная вертикальная нагрузка: 30 этажей × 15 пролётов × 6 м × 20 кН/м
        Close(30 * 15 * 6 * 20e3, r.LoadCases[0].Reactions.Sum(x => x.Ry), 1e-9);
    }

    [Fact]
    public void ReverseCuthillMcKee_ReducesBandwidthOfShuffledChain()
    {
        // Цепочка узлов, пронумерованная вразнобой: после перенумерации соседние узлы — соседние номера.
        int count = 200;
        var rnd = new Random(7);
        var label = Enumerable.Range(0, count).OrderBy(_ => rnd.Next()).ToArray();
        var edges = Enumerable.Range(0, count - 1).Select(i => (label[i], label[i + 1])).ToList();
        var pos = NodeOrdering.ReverseCuthillMcKee(count, edges);
        Assert.Equal(count, pos.Distinct().Count());
        Assert.Equal(1, edges.Max(e => Math.Abs(pos[e.Item1] - pos[e.Item2])));
    }
}
