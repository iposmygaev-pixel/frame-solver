using Sopromat.Core.Analysis;
using Sopromat.Core.Editing;
using Sopromat.Core.Model;
using Sopromat.Core.Results;
using Xunit;
using static Sopromat.Core.Tests.TestKit;

namespace Sopromat.Core.Tests;

public class GroupEditingTests
{
    [Fact]
    public void Array_BuildsMultiBayFrame_WithSharedColumns()
    {
        var t = new TestKit();
        var a = t.N(0); var c = t.N(0, 4); var d = t.N(6, 4); var b = t.N(6);
        var col1 = t.B(a, c); var beam = t.B(c, d); var col2 = t.B(d, b);
        t.Model.AddSupport(Support.Fixed(a.Id)); t.Model.AddSupport(Support.Fixed(b.Id));
        t.Case.Add(BarDistributedLoad.Uniform(beam.Id, -10e3)).Add(new NodalLoad(c.Id, fx: 5e3));

        // Копируем пролёт: балка и правая стойка, вдоль X на 6 м, два раза.
        var r = t.Model.Array(Array.Empty<int>(), new[] { beam.Id, col2.Id }, 6, 0, 2, new CopyOptions(Loads: true, Supports: true));

        Assert.Equal(8, t.Model.Nodes.Count);        // 4 + по 2 новых узла на пролёт
        Assert.Equal(7, t.Model.Bars.Count);         // 3 + по 2 стержня на пролёт
        Assert.Equal(4, r.Nodes.Count);
        Assert.Equal(4, t.Model.Supports.Count);     // заделки под новыми стойками
        Assert.Equal(3, t.Case.Loads.OfType<BarDistributedLoad>().Count());
        Assert.Single(t.Case.Loads.OfType<NodalLoad>());   // узловая сила — не на копируемом узле
        StaticAnalysis.Run(t.Model);                 // схема корректна
    }

    [Fact]
    public void Mirror_HalfFrame_GivesSymmetricResults()
    {
        var t = new TestKit();
        var a = t.N(0); var c = t.N(0, 4); var mid = t.N(3, 4);
        var col = t.B(a, c); var half = t.B(c, mid);
        t.Model.AddSupport(Support.Fixed(a.Id));
        t.Case.Add(BarDistributedLoad.Uniform(half.Id, -10e3)).Add(new BarPointLoad(half.Id, 1, fy: -4e3));

        t.Model.Mirror(new[] { a.Id, c.Id, mid.Id }, new[] { col.Id, half.Id }, MirrorAxis.Vertical, 3,
            new CopyOptions(Loads: true, Supports: true));

        Assert.Equal(5, t.Model.Nodes.Count);        // средний узел общий
        Assert.Equal(4, t.Model.Bars.Count);
        var r = StaticAnalysis.Run(t.Model).LoadCases[0];
        var b = t.Model.Nodes.Single(n => n.X == 6 && n.Y == 0);
        Close(r.Reaction(a.Id).Ry, r.Reaction(b.Id).Ry);
        Close(r.Reaction(a.Id).Rx, -r.Reaction(b.Id).Rx);
        Close(r.Reaction(a.Id).Mz, -r.Reaction(b.Id).Mz);
        Close(0, r.Displacements[mid.Id].Ux, 1e-9);
        Close(0, r.Displacements[mid.Id].Rz, 1e-9);
    }

    [Fact]
    public void Mirror_ReflectsLoadSigns()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(2, 0);
        var bar = t.B(a, b);
        t.Case.Add(new NodalLoad(b.Id, fx: 3, fy: -5, mz: 7))
              .Add(BarDistributedLoad.Uniform(bar.Id, 2, LoadDirection.GlobalX))
              .Add(BarDistributedLoad.Uniform(bar.Id, -4, LoadDirection.LocalY))
              .Add(new BarPointLoad(bar.Id, 0.5, fx: 1, fy: 2, mz: 3, axes: LoadAxes.Local));

        t.Model.Mirror(new[] { b.Id }, new[] { bar.Id }, MirrorAxis.Vertical, 5, new CopyOptions());

        var nodal = t.Case.Loads.OfType<NodalLoad>().Last();
        Assert.Equal((-3.0, -5.0, -7.0), (nodal.Fx, nodal.Fy, nodal.Mz));
        var dist = t.Case.Loads.OfType<BarDistributedLoad>().Skip(2).ToList();
        Assert.Equal(-2, dist[0].Q1);                // GlobalX меняет знак при вертикальной оси
        Assert.Equal(4, dist[1].Q1);                 // LocalY меняет знак при любом отражении
        var point = t.Case.Loads.OfType<BarPointLoad>().Last();
        Assert.Equal((1.0, -2.0, -3.0), (point.Fx, point.Fy, point.Mz));
    }

    [Fact]
    public void Move_RefusesToOverlapExistingNode()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(2); var c = t.N(4);
        t.B(a, b); t.B(b, c);
        Assert.False(t.Model.Move(new[] { c.Id }, Array.Empty<int>(), -2, 0));
        Assert.Equal(4, c.X);
        Assert.True(t.Model.Move(new[] { c.Id }, Array.Empty<int>(), 0, 1));
        Assert.Equal(1, c.Y);
    }

    [Fact]
    public void DeleteGroup_RemovesBarsAndNodes()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(2); var c = t.N(4);
        var b1 = t.B(a, b); t.B(b, c);
        t.Model.DeleteGroup(new[] { c.Id }, new[] { b1.Id });
        Assert.Empty(t.Model.Bars);
    }
}
