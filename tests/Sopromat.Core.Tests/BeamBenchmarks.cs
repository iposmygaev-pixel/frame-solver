using Sopromat.Core.Model;
using Sopromat.Core.Results;
using Xunit;
using static Sopromat.Core.Tests.TestKit;

namespace Sopromat.Core.Tests;

/// <summary>Балки с известными аналитическими решениями. Знак q &lt; 0 — нагрузка вниз.</summary>
public class BeamBenchmarks
{
    [Fact]
    public void SimplySupported_Uniform()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(6);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Pinned(a.Id));
        t.Model.AddSupport(Support.Roller(b.Id));
        t.Case.Add(BarDistributedLoad.Uniform(bar.Id, -10e3));

        var r = t.Solve();
        var br = r.Bars[bar.Id];
        Close(30e3, r.Reaction(a.Id).Ry);
        Close(30e3, r.Reaction(b.Id).Ry);
        Close(0, r.Reaction(a.Id).Rx);
        Close(30e3, br.Evaluate(Quantity.Q, 0));
        Close(-30e3, br.Evaluate(Quantity.Q, 6, Side.Left));
        Close(45e3, br.Evaluate(Quantity.M, 3));                       // qL²/8
        Close(-5 * 10e3 * Math.Pow(6, 4) / (384 * EI), br.Evaluate(Quantity.Deflection, 3)); // 5qL⁴/384EI

        var ext = br.Extremes(Quantity.M);
        Close(45e3, ext.Max);
        Close(3, ext.XMax, 1e-6);
        Close(0, br.Evaluate(Quantity.Deflection, 6), 1e-9);            // согласованность с узлом
    }

    [Fact]
    public void SimplySupported_Uniform_MeshIndependent()
    {
        var t = new TestKit();
        var a = t.N(0); var m = t.N(3); var b = t.N(6);
        var b1 = t.B(a, m); var b2 = t.B(m, b);
        t.Model.AddSupport(Support.Pinned(a.Id));
        t.Model.AddSupport(Support.Roller(b.Id));
        t.Case.Add(BarDistributedLoad.Uniform(b1.Id, -10e3)).Add(BarDistributedLoad.Uniform(b2.Id, -10e3));

        var r = t.Solve();
        Close(-5 * 10e3 * Math.Pow(6, 4) / (384 * EI), r.Displacements[m.Id].Uy);
        Close(0, r.Displacements[m.Id].Rz, 1e-9);
        Close(45e3, r.Bars[b1.Id].End.M);
    }

    [Fact]
    public void Cantilever_TipLoad()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(3);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Fixed(a.Id));
        t.Case.Add(new NodalLoad(b.Id, fy: -5e3));

        var r = t.Solve();
        Close(5e3, r.Reaction(a.Id).Ry);
        Close(15e3, r.Reaction(a.Id).Mz);
        Close(-15e3, r.Bars[bar.Id].Evaluate(Quantity.M, 0));           // растянуто верхнее волокно
        Close(-5e3 * 27 / (3 * EI), r.Displacements[b.Id].Uy);          // PL³/3EI
        Close(-5e3 * 9 / (2 * EI), r.Displacements[b.Id].Rz);           // PL²/2EI
    }

    [Fact]
    public void FixedFixed_Uniform()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(6);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Fixed(a.Id));
        t.Model.AddSupport(Support.Fixed(b.Id));
        t.Case.Add(BarDistributedLoad.Uniform(bar.Id, -10e3));

        var r = t.Solve();
        var br = r.Bars[bar.Id];
        Close(-30e3, br.Evaluate(Quantity.M, 0));                       // qL²/12
        Close(-30e3, br.Evaluate(Quantity.M, 6));
        Close(15e3, br.Evaluate(Quantity.M, 3));                        // qL²/24
        Close(-10e3 * Math.Pow(6, 4) / (384 * EI), br.Evaluate(Quantity.Deflection, 3));
    }

    [Fact]
    public void ProppedCantilever_Uniform()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(8);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Fixed(a.Id));
        t.Model.AddSupport(Support.Roller(b.Id));
        t.Case.Add(BarDistributedLoad.Uniform(bar.Id, -10e3));

        var r = t.Solve();
        double q = 10e3, L = 8;
        Close(3 * q * L / 8, r.Reaction(b.Id).Ry);
        Close(-q * L * L / 8, r.Bars[bar.Id].Evaluate(Quantity.M, 0));
        var ext = r.Bars[bar.Id].Extremes(Quantity.M);
        Close(9 * q * L * L / 128, ext.Max);
        Close(5 * L / 8, ext.XMax, 1e-6);
    }

    [Fact]
    public void TwoSpanContinuous_Uniform()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(5); var c = t.N(10);
        var b1 = t.B(a, b); var b2 = t.B(b, c);
        t.Model.AddSupport(Support.Pinned(a.Id));
        t.Model.AddSupport(Support.Roller(b.Id));
        t.Model.AddSupport(Support.Roller(c.Id));
        t.Case.Add(BarDistributedLoad.Uniform(b1.Id, -10e3)).Add(BarDistributedLoad.Uniform(b2.Id, -10e3));

        var r = t.Solve();
        Close(0.375 * 10e3 * 5, r.Reaction(a.Id).Ry);
        Close(1.25 * 10e3 * 5, r.Reaction(b.Id).Ry);
        Close(-10e3 * 25 / 8, r.Bars[b1.Id].End.M);
        Close(-10e3 * 25 / 8, r.Bars[b2.Id].Start.M);
    }

    [Fact]
    public void PointLoadInsideSpan()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(4);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Pinned(a.Id));
        t.Model.AddSupport(Support.Roller(b.Id));
        t.Case.Add(new BarPointLoad(bar.Id, 2, fy: -8e3));

        var r = t.Solve();
        var br = r.Bars[bar.Id];
        Close(8e3, br.Evaluate(Quantity.M, 2));                         // PL/4
        Close(4e3, br.Evaluate(Quantity.Q, 2, Side.Left));              // скачок Q
        Close(-4e3, br.Evaluate(Quantity.Q, 2, Side.Right));
        Close(-8e3 * 64 / (48 * EI), br.Evaluate(Quantity.Deflection, 2)); // PL³/48EI
    }

    [Fact]
    public void TriangularLoad()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(6);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Pinned(a.Id));
        t.Model.AddSupport(Support.Roller(b.Id));
        t.Case.Add(new BarDistributedLoad(bar.Id, 0, -12e3));

        var r = t.Solve();
        double q0 = 12e3, L = 6;
        Close(q0 * L / 6, r.Reaction(a.Id).Ry);
        Close(q0 * L / 3, r.Reaction(b.Id).Ry);
        var ext = r.Bars[bar.Id].Extremes(Quantity.M);
        Close(q0 * L * L / (9 * Math.Sqrt(3)), ext.Max);
        Close(L / Math.Sqrt(3), ext.XMax, 1e-6);
    }

    [Fact]
    public void PartialUniformLoad()
    {
        // q на участке [a; L] свободно опёртой балки: RA = q·c²/(2L), c = L − a.
        var t = new TestKit();
        var a = t.N(0); var b = t.N(10);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Pinned(a.Id));
        t.Model.AddSupport(Support.Roller(b.Id));
        t.Case.Add(new BarDistributedLoad(bar.Id, -4e3, start: 6));

        var r = t.Solve();
        Close(4e3 * 16 / 20, r.Reaction(a.Id).Ry);
        Close(4e3 * 16 / 20 * 6, r.Bars[bar.Id].Evaluate(Quantity.M, 6));
    }

    [Fact]
    public void PointMomentInsideSpan()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(6);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Pinned(a.Id));
        t.Model.AddSupport(Support.Roller(b.Id));
        t.Case.Add(new BarPointLoad(bar.Id, 2, mz: 12e3));

        var r = t.Solve();
        var br = r.Bars[bar.Id];
        Close(2e3, r.Reaction(a.Id).Ry);
        Close(-2e3, r.Reaction(b.Id).Ry);
        Close(4e3, br.Evaluate(Quantity.M, 2, Side.Left));
        Close(-8e3, br.Evaluate(Quantity.M, 2, Side.Right));            // скачок на величину момента
        Close(0, br.Evaluate(Quantity.M, 6), 1e-9);
    }

    [Fact]
    public void InclinedBeam_ProjectedVerticalLoad()
    {
        // Наклонная балка 4×3 м, нагрузка на горизонтальную проекцию: M_max = q·l²/8, l = 4 м.
        var t = new TestKit();
        var a = t.N(0); var b = t.N(4, 3);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Pinned(a.Id));
        t.Model.AddSupport(Support.Roller(b.Id));
        t.Case.Add(new BarDistributedLoad(bar.Id, -10e3, projected: true));

        var r = t.Solve();
        Close(20e3, r.Reaction(a.Id).Ry);
        Close(20e3, r.Reaction(b.Id).Ry);
        Close(20e3, r.Bars[bar.Id].Evaluate(Quantity.M, 2.5));
    }
}

public class SelfWeightTests
{
    [Fact]
    public void SelfWeight_IsRhoGA_AndCombinesLinearly()
    {
        var m = new StructuralModel();
        var mat = m.AddMaterial(Material.Steel());                     // ρ = 7850 кг/м³
        var sec = m.AddSection(Section.Rectangle(0, 0.1, 0.2));        // A = 0.02 м²
        var a = m.AddNode(0, 0); var b = m.AddNode(6, 0);
        var bar = m.AddBar(a, b, mat, sec);
        m.AddSupport(Support.Pinned(a.Id)); m.AddSupport(Support.Roller(b.Id));
        var dead = m.AddLoadCase("Собственный вес");
        dead.SelfWeight = true;
        var live = m.AddLoadCase("Полезная").Add(BarDistributedLoad.Uniform(bar.Id, -1e3));
        var combo = m.AddCombination("1.1СВ + 1.2П", (dead, 1.1), (live, 1.2));

        var r = Sopromat.Core.Analysis.StaticAnalysis.Run(m);
        double q = 7850 * 9.81 * 0.02;
        TestKit.Close(q * 6 / 2, r.LoadCase(dead.Id).Reaction(a.Id).Ry);
        TestKit.Close(q * 36 / 8, r.LoadCase(dead.Id).Bars[bar.Id].Evaluate(Quantity.M, 3));
        TestKit.Close((1.1 * q + 1.2 * 1e3) * 36 / 8, r.Combination(combo.Id).Bars[bar.Id].Evaluate(Quantity.M, 3));
        Assert.Empty(r.Warnings);
    }

    [Fact]
    public void SelfWeight_RequiresDensity()
    {
        var m = new StructuralModel();
        var mat = m.AddMaterial("Без плотности", 2e11);
        var sec = m.AddSection(Section.Rectangle(0, 0.1, 0.2));
        var a = m.AddNode(0, 0); var b = m.AddNode(6, 0);
        m.AddBar(a, b, mat, sec);
        m.AddSupport(Support.Fixed(a.Id));
        m.AddLoadCase("СВ").SelfWeight = true;
        var ex = Assert.Throws<Sopromat.Core.Analysis.ModelValidationException>(() => Sopromat.Core.Analysis.StaticAnalysis.Run(m));
        Assert.Contains("плотность", ex.Message);
    }
}
