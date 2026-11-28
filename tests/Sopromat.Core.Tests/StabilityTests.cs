using Sopromat.Core.Analysis;
using Sopromat.Core.Model;
using Xunit;
using static Sopromat.Core.Tests.TestKit;

namespace Sopromat.Core.Tests;

/// <summary>Устойчивость: сравнение с решениями Эйлера Pкр = π²EI/(μL)².</summary>
public class StabilityTests
{
    private static double Euler(double mu, double l) => Math.PI * Math.PI * EI / Math.Pow(mu * l, 2);

    /// <summary>Вертикальная стойка длиной 4 м под силой P = 1 кН сверху; опоры задаются снаружи.</summary>
    private static (TestKit t, Node bottom, Node top) Column()
    {
        var t = new TestKit(area: 1);   // большая EA: продольные деформации не влияют
        var bottom = t.N(0, 0); var top = t.N(0, 4);
        t.B(bottom, top);
        t.Case.Add(new NodalLoad(top.Id, fy: -1e3));
        return (t, bottom, top);
    }

    private static double CriticalFactor(StructuralModel m)
    {
        var lin = StaticAnalysis.Run(m);
        return StabilityAnalysis.Run(m, lin)[0].CriticalFactor!.Value;
    }

    [Fact]
    public void PinnedPinned_Column()
    {
        var (t, bottom, top) = Column();
        t.Model.AddSupport(Support.Pinned(bottom.Id));
        t.Model.AddSupport(new Support { NodeId = top.Id, FixX = true });
        Close(Euler(1, 4) / 1e3, CriticalFactor(t.Model), 2e-3);
    }

    [Fact]
    public void Cantilever_Column()
    {
        var (t, bottom, _) = Column();
        t.Model.AddSupport(Support.Fixed(bottom.Id));
        Close(Euler(2, 4) / 1e3, CriticalFactor(t.Model), 2e-3);
    }

    [Fact]
    public void FixedFixed_Column()
    {
        var (t, bottom, top) = Column();
        t.Model.AddSupport(Support.Fixed(bottom.Id));
        t.Model.AddSupport(new Support { NodeId = top.Id, FixX = true, FixRz = true });
        Close(Euler(0.5, 4) / 1e3, CriticalFactor(t.Model), 5e-3);
    }

    [Fact]
    public void SwayPortal_WithRigidBeam()
    {
        // Две стойки с заделкой, ригель практически жёсткий: при сдвиге каждая стойка — μ = 1.
        var t = new TestKit(area: 1);
        var rigid = t.Model.AddSection(new Section(0, "Жёсткий", 1, 1e3 * I));
        var a = t.N(0, 0); var c = t.N(0, 4); var d = t.N(6, 4); var b = t.N(6, 0);
        t.B(a, c); t.Model.AddBar(c, d, t.Mat, rigid); t.B(d, b);
        t.Model.AddSupport(Support.Fixed(a.Id)); t.Model.AddSupport(Support.Fixed(b.Id));
        t.Case.Add(new NodalLoad(c.Id, fy: -1e3)).Add(new NodalLoad(d.Id, fy: -1e3));
        Close(Euler(1, 4) / 1e3, CriticalFactor(t.Model), 1e-2);
    }

    [Fact]
    public void Truss_CompressedMemberBuckles()
    {
        // Треугольная ферма: сжатые раскосы — шарнирные стержни длиной 2√2 м, N = −P/√2.
        var t = new TestKit(area: 1);
        var a = t.N(0); var top = t.N(2, 2); var c = t.N(4);
        t.B(a, top, true, true); t.B(top, c, true, true); t.B(a, c, true, true);
        t.Model.AddSupport(Support.Pinned(a.Id)); t.Model.AddSupport(Support.Roller(c.Id));
        t.Case.Add(new NodalLoad(top.Id, fy: -1e3));
        double n = 1e3 / Math.Sqrt(2);
        Close(Euler(1, 2 * Math.Sqrt(2)) / n, CriticalFactor(t.Model), 5e-3);
    }

    [Fact]
    public void NoCompression_NoBuckling()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(6);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Pinned(a.Id)); t.Model.AddSupport(Support.Roller(b.Id));
        t.Case.Add(BarDistributedLoad.Uniform(bar.Id, -10e3));
        var r = StabilityAnalysis.Run(t.Model, StaticAnalysis.Run(t.Model))[0];
        Assert.Null(r.CriticalFactor);
    }

    [Fact]
    public void ModeShape_IsNormalizedAndSmooth()
    {
        var (t, bottom, top) = Column();
        t.Model.AddSupport(Support.Pinned(bottom.Id));
        t.Model.AddSupport(new Support { NodeId = top.Id, FixX = true });
        var r = StabilityAnalysis.Run(t.Model, StaticAnalysis.Run(t.Model))[0];
        var pts = r.Mode[t.Model.Bars[0].Id];
        Assert.True(pts.Count > 10);
        Close(1, pts.Max(p => Math.Sqrt(p.Dx * p.Dx + p.Dy * p.Dy)), 1e-9);
        // Полуволна синуса: наибольший прогиб посередине, на концах ноль.
        var mid = pts.OrderByDescending(p => Math.Abs(p.Dx)).First();
        Close(2, mid.Y, 0.08);
        Assert.True(Math.Abs(pts[0].Dx) < 1e-6 && Math.Abs(pts[^1].Dx) < 1e-6);
    }
}

public class BucklingCheckTests
{
    /// <summary>Стойка из квадрата 50×50 мм, сталь 20 (σт = 245, σпц = 0.8σт = 196 МПа), сжатие 50 кН.</summary>
    private static Sopromat.Core.Design.BarBuckling Check(double length, double mu = 1)
    {
        var m = new StructuralModel();
        var mat = m.AddMaterial(Material.Steel());
        var sec = m.AddSection(Section.Rectangle(0, 0.05, 0.05));
        var a = m.AddNode(0, 0); var b = m.AddNode(0, length);
        var bar = m.AddBar(a, b, mat, sec);
        bar.BucklingFactor = mu;
        m.AddSupport(Support.Pinned(a.Id));
        m.AddSupport(new Support { NodeId = b.Id, FixX = true });
        m.AddLoadCase("1").Add(new NodalLoad(b.Id, fy: -50e3));
        var lin = StaticAnalysis.Run(m);
        return Sopromat.Core.Design.BucklingCheck.Run(m, lin, StabilityAnalysis.Run(m, lin)).Single();
    }

    private static readonly double I = 0.05 / Math.Sqrt(12);                    // радиус инерции
    private static readonly double LambdaLim = Math.PI * Math.Sqrt(2e11 / 196e6); // ≈ 100.4

    [Fact]
    public void LongColumn_Euler()
    {
        var r = Check(2);
        Close(2 / I, r.Slenderness, 1e-9);
        Assert.Equal(Sopromat.Core.Design.BucklingRange.Euler, r.Range);
        Close(Math.PI * Math.PI * 2e11 / Math.Pow(2 / I, 2), r.CriticalStress, 1e-9);
        Close(r.CriticalStress * 0.0025 / 50e3, r.Safety, 1e-9);
        Assert.Equal(Sopromat.Core.Design.BucklingStatus.Ok, r.Status);
        Close(1, r.MuFromFrame!.Value, 1e-2);   // шарнирная стойка: расчёт рамы даёт μ ≈ 1
    }

    [Fact]
    public void MediumColumn_Linear()
    {
        var r = Check(1);
        double lambda = 1 / I, l0 = 0.4 * LambdaLim;
        Assert.Equal(Sopromat.Core.Design.BucklingRange.Intermediate, r.Range);
        Close(245e6 - (245e6 - 196e6) * (lambda - l0) / (LambdaLim - l0), r.CriticalStress, 1e-9);
    }

    [Fact]
    public void ShortColumn_YieldStress()
    {
        var r = Check(0.3);
        Assert.Equal(Sopromat.Core.Design.BucklingRange.Short, r.Range);
        Close(245e6, r.CriticalStress, 1e-12);
    }

    [Fact]
    public void Mu_IncreasesSlenderness_AndCanFail()
    {
        var r = Check(3, mu: 2);
        Close(6 / I, r.Slenderness, 1e-9);
        Assert.Equal(Sopromat.Core.Design.BucklingStatus.Insufficient, r.Status);   // запас < 2
    }
}
