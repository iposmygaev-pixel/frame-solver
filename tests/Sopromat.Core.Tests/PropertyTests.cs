using Sopromat.Core.Analysis;
using Sopromat.Core.Editing;
using Sopromat.Core.Model;
using Sopromat.Core.Results;
using Sopromat.Project;
using Xunit;
using static Sopromat.Core.Tests.TestKit;

namespace Sopromat.Core.Tests;

/// <summary>
/// Свойства, которые обязаны выполняться для любой линейной стержневой системы, — на случайных многопролётных
/// многоэтажных рамах: равновесие, суперпозиция, пропорциональность, взаимность перемещений, независимость
/// от разбиения стержней и от поворота схемы, сохранение в файл.
/// </summary>
public class PropertyTests
{
    public static IEnumerable<object[]> Seeds => Enumerable.Range(1, 8).Select(i => new object[] { i });

    /// <summary>Случайная рама: 1–3 пролёта, 1–3 этажа, основания — заделки или шарниры; нагрузки в местных осях.</summary>
    internal static (StructuralModel m, LoadCase a, LoadCase b, List<int> top) Frame(int seed, bool localLoads = false)
    {
        var rnd = new Random(seed);
        var t = new TestKit();
        var m = t.Model;
        int bays = rnd.Next(1, 4), stories = rnd.Next(1, 4);
        var xs = new List<double> { 0 };
        for (int i = 0; i < bays; i++) xs.Add(xs[^1] + 3 + rnd.NextDouble() * 4);
        var ys = new List<double> { 0 };
        for (int j = 0; j < stories; j++) ys.Add(ys[^1] + 2.5 + rnd.NextDouble() * 1.5);
        var grid = new Node[bays + 1, stories + 1];
        for (int i = 0; i <= bays; i++)
            for (int j = 0; j <= stories; j++) grid[i, j] = m.AddNode(xs[i], ys[j]);
        bool pinnedBase = rnd.Next(2) == 0;
        for (int i = 0; i <= bays; i++)
            m.AddSupport(pinnedBase ? Support.Pinned(grid[i, 0].Id) : Support.Fixed(grid[i, 0].Id));

        var beams = new List<Bar>();
        for (int j = 1; j <= stories; j++)
        {
            for (int i = 0; i <= bays; i++) m.AddBar(grid[i, j - 1], grid[i, j], t.Mat, t.Sec);
            for (int i = 0; i < bays; i++) beams.Add(m.AddBar(grid[i, j], grid[i + 1, j], t.Mat, t.Sec));
        }
        var a = t.Case;
        var b = m.AddLoadCase("Ветер");
        var dir = localLoads ? LoadDirection.LocalY : LoadDirection.GlobalY;
        var axes = localLoads ? LoadAxes.Local : LoadAxes.Global;
        foreach (var beam in beams)
        {
            double len = m.Length(beam);
            a.Add(new BarDistributedLoad(beam.Id, -(1 + rnd.NextDouble() * 9) * 1e3, -(1 + rnd.NextDouble() * 9) * 1e3, dir));
            if (rnd.Next(2) == 0) a.Add(new BarPointLoad(beam.Id, len * (0.2 + 0.6 * rnd.NextDouble()), fy: -rnd.NextDouble() * 2e4, mz: (rnd.NextDouble() - 0.5) * 1e4, axes: axes));
        }
        for (int j = 1; j <= stories; j++)
            b.Add(new NodalLoad(grid[0, j].Id, fx: (1 + rnd.NextDouble()) * 5e3, mz: localLoads ? 0 : (rnd.NextDouble() - 0.5) * 2e3));
        if (localLoads)   // в местных осях — горизонтальная нагрузка на колонну
            b.Add(new BarDistributedLoad(m.Bars[0].Id, 2e3, 2e3, LoadDirection.LocalY));
        var top = Enumerable.Range(0, bays + 1).Select(i => grid[i, stories].Id).ToList();
        return (m, a, b, top);
    }

    private static void AssertEquilibrium(AnalysisResult r)
    {
        foreach (var c in r.All)
        {
            double scale = 1 + c.Reactions.Sum(x => Math.Abs(x.Rx) + Math.Abs(x.Ry) + Math.Abs(x.Mz));
            Assert.True(Math.Abs(c.Equilibrium.Fx) < 1e-9 * scale, $"{c.Name}: ΣFx = {c.Equilibrium.Fx}");
            Assert.True(Math.Abs(c.Equilibrium.Fy) < 1e-9 * scale, $"{c.Name}: ΣFy = {c.Equilibrium.Fy}");
            Assert.True(Math.Abs(c.Equilibrium.Mz) < 1e-8 * scale, $"{c.Name}: ΣM = {c.Equilibrium.Mz}");
        }
    }

    private static double Scale(LoadCaseResult r) => 1 + r.Bars.Values.Max(b => Math.Max(Math.Abs(b.Start.M), Math.Abs(b.End.M)));

    [Theory, MemberData(nameof(Seeds))]
    public void RandomFrame_IsInEquilibrium(int seed)
    {
        var (m, _, _, _) = Frame(seed);
        var r = StaticAnalysis.Run(m);
        Assert.Empty(r.Warnings);
        AssertEquilibrium(r);
    }

    [Theory, MemberData(nameof(Seeds))]
    public void RandomFrame_CombinationIsLinearSuperposition(int seed)
    {
        var (m, a, b, _) = Frame(seed);
        var combo = m.AddCombination("1.3A + 0.7B", (a, 1.3), (b, 0.7));
        var r = StaticAnalysis.Run(m);
        var ra = r.LoadCase(a.Id); var rb = r.LoadCase(b.Id); var rc = r.Combination(combo.Id);
        double s = Scale(rc);
        foreach (var bar in m.Bars)
            foreach (double x in new[] { 0.0, 0.37, 0.5, 1.0 })
            {
                double pos = x * m.Length(bar);
                double expected = 1.3 * ra.Bars[bar.Id].Evaluate(Quantity.M, pos) + 0.7 * rb.Bars[bar.Id].Evaluate(Quantity.M, pos);
                Assert.True(Math.Abs(expected - rc.Bars[bar.Id].Evaluate(Quantity.M, pos)) < 1e-9 * s, $"стержень {bar.Id}, x = {pos}");
            }
        foreach (var n in m.Nodes)
            Close(1.3 * ra.Displacements[n.Id].Uy + 0.7 * rb.Displacements[n.Id].Uy, rc.Displacements[n.Id].Uy, 1e-9);
    }

    [Theory, MemberData(nameof(Seeds))]
    public void RandomFrame_ResultsAreProportionalToLoads(int seed)
    {
        var (m, a, _, _) = Frame(seed);
        var r1 = StaticAnalysis.Run(m).LoadCase(a.Id);
        a.Loads = a.Loads.Select(l => l.Scaled(-2.5)).ToList();
        var r2 = StaticAnalysis.Run(m).LoadCase(a.Id);
        foreach (var bar in m.Bars)
        {
            Close(-2.5 * r1.Bars[bar.Id].Start.M, r2.Bars[bar.Id].Start.M, 1e-9);
            Close(-2.5 * r1.Bars[bar.Id].End.N, r2.Bars[bar.Id].End.N, 1e-9);
        }
    }

    [Theory, MemberData(nameof(Seeds))]
    public void RandomFrame_MaxwellReciprocity(int seed)
    {
        var (m, a, b, top) = Frame(seed);
        int i = top[0], j = top[^1];
        a.Loads = new List<Load> { new NodalLoad(i, fy: 1) };
        b.Loads = new List<Load> { new NodalLoad(j, fx: 1) };
        var r = StaticAnalysis.Run(m);
        // Перемещение по Y в i от единичной силы X в j равно перемещению по X в j от единичной силы Y в i.
        Close(r.LoadCase(b.Id).Displacements[i].Uy, r.LoadCase(a.Id).Displacements[j].Ux, 1e-8);
    }

    [Theory, MemberData(nameof(Seeds))]
    public void RandomFrame_SplittingBarsDoesNotChangeResult(int seed)
    {
        var (m, a, _, _) = Frame(seed);
        var before = StaticAnalysis.Run(m).LoadCase(a.Id);
        var split = m.Clone();
        var rnd = new Random(seed * 31);
        foreach (var bar in m.Bars)
            split.SplitBar(bar.Id, split.Length(split.Bars.First(x => x.Id == bar.Id)) * (0.15 + 0.7 * rnd.NextDouble()));
        Assert.Equal(m.Bars.Count * 2, split.Bars.Count);
        var after = StaticAnalysis.Run(split).LoadCase(a.Id);
        double s = 1e-9 + m.Nodes.Max(n => Math.Abs(before.Displacements[n.Id].Uy) + Math.Abs(before.Displacements[n.Id].Ux));
        foreach (var n in m.Nodes)
        {
            Assert.True(Math.Abs(before.Displacements[n.Id].Ux - after.Displacements[n.Id].Ux) < 1e-8 * s, $"узел {n.Id}: Ux");
            Assert.True(Math.Abs(before.Displacements[n.Id].Uy - after.Displacements[n.Id].Uy) < 1e-8 * s, $"узел {n.Id}: Uy");
        }
        foreach (var re in before.Reactions)
            Close(re.Mz, after.Reaction(re.NodeId).Mz, 1e-7);
    }

    [Theory]
    [InlineData(1, 30.0)] [InlineData(2, 90.0)] [InlineData(3, 135.0)] [InlineData(4, 200.0)] [InlineData(5, -45.0)] [InlineData(6, 271.0)]
    public void RandomFrame_RotationInvariance(int seed, double degrees)
    {
        // Повернём всю схему вместе с нагрузками (нагрузки в местных осях, узловые — поворачиваем): усилия те же.
        var (m, a, b, _) = Frame(seed, localLoads: true);
        var r0 = StaticAnalysis.Run(m);
        double c = Math.Cos(degrees * Math.PI / 180), s = Math.Sin(degrees * Math.PI / 180);
        var rot = m.Clone();
        foreach (var n in rot.Nodes) (n.X, n.Y) = (c * n.X - s * n.Y, s * n.X + c * n.Y);
        foreach (var lc in rot.LoadCases)
            lc.Loads = lc.Loads.Select(l => l is NodalLoad nl ? new NodalLoad(nl.NodeId, c * nl.Fx - s * nl.Fy, s * nl.Fx + c * nl.Fy, nl.Mz) : l).ToList();
        var r1 = StaticAnalysis.Run(rot);
        foreach (var id in new[] { a.Id, b.Id })
            foreach (var bar in m.Bars)
            {
                var x = r0.LoadCase(id).Bars[bar.Id]; var y = r1.LoadCase(id).Bars[bar.Id];
                double sc = Scale(r0.LoadCase(id));
                Assert.True(Math.Abs(x.Start.M - y.Start.M) < 1e-8 * sc, $"M, стержень {bar.Id}");
                Assert.True(Math.Abs(x.End.N - y.End.N) < 1e-8 * sc, $"N, стержень {bar.Id}");
                Assert.True(Math.Abs(x.Start.Q - y.Start.Q) < 1e-8 * sc, $"Q, стержень {bar.Id}");
            }
    }

    [Theory, MemberData(nameof(Seeds))]
    public void RandomFrame_SurvivesFileRoundTrip(int seed)
    {
        var (m, a, _, _) = Frame(seed);
        m.AddCombination("Σ", (a, 1.1));
        var back = ProjectFile.Deserialize(ProjectFile.Serialize(m));
        var r0 = StaticAnalysis.Run(m); var r1 = StaticAnalysis.Run(back);
        Assert.Equal(r0.All.Count(), r1.All.Count());
        foreach (var (x, y) in r0.All.Zip(r1.All))
            foreach (var bar in m.Bars)
                Assert.Equal(x.Bars[bar.Id].Start.M, y.Bars[bar.Id].Start.M, 9);
    }

    [Theory, MemberData(nameof(Seeds))]
    public void RandomFrame_CloneIsDeepAndIndependent(int seed)
    {
        var (m, a, _, _) = Frame(seed);
        var copy = m.Clone();
        copy.Nodes[^1].X += 10;
        copy.LoadCases[0].Loads.Clear();
        copy.Materials[0].E = 1;
        copy.Sections[0].I = 1;
        Assert.NotEqual(m.Nodes[^1].X, copy.Nodes[^1].X);
        Assert.NotEmpty(a.Loads);
        Assert.Equal(E, m.Materials[0].E);
        Assert.Equal(I, m.Sections[0].I);
    }
}
