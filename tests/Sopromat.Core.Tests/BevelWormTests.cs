using Sopromat.Core.Machine;
using Xunit;

namespace Sopromat.Core.Tests;

/// <summary>Коническая прямозубая и червячная передачи.</summary>
public class BevelWormTests
{
    // ---------- Коническая ----------

    private static BevelInput Bevel(double t = 50) => new() { T1 = t, N1 = 960, U = 3.15, Life = 15000 };

    [Fact]
    public void Bevel_Geometry_AndForces()
    {
        var r = BevelGears.Run(Bevel() with { Module = 4, Z1 = 20, Z2 = 63 });
        Assert.Equal(Math.Atan(63 / 20.0) * 180 / Math.PI, r.Delta2, 9);
        Assert.Equal(90, r.Delta1 + r.Delta2, 9);
        Assert.Equal(0.5 * 4 * Math.Sqrt(20 * 20 + 63 * 63), r.Re, 9);
        Assert.Equal(2000 * 50 / r.Dm1, r.Ft, 9);
        double d1 = r.Delta1 * Math.PI / 180, t20 = Math.Tan(20 * Math.PI / 180);
        Assert.Equal(r.Ft * t20 * Math.Cos(d1), r.Fr1, 9);
        Assert.Equal(r.Ft * t20 * Math.Sin(d1), r.Fa1, 9);
        Assert.True(r.Fr1 > r.Fa1);                         // у шестерни δ1 < 45°
    }

    [Fact]
    public void Bevel_Design_PassesCheck_AndMatchesTextbookSize()
    {
        var r = BevelGears.Run(Bevel());
        Assert.True(r.Designed && r.Ok);
        Assert.Contains(r.De2, BevelGears.De2Series);
        // Проектная формула (Чернавский): de2 ≈ 165·∛(u·T2·KHβ/(ϑH·[σH]²)) — тот же порядок.
        double t2 = 50 * 3.15 * 1000;
        double de2 = 165 * Math.Cbrt(3.15 * t2 * 1.2 / (0.85 * r.AllowH * r.AllowH));
        Assert.InRange(r.De2 / de2, 0.8, 1.3);
    }

    [Fact]
    public void Bevel_MoreTorque_Larger() =>
        Assert.True(BevelGears.Run(Bevel(200)).De2 > BevelGears.Run(Bevel(50)).De2);

    [Fact]
    public void Bevel_Hardened_Smaller()
    {
        var hard = BevelGears.Run(Bevel() with
        {
            Pinion = new GearMaterial(GearTreatment.Carburizing, 60), Wheel = new GearMaterial(GearTreatment.Carburizing, 58),
        });
        Assert.True(hard.De2 < BevelGears.Run(Bevel()).De2);
    }

    [Theory]
    [InlineData(0.5)] [InlineData(8.0)]
    public void Bevel_BadRatio_IsRejected(double u) =>
        Assert.Throws<ArgumentException>(() => BevelGears.Run(Bevel() with { U = u }));

    [Fact]
    public void Bevel_SmallPinion_Warns() =>
        Assert.Contains(BevelGears.Run(Bevel() with { Module = 4, Z1 = 12, Z2 = 38 }).Notes, n => n.Contains("подрезание"));

    // ---------- Червячная ----------

    private static WormInput Worm(double t = 20, double u = 20) => new() { T1 = t, N1 = 1450, U = u, Life = 15000 };

    [Theory]
    [InlineData(10, 4)] [InlineData(20, 2)] [InlineData(40, 1)]
    public void Worm_StartsByRatio(double u, int z1) => Assert.Equal(z1, WormGears.Starts(u));

    [Fact]
    public void Worm_Geometry_AndForces()
    {
        var r = WormGears.Run(Worm() with { Module = 5, Z1 = 2, Z2 = 40 });
        Assert.Equal(50, r.D1, 9); Assert.Equal(200, r.D2, 9); Assert.Equal(125, r.Aw, 9);
        Assert.Equal(Math.Atan(0.2) * 180 / Math.PI, r.Gamma, 9);
        Assert.Equal(2000 * r.T2 / r.D2, r.Ft2, 9);
        Assert.Equal(2000 * 20 / 50.0, r.Ft1, 9);
        Assert.Equal(r.Ft2 * Math.Tan(20 * Math.PI / 180), r.Fr, 9);
        Assert.Equal(20 * 20 * r.Efficiency, r.T2, 9);
    }

    [Fact]
    public void Worm_EfficiencyGrowsWithStarts()
    {
        var one = WormGears.Run(Worm(u: 40) with { Module = 5, Z1 = 1, Z2 = 40 });
        var four = WormGears.Run(Worm(u: 10) with { Module = 5, Z1 = 4, Z2 = 40 });
        Assert.True(four.Efficiency > one.Efficiency);
        Assert.InRange(one.Efficiency, 0.6, 0.85);
        Assert.InRange(four.Efficiency, 0.8, 0.95);
    }

    [Fact]
    public void Worm_FrictionDropsWithSlidingSpeed() =>
        Assert.True(WormGears.FrictionAngle(0.5) > WormGears.FrictionAngle(5));

    [Fact]
    public void Worm_Design_PassesCheck()
    {
        foreach (var (t, u) in new[] { (20.0, 20.0), (15, 10), (60, 31.5) })
        {
            var r = WormGears.Run(Worm(t, u));
            Assert.True(r.Ok, $"T1 = {t}, u = {u}: σH {r.SigmaH:0}/{r.AllowH:0}");
            Assert.Contains(r.Aw, WormGears.CentreDistances);
            Assert.Contains(r.Module, WormGears.Modules);
            Assert.InRange(r.X, -1, 1);
        }
    }

    [Fact]
    public void Worm_AluminiumBronze_WarnsAtHighSlidingSpeed()
    {
        var r = WormGears.Run(Worm() with { Material = WormWheelMaterial.AluminiumBronze, Module = 5, Z1 = 2, Z2 = 40, N1 = 3000 });
        Assert.Contains(r.Notes, n => n.Contains("заедания"));
    }

    [Fact]
    public void Worm_AllowableContact_TinBronzeDropsWithSpeed()
    {
        Assert.True(WormGears.AllowableContact(WormWheelMaterial.TinBronze, 2, 1e7) > WormGears.AllowableContact(WormWheelMaterial.TinBronze, 10, 1e7));
        Assert.Equal(300 - 25 * 4.0, WormGears.AllowableContact(WormWheelMaterial.AluminiumBronze, 4, 1e7), 9);
    }

    [Theory]
    [InlineData(5.0, 10.0)] [InlineData(20.0, 9.0)]
    public void Worm_BadInput_IsRejected(double u, double q) =>
        Assert.Throws<ArgumentException>(() => WormGears.Run(Worm() with { U = u, Q = q }));

    [Fact]
    public void Worm_FormFactor_Decreases() => Assert.True(WormGears.FormFactor(28) > WormGears.FormFactor(80));
}
