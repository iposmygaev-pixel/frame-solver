using Sopromat.Core.Machine;
using Xunit;

namespace Sopromat.Core.Tests;

/// <summary>Цилиндрическая зубчатая передача (ГОСТ 21354, упрощённо).</summary>
public class GearTests
{
    private static GearInput Typical(double beta = 0) => new()
    {
        T1 = 120, N1 = 960, U = 4, Life = 15000, Beta = beta,
        Pinion = new GearMaterial(GearTreatment.Improvement, 280), Wheel = new GearMaterial(GearTreatment.Improvement, 250),
    };

    [Theory]
    [InlineData(250, 570)] [InlineData(200, 470)]
    public void SigmaHLim_Improvement(double hb, double expected) =>
        Assert.Equal(expected, Gears.SigmaHLim(new GearMaterial(GearTreatment.Improvement, hb)), 9);

    [Fact]
    public void SigmaLimits_HardenedAreHigher()
    {
        var soft = new GearMaterial(GearTreatment.Improvement, 280);
        var hard = new GearMaterial(GearTreatment.Carburizing, 60);
        Assert.True(Gears.SigmaHLim(hard) > Gears.SigmaHLim(soft));
        Assert.True(Gears.SigmaFLim(hard) > Gears.SigmaFLim(soft));
    }

    [Fact]
    public void AllowableContact_DropsWithCycles()
    {
        var m = new GearMaterial(GearTreatment.Improvement, 250);
        Assert.True(Gears.AllowableContact(m, 1e6) > Gears.AllowableContact(m, 1e8));
        Assert.True(Gears.AllowableContact(m, 1e10) >= 0.75 * Gears.SigmaHLim(m) * 0.95 / 1.1 - 1e-9);
    }

    [Theory]
    [InlineData(0.0)] [InlineData(12.0)] [InlineData(20.0)]
    public void Design_PassesItsOwnCheck(double beta)
    {
        var r = Gears.Run(Typical(beta));
        Assert.True(r.Designed);
        Assert.True(r.ContactOk, $"σH = {r.SigmaH:0} > {r.AllowH:0}");
        Assert.True(r.BendingOk);
        Assert.Contains(r.Module, Gears.Modules);
        Assert.True(r.Z1 >= 17 * Math.Pow(Math.Cos(r.Beta * Math.PI / 180), 3) - 1e-9);
    }

    [Fact]
    public void Design_HelicalAwIsStandard()
    {
        var r = Gears.Run(Typical(12));
        Assert.Contains(r.Aw, Gears.CentreDistances);
        Assert.Equal(r.Aw, (r.D1 + r.D2) / 2, 6);
    }

    [Fact]
    public void Geometry_AndForces()
    {
        var r = Gears.Run(Typical() with { Module = 2.5, Z1 = 20, Z2 = 80, Width = 40 });
        Assert.False(r.Designed);
        Assert.Equal(50, r.D1, 9); Assert.Equal(200, r.D2, 9); Assert.Equal(125, r.Aw, 9);
        Assert.Equal(55, r.Da1, 9); Assert.Equal(43.75, r.Df1, 9);
        Assert.Equal(2000 * 120 / 50.0, r.Ft, 9);
        Assert.Equal(r.Ft * Math.Tan(20 * Math.PI / 180), r.Fr, 9);
        Assert.Equal(0, r.Fa, 9);
        Assert.Equal(1.88 - 3.2 * (1 / 20.0 + 1 / 80.0), r.EpsAlpha, 1);   // точная формула близка к приближённой
        Assert.Equal(20, r.AlphaTw, 9);
        Assert.Equal(4, r.U, 9);
    }

    [Fact]
    public void Helical_AxialForce()
    {
        var r = Gears.Run(Typical(15) with { Module = 2.5, Z1 = 20, Z2 = 80, Width = 40 });
        double b = 15 * Math.PI / 180;
        Assert.Equal(r.Ft * Math.Tan(b), r.Fa, 6);
        Assert.Equal(r.Ft * Math.Tan(20 * Math.PI / 180) / Math.Cos(b), r.Fr, 6);
        Assert.True(r.EpsBeta > 0);
    }

    [Fact]
    public void HarderGears_AreSmaller()
    {
        var soft = Gears.Run(Typical());
        var hard = Gears.Run(Typical() with
        {
            Pinion = new GearMaterial(GearTreatment.SurfaceHardening, 50), Wheel = new GearMaterial(GearTreatment.SurfaceHardening, 48),
        });
        Assert.True(hard.Aw < soft.Aw, $"{hard.Aw} ≥ {soft.Aw}");
    }

    [Fact]
    public void MoreTorque_LargerCentreDistance()
    {
        Assert.True(Gears.Run(Typical() with { T1 = 600 }).Aw > Gears.Run(Typical()).Aw);
    }

    [Fact]
    public void Helical_IsMoreCompactThanSpur() =>
        Assert.True(Gears.Run(Typical(15)).Aw <= Gears.Run(Typical(0)).Aw);

    [Fact]
    public void Check_TooSmallGear_Fails()
    {
        var r = Gears.Run(Typical() with { T1 = 600, Module = 1.5, Z1 = 20, Z2 = 80, Width = 15 });
        Assert.False(r.Ok);
        Assert.NotEmpty(r.Notes);
    }

    [Fact]
    public void Stresses_ScaleWithTorque()
    {
        var a = Gears.Run(Typical() with { Module = 2.5, Z1 = 20, Z2 = 80, Width = 40 });
        var b = Gears.Run(Typical() with { T1 = 480, Module = 2.5, Z1 = 20, Z2 = 80, Width = 40 });
        Assert.InRange(b.SigmaF2 / a.SigmaF2, 3.5, 4.0);            // ~ T (динамика KFv слегка уменьшается)
        Assert.InRange(b.SigmaH / a.SigmaH, 1.85, 2.0);             // ~ √T
    }

    [Fact]
    public void PinionBending_UsesItsFormFactor()
    {
        var r = Gears.Run(Typical() with { Module = 2.5, Z1 = 20, Z2 = 80, Width = 40 });
        Assert.True(r.YFS1 > r.YFS2);                              // у шестерни зуб тоньше у основания
        Assert.Equal(r.SigmaF2 * r.YFS1 / r.YFS2, r.SigmaF1, 9);
    }

    [Theory]
    [InlineData(0, 960, 4)] [InlineData(120, 0, 4)] [InlineData(120, 960, 0.5)] [InlineData(120, 960, 15)]
    public void BadInput_IsRejected(double t, double n, double u) =>
        Assert.Throws<ArgumentException>(() => Gears.Run(Typical() with { T1 = t, N1 = n, U = u }));

    [Fact]
    public void BadHardness_IsRejected() =>
        Assert.Throws<ArgumentException>(() => Gears.Run(Typical() with { Pinion = new GearMaterial(GearTreatment.Carburizing, 280) }));

    [Fact]
    public void SameHardness_GivesAdvice()
    {
        var r = Gears.Run(Typical() with { Pinion = new GearMaterial(GearTreatment.Improvement, 250) });
        Assert.Contains(r.Notes, n => n.Contains("20…50 HB"));
    }

    [Theory]
    [InlineData(3.0, false, 8)] [InlineData(8.0, false, 7)] [InlineData(12.0, false, 6)] [InlineData(12.0, true, 7)]
    public void Accuracy_BySpeed(double v, bool helical, int expected) => Assert.Equal(expected, Gears.Accuracy(v, helical));

    [Fact]
    public void ZH_IsIsoValueForStandardGear()
    {
        // σH ∝ ZH: прямозубая без смещения, α = 20° — ZH = √(4/sin 40°) = 2.495.
        var r = Gears.Run(Typical() with { Module = 2.5, Z1 = 20, Z2 = 80, Width = 40 });
        double kh = r.KHv * r.KHbeta * r.KHalpha;
        double zeps = Math.Sqrt((4 - r.EpsAlpha) / 3);
        double zh = r.SigmaH / (190 * zeps * Math.Sqrt(r.Ft * kh * 5 / (40 * r.D1 * 4)));
        Assert.Equal(2.495, zh, 3);
    }

    [Fact]
    public void Inv_RoundTrips()
    {
        foreach (double deg in new[] { 15.0, 20, 22.5, 27 })
            Assert.Equal(deg * Math.PI / 180, Gears.InvInverse(Gears.Inv(deg * Math.PI / 180)), 12);
    }

    [Fact]
    public void Shift_IncreasesCentreDistance()
    {
        // xΣ = 0.5, z 20/80, m 2.5: inv αw = inv 20° + 2·0.5·tg 20°/100 → αw ≈ 21.3°, aw > 125.
        var r = Gears.Run(Typical() with { Module = 2.5, Z1 = 20, Z2 = 80, Width = 40, X1 = 0.3, X2 = 0.2 });
        double alphaW = Gears.InvInverse(Gears.Inv(20 * Math.PI / 180) + 2 * 0.5 * Math.Tan(20 * Math.PI / 180) / 100);
        Assert.Equal(125 * Math.Cos(20 * Math.PI / 180) / Math.Cos(alphaW), r.Aw, 9);
        Assert.True(r.AlphaTw > 21);
        Assert.True(r.Da1 > 55);                                   // вершины — дальше от оси
    }

    [Fact]
    public void PositiveShift_StrengthensPinionTooth()
    {
        var a = Gears.Run(Typical() with { Module = 2.5, Z1 = 20, Z2 = 80, Width = 40 });
        var b = Gears.Run(Typical() with { Module = 2.5, Z1 = 20, Z2 = 80, Width = 40, X1 = 0.5, X2 = -0.5 });
        Assert.True(b.YFS1 < a.YFS1);
        Assert.Equal(a.Aw, b.Aw, 9);                               // равносмещённая — aw прежнее
    }

    [Fact]
    public void SmallPinionWithoutShift_WarnsUndercut()
    {
        var r = Gears.Run(Typical() with { Module = 2.5, Z1 = 13, Z2 = 52, Width = 40 });
        Assert.Contains(r.Notes, n => n.Contains("подрезание"));
        var ok = Gears.Run(Typical() with { Module = 2.5, Z1 = 13, Z2 = 52, Width = 40, X1 = 0.3, X2 = -0.3 });
        Assert.DoesNotContain(ok.Notes, n => n.Contains("подрезание"));
    }

    [Fact]
    public void SpurDesign_UsesShiftForStandardCentreDistance()
    {
        var r = Gears.Run(Typical() with { T1 = 30 });
        Assert.Contains(r.Aw, Gears.CentreDistances);
        Assert.Equal(r.Aw, (r.D1 + r.D2) / 2 * Math.Cos(20 * Math.PI / 180) / Math.Cos(r.AlphaTw * Math.PI / 180), 6);
    }
}
