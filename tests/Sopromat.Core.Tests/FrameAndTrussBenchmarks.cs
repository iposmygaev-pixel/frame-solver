using Sopromat.Core.Analysis;
using Sopromat.Core.Model;
using Sopromat.Core.Results;
using Xunit;
using static Sopromat.Core.Tests.TestKit;

namespace Sopromat.Core.Tests;

public class FrameAndTrussBenchmarks
{
    [Fact]
    public void TriangularTruss()
    {
        var t = new TestKit();
        var a = t.N(0); var top = t.N(2, 2); var c = t.N(4);
        var ab = t.B(a, top, true, true);
        var bc = t.B(top, c, true, true);
        var ac = t.B(a, c, true, true);
        t.Model.AddSupport(Support.Pinned(a.Id));
        t.Model.AddSupport(Support.Roller(c.Id));
        t.Case.Add(new NodalLoad(top.Id, fy: -10e3));

        var r = t.Solve();
        Close(-10e3 / Math.Sqrt(2), r.Bars[ab.Id].Evaluate(Quantity.N, 1));
        Close(-10e3 / Math.Sqrt(2), r.Bars[bc.Id].Evaluate(Quantity.N, 1));
        Close(5e3, r.Bars[ac.Id].Evaluate(Quantity.N, 2));
        Close(0, r.Bars[ab.Id].Extremes(Quantity.M).AbsMax, 1e-9);
    }

    [Fact]
    public void ThreeHingedFrame_UniformOnBeam()
    {
        var t = new TestKit();
        var a = t.N(0); var c = t.N(0, 4); var d = t.N(3, 4); var e = t.N(6, 4); var b = t.N(6);
        t.B(a, c);
        var cd = t.B(c, d, endHinge: true);
        var de = t.B(d, e);
        t.B(e, b);
        t.Model.AddSupport(Support.Pinned(a.Id));
        t.Model.AddSupport(Support.Pinned(b.Id));
        t.Case.Add(BarDistributedLoad.Uniform(cd.Id, -10e3)).Add(BarDistributedLoad.Uniform(de.Id, -10e3));

        var r = t.Solve();
        Close(30e3, r.Reaction(a.Id).Ry);
        Close(30e3, r.Reaction(b.Id).Ry);
        Close(11.25e3, r.Reaction(a.Id).Rx);                            // распор H = (qL²/8)/f
        Close(-11.25e3, r.Reaction(b.Id).Rx);
        Close(0, r.Bars[cd.Id].End.M, 1e-9);
        Close(0, r.Bars[de.Id].Start.M, 1e-9);
        Close(-11.25e3 * 4, r.Bars[cd.Id].Start.M);                    // момент в карнизном узле
    }

    [Fact]
    public void PortalFrame_FixedBases_HorizontalLoad()
    {
        // Одинаковые EI, h = L (k = 1), продольные деформации пренебрежимо малы:
        // M_осн = (H·h/2)·(3k+1)/(6k+1), M_верх = (H·h/2)·3k/(6k+1).
        var t = new TestKit(area: 10);
        var a = t.N(0); var c = t.N(0, 4); var d = t.N(4, 4); var b = t.N(4);
        var col = t.B(a, c); t.B(c, d); t.B(d, b);
        t.Model.AddSupport(Support.Fixed(a.Id));
        t.Model.AddSupport(Support.Fixed(b.Id));
        t.Case.Add(new NodalLoad(c.Id, fx: 10e3));

        var r = t.Solve();
        double half = 10e3 * 4 / 2;
        Close(-5e3, r.Reaction(a.Id).Rx, 1e-5);
        Close(half * 4 / 7, Math.Abs(r.Bars[col.Id].Start.M), 1e-5);
        Close(half * 3 / 7, Math.Abs(r.Bars[col.Id].End.M), 1e-5);
    }

    [Fact]
    public void InclinedRoller()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(4);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Pinned(a.Id));
        t.Model.AddSupport(Support.Roller(b.Id, surfaceAngle: 30));
        t.Case.Add(new BarPointLoad(bar.Id, 2, fy: -10e3));

        var r = t.Solve();
        double rb = 5e3 / Math.Cos(Math.PI / 6);
        Close(rb, r.Reaction(b.Id).LocalRy);
        Close(5e3, r.Reaction(b.Id).Ry);
        Close(-rb * 0.5, r.Reaction(b.Id).Rx);
        Close(rb * 0.5, r.Reaction(a.Id).Rx);
        Close(-rb * 0.5, r.Bars[bar.Id].Evaluate(Quantity.N, 3));      // стержень сжат распором
    }

    [Fact]
    public void SpringSupport()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(6);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Pinned(a.Id));
        t.Model.AddSupport(new Support { NodeId = b.Id, SpringY = 1e6 });
        t.Case.Add(BarDistributedLoad.Uniform(bar.Id, -10e3));

        var r = t.Solve();
        Close(30e3, r.Reaction(b.Id).Ry);
        Close(-0.03, r.Displacements[b.Id].Uy);
    }

    [Fact]
    public void LoadCombination_IsLinearSuperposition()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(6);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Fixed(a.Id));
        t.Model.AddSupport(Support.Roller(b.Id));
        var dead = t.Case.Add(BarDistributedLoad.Uniform(bar.Id, -10e3));
        var live = t.Model.AddLoadCase("Полезная").Add(new BarPointLoad(bar.Id, 2, fy: -7e3));
        var combo = t.Model.AddCombination("1.2D+1.5L", (dead, 1.2), (live, 1.5));

        var res = StaticAnalysis.Run(t.Model);
        double m1 = res.LoadCase(dead.Id).Bars[bar.Id].Evaluate(Quantity.M, 0);
        double m2 = res.LoadCase(live.Id).Bars[bar.Id].Evaluate(Quantity.M, 0);
        Close(1.2 * m1 + 1.5 * m2, res.Combination(combo.Id).Bars[bar.Id].Evaluate(Quantity.M, 0));
        Assert.True(res.Combination(combo.Id).IsCombination);
    }
}
