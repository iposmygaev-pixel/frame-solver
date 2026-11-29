using Sopromat.Core.Model;
using Sopromat.Core.Shafts;
using Xunit;

namespace Sopromat.Core.Tests;

/// <summary>Силы в передачах, посадки по ГОСТ 25347, проектировочный расчёт вала.</summary>
public class ShaftDesignTests
{
    private const double MPa = 1e6, mm = 1e-3;

    [Fact]
    public void DriveForces_ByTextbookFormulas()
    {
        var spur = ShaftGearing.Spur(300, 0.2, 10);
        Assert.Equal(3000, spur.Ft, 9);
        Assert.Equal(3000 * Math.Tan(20 * Math.PI / 180) / Math.Cos(10 * Math.PI / 180), spur.Fr, 9);
        Assert.Equal(3000 * Math.Tan(10 * Math.PI / 180), spur.Fa, 9);
        Assert.Equal(spur.Fa * 0.1, spur.Moment, 9);

        var bevel = ShaftGearing.Bevel(300, 0.2, 30);
        double k = 3000 * Math.Tan(20 * Math.PI / 180);
        Assert.Equal(k * Math.Cos(30 * Math.PI / 180), bevel.Fr, 9);
        Assert.Equal(k * Math.Sin(30 * Math.PI / 180), bevel.Fa, 9);

        // Червяк: T1 = 50 Н·м, d1 = 50 мм, d2 = 250 мм, u = 20, η = 0.8 → Ft1 = 2000, Fa1 = Ft2 = 6400.
        var worm = ShaftGearing.Worm(50, true, 0.05, 0.25, 20, 0.8);
        Assert.Equal(2000, worm.Ft, 9);
        Assert.Equal(6400, worm.Fa, 9);
        Assert.Equal(6400 * Math.Tan(20 * Math.PI / 180), worm.Fr, 9);
        // Колесо: T2 = 800 Н·м → Ft2 = 6400, Fa2 = Ft1 = 2000 — те же силы с другой стороны зацепления.
        var wheel = ShaftGearing.Worm(800, false, 0.05, 0.25, 20, 0.8);
        Assert.Equal(6400, wheel.Ft, 9);
        Assert.Equal(2000, wheel.Fa, 9);

        Assert.Equal(125 * Math.Sqrt(400), ShaftGearing.Coupling(400, lowSpeed: true), 9);
        Assert.Equal(2.5 * 2 * 100 / 0.2, ShaftGearing.Belt(100, 0.2), 9);
        var (fv, fh) = ShaftGearing.Direction(1000, 90);
        Assert.Equal(0, fv, 9);
        Assert.Equal(1000, fh, 9);
    }

    [Fact]
    public void FitTables_MatchGost25347()
    {
        // ⌀62 (50…65): IT7 = 30, IT6 = 19, s: ei = 53 → H7/s6 натяг 23…72 мкм.
        var s6 = FitTables.For(0.062).Single(f => f.Name == "H7/s6");
        Assert.Equal(23e-6, s6.Min, 12);
        Assert.Equal(72e-6, s6.Max, 12);
        // ⌀40 (30…50): IT7 = 25, IT6 = 16, s: ei = 43 → 18…59.
        var s40 = FitTables.For(0.040).Single(f => f.Name == "H7/s6");
        Assert.Equal(18e-6, s40.Min, 12);
        Assert.Equal(59e-6, s40.Max, 12);
        // ⌀25 (24…30): u: ei = 48, IT7 = 21 → H7/u7 27…69.
        var u7 = FitTables.For(0.025).Single(f => f.Name == "H7/u7");
        Assert.Equal(27e-6, u7.Min, 12);
        Assert.Equal(69e-6, u7.Max, 12);
        Assert.Empty(FitTables.For(0.2));
        // Подбор: наименьшая посадка, перекрывающая требуемый натяг и не превышающая допустимый.
        Assert.Equal("H7/s6", FitTables.Select(0.062, 20e-6, 100e-6)!.Name);
        Assert.Null(FitTables.Select(0.062, 20e-6, 60e-6));
    }

    [Fact]
    public void PressFit_SelectsFitInExample()
    {
        var r = ShaftAnalysis.Run(Sopromat.Project.ShaftFile.GearboxShaft());
        var fit = r.Joints.Single(j => j.Kind == JointKind.PressFit);
        Assert.NotNull(fit.Fit);
        Assert.True(fit.Fit!.Min >= fit.MeasuredInterference);
        Assert.True(fit.Fit.Max <= fit.MaxInterference);
    }

    [Fact]
    public void Designer_TorsionDiameter_RoundsToStandardAndSeats()
    {
        // Гладкий вал, только кручение 450 Н·м: d ≥ ∛(16·T/(π·[τ])) = 45.1 мм при [τ] = 25 МПа → 48 по Ra40.
        var s = new Shaft
        {
            Material = new Material(1, "Сталь 45", 2e11, 355 * MPa, 600 * MPa, 7850),
            Steps = { new ShaftStep(0.1, 0.03), new ShaftStep(0.1, 0.03) },
            Bearings = { new ShaftBearing { X = 0.15, Axial = true }, new ShaftBearing { X = 0.195 } },
            Loads = { new ShaftLoad { X = 0.0, T = 450 }, new ShaftLoad { X = 0.1, T = -450 } },
        };
        var p = ShaftDesigner.Propose(s);
        Assert.Equal(Math.Cbrt(16 * 450 / (Math.PI * 25e6)), p.Steps[0].Required, 9);
        // Ступень 2 — посадка подшипника: кратно 5 мм (45.1 → 50); ступени одного исходного диаметра остаются равными.
        Assert.Equal(50 * mm, p.Steps[1].Proposed, 9);
        Assert.Equal(50 * mm, p.Steps[0].Proposed, 9);
        Assert.Equal(48, ShaftDesigner.RoundUp(45.1));
        Assert.Equal(100, ShaftDesigner.RoundUp(97));
    }

    [Fact]
    public void Designer_ExampleAfterApply_PassesAllChecks()
    {
        var s = Sopromat.Project.ShaftFile.GearboxShaft();
        var p = ShaftDesigner.Propose(s, allowTorsion: 30e6);
        ShaftDesigner.Apply(s, p);
        // Шпонки пересчитаны по ГОСТ 23360 для новых диаметров, заплечики сохранены.
        var key = s.Joints.First(j => j.Kind == JointKind.Keyway);
        var (b, _, t1) = ShaftStandards.Key(s.Steps[0].Diameter / mm);
        Assert.Equal(b * mm, key.Width, 12);
        Assert.Equal(t1 * mm, key.Depth, 12);
        for (int i = 0; i + 1 < s.Steps.Count; i++)
            Assert.NotEqual(s.Steps[i].Diameter, s.Steps[i + 1].Diameter);
        Assert.True(ShaftAnalysis.Run(s).AllOk);
    }
}
