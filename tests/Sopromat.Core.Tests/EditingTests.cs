using Sopromat.Core.Analysis;
using Sopromat.Core.Editing;
using Sopromat.Core.Model;
using Sopromat.Core.Results;
using Xunit;
using static Sopromat.Core.Tests.TestKit;

namespace Sopromat.Core.Tests;

public class EditingTests
{
    private static (TestKit t, Bar bar, Node a, Node b) Beam()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(10);
        var bar = t.B(a, b, endHinge: true);
        t.Model.AddSupport(Support.Fixed(a.Id));
        t.Model.AddSupport(Support.Roller(b.Id));
        t.Case.Add(new BarDistributedLoad(bar.Id, -2e3, -6e3, start: 2, end: 8))
              .Add(new BarPointLoad(bar.Id, 7, fy: -5e3))
              .Add(new BarPointLoad(bar.Id, 4, fy: -3e3, mz: 1e3));
        return (t, bar, a, b);
    }

    [Fact]
    public void SplitBar_KeepsResults()
    {
        var (t, bar, a, b) = Beam();
        var before = StaticAnalysis.Run(t.Model).LoadCases[0];

        var node = t.Model.SplitBar(bar.Id, 4);
        Assert.Equal(2, t.Model.Bars.Count);
        Assert.Contains(t.Case.Loads, l => l is NodalLoad n && n.NodeId == node.Id && n.Fy == -3e3 && n.Mz == 1e3);
        Assert.True(t.Model.Bars[1].EndHinge);
        Assert.False(t.Model.Bars[0].EndHinge);

        var after = StaticAnalysis.Run(t.Model).LoadCases[0];
        Close(before.Reaction(a.Id).Ry, after.Reaction(a.Id).Ry);
        Close(before.Reaction(a.Id).Mz, after.Reaction(a.Id).Mz);
        Close(before.Reaction(b.Id).Ry, after.Reaction(b.Id).Ry);
        Close(before.Bars[bar.Id].Evaluate(Quantity.M, 6), after.Bars[t.Model.Bars[1].Id].Evaluate(Quantity.M, 2));
        Close(before.Bars[bar.Id].Evaluate(Quantity.Deflection, 6), after.Bars[t.Model.Bars[1].Id].Evaluate(Quantity.Deflection, 2));
    }

    [Fact]
    public void DeleteBar_RemovesLoadsAndOrphanNodes()
    {
        var (t, bar, _, _) = Beam();
        t.Model.DeleteBar(bar.Id);
        Assert.Empty(t.Model.Bars);
        Assert.Empty(t.Model.Nodes);
        Assert.Empty(t.Model.Supports);
        Assert.Empty(t.Case.Loads);
    }

    [Fact]
    public void DeleteNode_RemovesConnectedBars()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(5); var c = t.N(10);
        t.B(a, b); t.B(b, c);
        t.Case.Add(new NodalLoad(b.Id, fy: -1));
        t.Model.DeleteNode(b.Id);
        Assert.Empty(t.Model.Bars);
        Assert.Equal(2, t.Model.Nodes.Count);
        Assert.Empty(t.Case.Loads);
    }

    [Fact]
    public void DeleteLoadCase_RemovesEmptyCombinations()
    {
        var t = new TestKit();
        var other = t.Model.AddLoadCase("Второе");
        t.Model.AddCombination("Только первое", (t.Case, 1.2));
        t.Model.AddCombination("Оба", (t.Case, 1.0), (other, 1.0));
        t.Model.DeleteLoadCase(t.Case.Id);
        Assert.Single(t.Model.Combinations);
        Assert.Equal("Оба", t.Model.Combinations[0].Name);
        Assert.Single(t.Model.Combinations[0].Terms);
    }

    [Fact]
    public void FindBar_IgnoresBarsWithMissingNodes()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(5);
        t.B(a, b);
        t.Model.Bars.Add(new Bar(9, a.Id, 99, t.Mat.Id, t.Sec.Id));
        Assert.Equal(1, t.Model.FindBar(2, 0, 0.1)!.Value.bar.Id);
    }

    [Fact]
    public void AddBar_ReusesNodesAndRejectsDuplicates()
    {
        var t = new TestKit();
        Assert.NotNull(t.Model.AddBar(0, 0, 5, 0, t.Mat.Id, t.Sec.Id));
        Assert.NotNull(t.Model.AddBar(5, 0, 5, 3, t.Mat.Id, t.Sec.Id));
        Assert.Null(t.Model.AddBar(5, 0, 0, 0, t.Mat.Id, t.Sec.Id));
        Assert.Equal(3, t.Model.Nodes.Count);
        var hit = t.Model.FindBar(2.5, 0.05, 0.1);
        Assert.NotNull(hit);
        Close(2.5, hit!.Value.position);
    }
}
