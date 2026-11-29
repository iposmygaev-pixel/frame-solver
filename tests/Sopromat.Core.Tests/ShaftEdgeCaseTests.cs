using Sopromat.Core.Analysis;
using Sopromat.Core.Model;
using Sopromat.Core.Shafts;
using Xunit;

namespace Sopromat.Core.Tests;

/// <summary>Вал и справочные таблицы: границы интервалов, консоли, равновесие, монотонность коэффициентов, неверный ввод.</summary>
public class ShaftEdgeCaseTests
{
    private const double MPa = 1e6;

    private static Shaft Smooth(double length = 0.3, double d = 0.04) => new()
    {
        Material = new Material(1, "Сталь 45", 2e11, 355 * MPa, 600 * MPa, 7850),
        Steps = { new ShaftStep(length, d) },
        Bearings = { new ShaftBearing { X = 0, Axial = true }, new ShaftBearing { X = length } },
    };

    // ---------- Шпонки ГОСТ 23360: границы интервалов ----------

    [Theory]
    [InlineData(8, 2, 2)] [InlineData(8.1, 3, 3)] [InlineData(22, 6, 6)] [InlineData(30, 8, 7)] [InlineData(30.5, 10, 8)]
    [InlineData(38, 10, 8)] [InlineData(44, 12, 8)] [InlineData(50, 14, 9)] [InlineData(55, 16, 10)] [InlineData(65, 18, 11)]
    [InlineData(70, 20, 12)] [InlineData(100, 28, 16)] [InlineData(140, 36, 20)] [InlineData(200, 45, 25)] [InlineData(480, 100, 50)]
    public void Key_FollowsGost23360(double d, double b, double h)
    {
        var k = ShaftStandards.Key(d);
        Assert.Equal(b, k.b);
        Assert.Equal(h, k.h);
        Assert.True(k.t1 < k.h, "глубина паза меньше высоты шпонки");
    }

    [Fact]
    public void Key_GrowsMonotonically()
    {
        var keys = Enumerable.Range(6, 495).Select(d => ShaftStandards.Key(d)).ToList();
        for (int i = 1; i < keys.Count; i++)
        {
            Assert.True(keys[i].b >= keys[i - 1].b);
            Assert.True(keys[i].t1 >= keys[i - 1].t1);
        }
    }

    // ---------- Посадки ГОСТ 25347 ----------

    [Theory]
    [InlineData(9.9)] [InlineData(180.1)]
    public void Fits_OutsideTable_AreEmpty(double dmm) => Assert.Empty(FitTables.For(dmm * 1e-3));

    [Theory]
    [InlineData(10)] [InlineData(18)] [InlineData(18.01)] [InlineData(30)] [InlineData(50)] [InlineData(80)] [InlineData(120)] [InlineData(180)]
    public void Fits_AreOrderedAndConsistent(double dmm)
    {
        var fits = FitTables.For(dmm * 1e-3);
        Assert.NotEmpty(fits);
        Assert.All(fits, f => Assert.True(f.Min > 0 && f.Max > f.Min, f.Name));
        for (int i = 1; i < fits.Count; i++) Assert.True(fits[i].Min >= fits[i - 1].Min);
    }

    [Fact]
    public void Fit_Select_RespectsBothLimits()
    {
        var fits = FitTables.For(0.05);
        var pick = FitTables.Select(0.05, fits[1].Min, fits[1].Max);
        Assert.Equal(fits[1].Name, pick!.Name);
        Assert.Null(FitTables.Select(0.05, 1e-3, 2e-3));        // натяг 1 мм — не бывает
        Assert.Null(FitTables.Select(0.05, 0, fits[0].Max / 2)); // все слишком тугие
    }

    // ---------- Концентраторы ----------

    [Theory]
    [InlineData(50, 40, 0.5)] [InlineData(50, 40, 1)] [InlineData(50, 40, 2)] [InlineData(50, 40, 4)] [InlineData(60, 40, 1)] [InlineData(42, 40, 1)]
    public void FilletFactors_AreAtLeastOne(double bigD, double d, double r)
    {
        double kb = StressConcentration.FilletBending(bigD * 1e-3, d * 1e-3, r * 1e-3);
        double kt = StressConcentration.FilletTorsion(bigD * 1e-3, d * 1e-3, r * 1e-3);
        Assert.InRange(kb, 1, 5);
        Assert.InRange(kt, 1, 5);
        Assert.True(kt <= kb + 1e-9, "при кручении концентрация не выше, чем при изгибе");
    }

    [Fact]
    public void FilletFactor_DecreasesWithRadius()
    {
        double prev = double.MaxValue;
        foreach (double r in new[] { 0.2, 0.5, 1, 2, 3, 5 })
        {
            double k = StressConcentration.FilletBending(0.05, 0.04, r * 1e-3);
            Assert.True(k < prev, $"r = {r} мм");
            prev = k;
        }
    }

    [Theory]
    [InlineData(0.0001, 500)] [InlineData(0.001, 600)] [InlineData(0.005, 1000)] [InlineData(0.02, 1200)]
    public void Sensitivity_IsBetweenZeroAndOne(double r, double sigmaB)
    {
        foreach (bool torsion in new[] { false, true })
            Assert.InRange(StressConcentration.Sensitivity(r, sigmaB * MPa, torsion), 0, 1);
    }

    [Fact]
    public void SizeFactor_DecreasesWithDiameter()
    {
        double prev = 1.01;
        foreach (double d in new[] { 0.01, 0.02, 0.04, 0.08, 0.15, 0.3 })
        {
            double k = StressConcentration.SizeFactor(d, 600 * MPa);
            Assert.InRange(k, 0.4, 1.0);
            Assert.True(k <= prev, $"d = {d}");
            prev = k;
        }
    }

    // ---------- Силы в передачах ----------

    [Theory]
    [InlineData(200, 0.2, 0)] [InlineData(200, 0.2, 12)] [InlineData(1000, 0.35, 8.5)]
    public void SpurGear_Forces(double t, double d, double beta)
    {
        var f = ShaftGearing.Spur(t, d, beta);
        double ft = 2 * t / d, b = beta * Math.PI / 180;
        Assert.Equal(ft, f.Ft, 9);
        Assert.Equal(ft * Math.Tan(20 * Math.PI / 180) / Math.Cos(b), f.Fr, 9);
        Assert.Equal(ft * Math.Tan(b), f.Fa, 9);
    }

    [Fact]
    public void Direction_IsUnitCircle()
    {
        foreach (double th in new[] { 0.0, 30, 90, 180, 270 })
        {
            var (fv, fh) = ShaftGearing.Direction(100, th);
            Assert.Equal(100, Math.Sqrt(fv * fv + fh * fh), 9);
        }
        Assert.Equal(-100, ShaftGearing.Direction(100, 0).fv, 9);    // 0° — вниз
    }

    // ---------- Расчёт вала ----------

    [Theory]
    [InlineData(0.05)] [InlineData(0.15)] [InlineData(0.25)]
    public void Shaft_ReactionsBalanceLoads(double x)
    {
        var s = Smooth();
        s.Loads.Add(new ShaftLoad { X = x, Fv = -2000, Fh = 1500, T = 100 });
        s.Loads.Add(new ShaftLoad { X = 0.29, T = -100 });
        var r = ShaftAnalysis.Run(s);
        Assert.Equal(2000, r.Reactions.Sum(q => q.Rv), 6);
        Assert.Equal(-1500, r.Reactions.Sum(q => q.Rh), 6);
        Assert.Equal(2000 * x, r.Reactions[1].Rv * 0.3, 6);   // моменты относительно левой опоры
    }

    [Theory]
    [InlineData(0.05)] [InlineData(0.1)]
    public void Shaft_OverhangLoad_ReversesFarReaction(double c)
    {
        // Консольная сила за правой опорой (полумуфта): R2 = F(L + c)/L, R1 = −F·c/L.
        var s = Smooth(0.3 + c);
        s.Bearings[1].X = 0.3;
        s.Loads.Add(new ShaftLoad { X = 0.3 + c, Fv = -1000 });
        var r = ShaftAnalysis.Run(s);
        Assert.Equal(1000 * (0.3 + c) / 0.3, r.Reactions[1].Rv, 6);
        Assert.Equal(-1000 * c / 0.3, r.Reactions[0].Rv, 6);
    }

    [Fact]
    public void Shaft_UnbalancedTorque_IsRejected()
    {
        var s = Smooth();
        s.Loads.Add(new ShaftLoad { X = 0.1, T = 100 });
        var ex = Assert.Throws<ModelValidationException>(() => ShaftAnalysis.Run(s));
        Assert.Contains("не уравновешены", ex.Message);
    }

    [Fact]
    public void Shaft_LoadOutsideShaft_IsRejected()
    {
        var s = Smooth();
        s.Loads.Add(new ShaftLoad { X = 0.5, Fv = -10 });
        Assert.Contains("вне вала", Assert.Throws<ModelValidationException>(() => ShaftAnalysis.Run(s)).Message);
    }

    [Fact]
    public void Shaft_BearingOutsideShaft_IsRejected()
    {
        var s = Smooth();
        s.Bearings[1].X = 0.31;
        s.Loads.Add(new ShaftLoad { X = 0.1, Fv = -10 });
        Assert.Contains("вне вала", Assert.Throws<ModelValidationException>(() => ShaftAnalysis.Run(s)).Message);
    }

    [Theory]
    [InlineData(0.0, 0.04)] [InlineData(0.1, 0.0)] [InlineData(-0.1, 0.04)]
    public void Shaft_BadStep_IsRejected(double length, double d)
    {
        var s = Smooth();
        s.Steps.Add(new ShaftStep(length, d));
        s.Loads.Add(new ShaftLoad { X = 0.1, Fv = -10 });
        Assert.Contains("положительными", Assert.Throws<ModelValidationException>(() => ShaftAnalysis.Run(s)).Message);
    }

    [Fact]
    public void Shaft_BoreLargerThanDiameter_IsRejected()
    {
        var s = Smooth();
        s.Steps[0].Bore = 0.05;
        s.Loads.Add(new ShaftLoad { X = 0.1, Fv = -10 });
        Assert.Contains("отверстие", Assert.Throws<ModelValidationException>(() => ShaftAnalysis.Run(s)).Message);
    }

    [Fact]
    public void Shaft_KeywayDeeperThanShaft_IsRejected()
    {
        var s = Smooth();
        s.Joints.Add(new ShaftJoint { Kind = JointKind.Keyway, Start = 0.1, Length = 0.04, Width = 0.012, Depth = 0.03, KeyHeight = 0.035 });
        s.Loads.Add(new ShaftLoad { X = 0.1, Fv = -10 });
        Assert.Contains("слишком велика", Assert.Throws<ModelValidationException>(() => ShaftAnalysis.Run(s)).Message);
    }

    [Fact]
    public void Shaft_HollowIsWeakerThanSolid()
    {
        var solid = Smooth(); var hollow = Smooth();
        hollow.Steps[0].Bore = 0.025;
        foreach (var s in new[] { solid, hollow }) s.Loads.Add(new ShaftLoad { X = 0.15, Fv = -3000 });
        var a = ShaftAnalysis.Run(solid); var b = ShaftAnalysis.Run(hollow);
        Assert.True(b.MaxDeflection.W > a.MaxDeflection.W);
        Assert.True(b.Sections.Max(x => x.SigmaBend) > a.Sections.Max(x => x.SigmaBend));
    }

    [Fact]
    public void Shaft_Deflection_ScalesWithDiameterToFourth()
    {
        var a = Smooth(0.3, 0.04); var b = Smooth(0.3, 0.08);
        foreach (var s in new[] { a, b }) s.Loads.Add(new ShaftLoad { X = 0.15, Fv = -3000 });
        double ratio = ShaftAnalysis.Run(a).MaxDeflection.W / ShaftAnalysis.Run(b).MaxDeflection.W;
        Assert.Equal(16, ratio, 6);
    }
}
