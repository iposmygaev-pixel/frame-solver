using Sopromat.Core.Analysis;
using Sopromat.Core.Editing;
using Sopromat.Core.Model;
using Sopromat.Core.Results;
using Xunit;
using static Sopromat.Core.Tests.TestKit;

namespace Sopromat.Core.Tests;

/// <summary>Температурные воздействия и смещения опор — сравнение с решениями вручную.</summary>
public class TemperatureAndSettlementTests
{
    private const double Alpha = 1.2e-5, L = 4;

    private static TestKit Kit(double w = 0)
    {
        var t = new TestKit();
        t.Sec.W = w;            // h = 2I/W
        return t;
    }

    [Fact]
    public void UniformHeating_RestrainedBar_GetsCompression()
    {
        var t = Kit();
        var a = t.N(0); var b = t.N(L);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Pinned(a.Id));
        t.Model.AddSupport(Support.Pinned(b.Id));
        t.Case.Add(new BarTemperatureLoad(bar.Id, 30));
        var r = t.Solve();
        Close(-E * A * Alpha * 30, r.Bars[bar.Id].Evaluate(Quantity.N, L / 2));
        Close(0, r.Bars[bar.Id].Evaluate(Quantity.AxialDisplacement, L / 2), 1e-12);
    }

    [Fact]
    public void UniformHeating_FreeEnd_Expands()
    {
        var t = Kit();
        var a = t.N(0); var b = t.N(L);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Pinned(a.Id));
        t.Model.AddSupport(Support.Roller(b.Id));
        t.Case.Add(new BarTemperatureLoad(bar.Id, 30));
        var r = t.Solve();
        Close(0, r.Bars[bar.Id].Evaluate(Quantity.N, 1), 1e-9);
        Close(Alpha * 30 * L, r.Displacements[b.Id].Ux);
        Close(Alpha * 30 * L / 2, r.Bars[bar.Id].Evaluate(Quantity.AxialDisplacement, L / 2));
    }

    [Fact]
    public void Gradient_SimpleBeam_BendsWithoutMoment()
    {
        double w = 2e-4, h = 2 * I / w;            // h = 1 м
        var t = Kit(w);
        var a = t.N(0); var b = t.N(L);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Pinned(a.Id));
        t.Model.AddSupport(Support.Roller(b.Id));
        t.Case.Add(new BarTemperatureLoad(bar.Id, 0, gradient: 40));   // верх горячее
        var r = t.Solve();
        var br = r.Bars[bar.Id];
        Close(0, br.Evaluate(Quantity.M, L / 2), 1e-9);
        // Верх удлиняется — балка выгибается вверх: v(L/2) = α·ΔT·L²/(8h).
        Close(Alpha * 40 * L * L / (8 * h), br.Evaluate(Quantity.Deflection, L / 2));
        Close(Alpha * 40 * L * L / (8 * h), br.Extremes(Quantity.Deflection).Max);
    }

    [Fact]
    public void Gradient_FixedBeam_ConstantMomentNoDeflection()
    {
        double w = 2e-4, h = 2 * I / w;
        var t = Kit(w);
        var a = t.N(0); var b = t.N(L);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Fixed(a.Id));
        t.Model.AddSupport(Support.Fixed(b.Id));
        t.Case.Add(new BarTemperatureLoad(bar.Id, 0, gradient: 40));
        var r = t.Solve();
        var br = r.Bars[bar.Id];
        double m = EI * Alpha * 40 / h;
        Close(Math.Abs(m), Math.Abs(br.Evaluate(Quantity.M, 0.3)));
        Close(br.Evaluate(Quantity.M, 0.3), br.Evaluate(Quantity.M, 3.7));
        Close(0, br.Evaluate(Quantity.Deflection, L / 2), 1e-12);
        Close(0, r.Reaction(a.Id).Ry, 1e-9);
    }

    [Fact]
    public void Settlement_FixedBeam_EndMomentsAndShear()
    {
        const double delta = -0.01;
        var t = Kit();
        var a = t.N(0); var b = t.N(L);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Fixed(a.Id));
        t.Model.AddSupport(Support.Fixed(b.Id));
        t.Case.Add(new SupportDisplacement(b.Id, dy: delta));
        var r = t.Solve();
        Close(delta, r.Displacements[b.Id].Uy);
        Close(6 * EI * Math.Abs(delta) / (L * L), Math.Abs(r.Reaction(a.Id).Mz));
        Close(12 * EI * Math.Abs(delta) / (L * L * L), Math.Abs(r.Reaction(b.Id).Ry));
        Close(delta / 2, r.Bars[bar.Id].Evaluate(Quantity.Deflection, L / 2));
    }

    [Fact]
    public void Settlement_IsScaledInCombination_AndRejectedOnFreeDirection()
    {
        var t = Kit();
        var a = t.N(0); var b = t.N(L);
        t.B(a, b);
        t.Model.AddSupport(Support.Fixed(a.Id));
        t.Model.AddSupport(Support.Fixed(b.Id));
        t.Case.Add(new SupportDisplacement(b.Id, dy: -0.01));
        t.Model.Combinations.Add(new LoadCombination(1, "×2", (t.Case.Id, 2.0)));
        var all = StaticAnalysis.Run(t.Model);
        Close(-0.02, all.Combinations[0].Displacements[b.Id].Uy);

        var u = Kit();
        var c = u.N(0); var d = u.N(L);
        u.B(c, d);
        u.Model.AddSupport(Support.Pinned(c.Id));
        u.Model.AddSupport(Support.Roller(d.Id));
        u.Case.Add(new SupportDisplacement(d.Id, dx: 0.01));        // каток свободен по X
        var ex = Assert.Throws<ModelValidationException>(() => StaticAnalysis.Run(u.Model));
        Assert.Contains("незакреплённому", ex.Message);
    }

    [Fact]
    public void SplitBar_KeepsTemperatureOnBothParts_AndSameResult()
    {
        var t = Kit();
        var a = t.N(0); var b = t.N(L);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Pinned(a.Id));
        t.Model.AddSupport(Support.Pinned(b.Id));
        t.Case.Add(new BarTemperatureLoad(bar.Id, 30));
        t.Model.SplitBar(bar.Id, 1.5);
        Assert.Equal(2, t.Case.Loads.OfType<BarTemperatureLoad>().Count());
        var r = t.Solve();
        foreach (var br in r.Bars.Values) Close(-E * A * Alpha * 30, br.Evaluate(Quantity.N, 0.5));
    }
}

public class SupportRemovalTests
{
    [Fact]
    public void RemovingSupport_RemovesItsSettlements_SoCalculationStillRuns()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(4); var c = t.N(8);
        t.B(a, b); t.B(b, c);
        t.Model.AddSupport(Support.Pinned(a.Id));
        t.Model.AddSupport(Support.Roller(b.Id));
        t.Model.AddSupport(Support.Roller(c.Id));
        t.Case.Add(new SupportDisplacement(b.Id, dy: -0.01));
        t.Case.Add(BarDistributedLoad.Uniform(1, -1e3));
        t.Model.RemoveSupport(b.Id);
        Assert.DoesNotContain(t.Case.Loads, l => l is SupportDisplacement);
        Assert.Empty(ModelValidator.Check(t.Model));
        StaticAnalysis.Run(t.Model);
    }
}
