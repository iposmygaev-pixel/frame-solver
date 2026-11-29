using Sopromat.Core.Model;
using Sopromat.Core.Shafts;
using Xunit;

namespace Sopromat.Core.Tests;

/// <summary>Каталог подшипников, их жёсткость и податливость опор, шпонки и шлицы (подвижность, износ).</summary>
public class BearingsAndJointsTests
{
    private const double MPa = 1e6;

    private static Shaft Simple(double d = 0.045)
    {
        var s = new Shaft
        {
            Material = new Material(1, "Сталь 45", 2e11, 355 * MPa, 600 * MPa, 7850),
            Steps = { new ShaftStep(0.3, d) },
            Bearings = { new ShaftBearing { X = 0, Axial = true, Designation = "209", Kind = BearingKind.BallRadial, C = 33200, C0 = 18600 },
                         new ShaftBearing { X = 0.3, Designation = "209", Kind = BearingKind.BallRadial, C = 33200, C0 = 18600 } },
            Loads = { new ShaftLoad { X = 0.15, Fv = -6000, T = 300 }, new ShaftLoad { X = 0.29, T = -300 } },
        };
        s.Design.Speed = 500;
        return s;
    }

    // ---------- Каталог ----------

    [Fact]
    public void Catalog_IsConsistent()
    {
        var all = ShaftStandards.Bearings;
        Assert.Equal(all.Count, all.Select(b => b.Designation).Distinct().Count());
        Assert.All(all, b =>
        {
            Assert.True(b.OuterD > b.D && b.B > 0, b.Designation);
            Assert.True(b.C > 0 && b.C0 > 0, b.Designation);
        });
        Assert.All(all.Where(b => b.Kind == BearingKind.SphericalRoller), b => Assert.InRange(b.E, 0.15, 0.45));
    }

    [Theory]
    [InlineData(BearingKind.BallRadial, 4)] [InlineData(BearingKind.CylindricalRoller, 2)] [InlineData(BearingKind.NeedleRoller, 1)]
    [InlineData(BearingKind.SphericalRoller, 1)] [InlineData(BearingKind.TaperedRoller, 1)]
    public void Catalog_HasSeries(BearingKind kind, int minSeries)
    {
        var sizes = ShaftStandards.Bearings.Where(b => b.Kind == kind).ToList();
        Assert.True(sizes.Count >= 9 * minSeries, $"{kind}: {sizes.Count}");
    }

    [Fact]
    public void HeavierSeries_CarryMore()
    {
        double C(string n) => ShaftStandards.Bearings.Single(b => b.Designation == n).C;
        Assert.True(C("109") < C("209") && C("209") < C("309") && C("309") < C("409"));
        Assert.True(C("NU209") > C("209"));      // ролики — больше грузоподъёмность при тех же размерах
    }

    // ---------- Коэффициенты и проверки ----------

    [Theory]
    [InlineData(BearingKind.NeedleRoller)] [InlineData(BearingKind.CylindricalRoller)]
    public void NoAxialBearing_WithAxialForce_Fails(BearingKind kind)
    {
        var s = Simple();
        s.Bearings[0].Kind = kind;
        s.Loads[0].Fa = 500;
        var r = ShaftAnalysis.Run(s);
        Assert.False(r.Bearings[0].AxialOk);
        Assert.Contains("не воспринимает", r.Bearings[0].Note);
    }

    [Fact]
    public void Spherical_SmallAxial_UsesY1()
    {
        var s = Simple();
        foreach (var b in s.Bearings) { b.Kind = BearingKind.SphericalRoller; b.E = 0.3; b.C = 102000; }
        s.Loads[0].Fa = 300;                       // Fa/Fr ≈ 0.1 < e
        var r = ShaftAnalysis.Run(s);
        var a = r.Bearings[0];
        Assert.Equal(1, a.X);
        Assert.Equal(0.675 / 0.3, a.Y, 9);
        Assert.Equal(10.0 / 3, Math.Log(a.L10) / Math.Log(a.C / a.P), 6);   // роликовый — показатель 10/3
    }

    [Fact]
    public void Spherical_AllowsLargeMisalignment()
    {
        Assert.True(ShaftStandards.AllowableSlope(BearingKind.SphericalRoller) > 5 * ShaftStandards.AllowableSlope(BearingKind.BallRadial));
        Assert.True(ShaftStandards.AllowableSlope(BearingKind.NeedleRoller) < ShaftStandards.AllowableSlope(BearingKind.CylindricalRoller));
    }

    // ---------- Жёсткость подшипников ----------

    [Fact]
    public void Stiffness_BallBearing_IsRealistic_AndGrowsWithLoad()
    {
        var b = new ShaftBearing { Designation = "209", Kind = BearingKind.BallRadial };
        double k1 = ShaftStandards.RadialStiffness(b, 1000, 0.045), k8 = ShaftStandards.RadialStiffness(b, 8000, 0.045);
        Assert.InRange(k1 / 1e6, 10, 400);                   // десятки Н/мкм (Пальмгрен, 209 при 1 кН ≈ 22)
        Assert.Equal(Math.Cbrt(8), k8 / k1, 3);              // Герц: δ ~ F^(2/3) → k ~ F^(1/3)
    }

    [Fact]
    public void Stiffness_RollerIsStifferThanBall_AndExplicitWins()
    {
        var ball = new ShaftBearing { Designation = "209", Kind = BearingKind.BallRadial };
        var roller = new ShaftBearing { Designation = "NU209", Kind = BearingKind.CylindricalRoller };
        Assert.True(ShaftStandards.RadialStiffness(roller, 5000, 0.045) > ShaftStandards.RadialStiffness(ball, 5000, 0.045));
        ball.Stiffness = 1.23e8;
        Assert.Equal(1.23e8, ShaftStandards.RadialStiffness(ball, 5000, 0.045));
        // Без каталога — оценка по диаметру вала, тоже конечная и положительная.
        Assert.True(ShaftStandards.RadialStiffness(new ShaftBearing { Kind = BearingKind.TaperedRoller }, 0, 0.05) > 0);
    }

    [Fact]
    public void Compliance_AddsBearingDeflection()
    {
        // Симметричная нагрузка: каждая опора проседает на R/k, середина — дополнительно на ту же величину.
        var rigid = Simple();
        var soft = Simple();
        soft.Design.BearingCompliance = true;
        foreach (var b in soft.Bearings) b.Stiffness = 1e8;    // 100 Н/мкм
        var r0 = ShaftAnalysis.Run(rigid); var r1 = ShaftAnalysis.Run(soft);
        double mid0 = r0.Stations.Where(p => Math.Abs(p.X - 0.15) < 1e-9).Max(p => p.W);
        double mid1 = r1.Stations.Where(p => Math.Abs(p.X - 0.15) < 1e-9).Max(p => p.W);
        Assert.Equal(mid0 + 3000 / 1e8, mid1, 9);
        Assert.Equal(r0.Reactions[0].R, r1.Reactions[0].R, 6);   // статически определимая схема — реакции те же
        Assert.True(r1.Stiffness!.CriticalSpeed < r0.Stiffness!.CriticalSpeed);
    }

    [Fact]
    public void Compliance_WithEstimatedStiffness_Converges()
    {
        var s = Simple();
        s.Design.BearingCompliance = true;
        var r = ShaftAnalysis.Run(s);
        Assert.True(double.IsFinite(r.MaxDeflection.W) && r.MaxDeflection.W > ShaftAnalysis.Run(Simple()).MaxDeflection.W);
    }

    // ---------- Шпонки ----------

    private static Shaft WithKey(int count, double length = 0.05)
    {
        var s = Simple();
        var (b, h, t1) = ShaftStandards.Key(45);
        s.Joints.Add(new ShaftJoint { Kind = JointKind.Keyway, Start = 0.12, Length = length, Width = b * 1e-3, Depth = t1 * 1e-3, KeyHeight = h * 1e-3, Count = count });
        return s;
    }

    [Fact]
    public void TwoKeys_CarryOneAndAHalfTimes()
    {
        var one = ShaftAnalysis.Run(WithKey(1)).Joints.Single();
        var two = ShaftAnalysis.Run(WithKey(2)).Joints.Single();
        Assert.Equal(one.Crush / 1.5, two.Crush, 6);
        Assert.Equal(one.Shear / 1.5, two.Shear, 6);
        Assert.EndsWith("×2", two.Name);
    }

    [Fact]
    public void LongKey_IsFlagged()
    {
        var j = ShaftAnalysis.Run(WithKey(1, 0.09)).Joints.Single();
        Assert.Contains("длиннее 1.5·d", j.Detail);
        Assert.DoesNotContain("длиннее", ShaftAnalysis.Run(WithKey(1, 0.05)).Joints.Single().Detail);
    }

    [Fact]
    public void KeyCrush_MatchesFormula()
    {
        var j = ShaftAnalysis.Run(WithKey(1)).Joints.Single();
        var (b, h, t1) = ShaftStandards.Key(45);
        double lp = 0.05 - b * 1e-3;                         // концевая фреза
        Assert.Equal(2 * j.Torque / (0.045 * lp * (h - t1) * 1e-3), j.Crush, 3);
    }

    // ---------- Шлицы ----------

    private static ShaftJointCheck Spline(SplineMobility mobility, double hrc = 45, double torque = 300)
    {
        var s = Simple();
        s.Loads[0].T = torque; s.Loads[1].T = -torque;
        s.Design.SplineHardness = hrc;
        s.Joints.Add(new ShaftJoint { Kind = JointKind.StraightSpline, Start = 0.2, Length = 0.05, Depth = 0.003, Mobility = mobility });
        return ShaftAnalysis.Run(s).Joints.Single();
    }

    [Theory]
    [InlineData(SplineMobility.Fixed, 1.0)] [InlineData(SplineMobility.SlidingUnloaded, 0.35)] [InlineData(SplineMobility.SlidingLoaded, 0.1)]
    public void Spline_AllowableCrush_DependsOnMobility(SplineMobility m, double factor)
    {
        var j = Spline(m);
        Assert.Equal(130e6 * factor, j.AllowableCrush, 3);
    }

    [Fact]
    public void Spline_Wear_HarderIsBetter_AndLoadedSlidingIsWorse()
    {
        Assert.True(Spline(SplineMobility.Fixed, 58).AllowableWear > Spline(SplineMobility.Fixed, 30).AllowableWear);
        Assert.True(Spline(SplineMobility.SlidingLoaded).AllowableWear < Spline(SplineMobility.Fixed).AllowableWear);
        var j = Spline(SplineMobility.Fixed);
        Assert.True(j.WearPressure > 0 && j.WearPressure < j.Crush);    // без ψ — среднее давление меньше
        Assert.Contains("Износ", j.Detail);
    }

    [Fact]
    public void Spline_FailsOnWear_WhenOverloadedAndSoft()
    {
        var j = Spline(SplineMobility.SlidingLoaded, hrc: 25, torque: 2000);
        Assert.False(j.Ok);
    }

    [Fact]
    public void SplineWearPressure_IsMonotonic()
    {
        double prev = 0;
        for (int hrc = 20; hrc <= 65; hrc += 5)
        {
            double p = ShaftStandards.SplineWearPressure(hrc);
            Assert.True(p > prev);
            prev = p;
        }
    }

    // ---------- ГОСТ 18855: скорректированный ресурс, статика, посадки ----------

    [Theory]
    [InlineData(90, 1.0)] [InlineData(95, 0.64)] [InlineData(97, 0.47)] [InlineData(99, 0.25)] [InlineData(92.5, 0.82)]
    public void A1_ByReliability(double r, double a1) => Assert.Equal(a1, ShaftStandards.A1(r), 6);

    [Fact]
    public void A23_DependsOnKindAndConditions()
    {
        Assert.Equal(1, ShaftStandards.A23(BearingKind.BallRadial, BearingConditions.Basic));
        Assert.True(ShaftStandards.A23(BearingKind.BallRadial, BearingConditions.Normal) > ShaftStandards.A23(BearingKind.TaperedRoller, BearingConditions.Normal));
        Assert.True(ShaftStandards.A23(BearingKind.BallRadial, BearingConditions.Poor) < ShaftStandards.A23(BearingKind.BallRadial, BearingConditions.Good));
    }

    [Fact]
    public void AdjustedLife_IsA1A23TimesBasic_AndDecidesLifeOk()
    {
        var s = Simple();
        s.Design.BearingReliability = 95;
        s.Design.BearingConditions = BearingConditions.Normal;
        var b = ShaftAnalysis.Run(s).Bearings[0];
        Assert.Equal(0.64 * 0.75 * b.Lh, b.LhAdjusted, 6);
        s.Design.RequiredLife = (b.Lh + b.LhAdjusted) / 2;   // базовый проходит, скорректированный — нет
        Assert.False(ShaftAnalysis.Run(s).Bearings[0].LifeOk);
    }

    [Fact]
    public void Static_UsesPeakFactor()
    {
        var s = Simple();
        var b0 = ShaftAnalysis.Run(s).Bearings[0];
        Assert.Equal(18600 / b0.P0, b0.S0, 9);
        Assert.Equal(b0.Fr, b0.P0, 6);                       // без осевой: P0 = Fr
        s.Design.PeakFactor = 2.5;
        var b1 = ShaftAnalysis.Run(s).Bearings[0];
        Assert.Equal(2.5 * b0.P0, b1.P0, 6);
        s.Design.BearingStaticSafety = 10;
        Assert.False(ShaftAnalysis.Run(s).Bearings[0].StaticOk);
        Assert.False(ShaftAnalysis.Run(s).BearingsOk);
    }

    [Fact]
    public void Static_AxialForceIncreasesP0ForBall()
    {
        var s = Simple();
        s.Loads[0].Fa = 4000;
        var b = ShaftAnalysis.Run(s).Bearings[0];
        Assert.Equal(Math.Max(b.Fr, 0.6 * b.Fr + 0.5 * b.Fa), b.P0, 6);
    }

    [Theory]
    [InlineData(1000, 40000, 35, "js6")] [InlineData(1000, 40000, 50, "k6")] [InlineData(4000, 40000, 50, "k6")]
    [InlineData(8000, 40000, 50, "m6")] [InlineData(8000, 40000, 80, "n6")]
    public void RingFits_ByLoadIntensity(double p, double c, double d, string fit) =>
        Assert.Equal(fit, ShaftStandards.RingFits(p, c, d).shaft);

    [Fact]
    public void HeavyLoad_LocalOuterRing_Js7() => Assert.Equal("Js7", ShaftStandards.RingFits(8000, 40000, 50).housing);
}
