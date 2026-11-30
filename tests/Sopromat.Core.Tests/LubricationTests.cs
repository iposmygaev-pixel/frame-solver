using Sopromat.Core.Reducers;
using Xunit;

namespace Sopromat.Core.Tests;

/// <summary>Смазка и тепловой режим редуктора: вязкость, марка масла, ванна, погружение, тепловой баланс червячного.</summary>
public class LubricationTests
{
    [Theory]
    [InlineData(StageKind.Cylindrical, 500, 1.5, 34)] [InlineData(StageKind.Cylindrical, 500, 3, 28)] [InlineData(StageKind.Cylindrical, 500, 8, 22)]
    [InlineData(StageKind.Cylindrical, 800, 1.5, 60)] [InlineData(StageKind.Cylindrical, 800, 4, 50)] [InlineData(StageKind.Cylindrical, 800, 6, 40)]
    [InlineData(StageKind.Bevel, 1100, 1, 70)] [InlineData(StageKind.Bevel, 1100, 3, 60)] [InlineData(StageKind.Bevel, 1100, 9, 50)]
    [InlineData(StageKind.Worm, 180, 1.5, 460)] [InlineData(StageKind.Worm, 180, 4, 320)] [InlineData(StageKind.Worm, 180, 7, 220)]
    public void RequiredViscosity_Table(StageKind kind, double sigmaH, double v, double nu) =>
        Assert.Equal(nu, Lubrication.RequiredViscosity(kind, sigmaH, v));

    /// <summary>Вязкость не убывает с ростом нагрузки и не растёт с ростом скорости.</summary>
    [Fact]
    public void RequiredViscosity_IsMonotone()
    {
        foreach (var k in new[] { StageKind.Cylindrical, StageKind.Worm })
            for (double s = 100; s <= 1200; s += 50)
                for (double v = 0.5; v <= 15; v += 0.5)
                {
                    Assert.True(Lubrication.RequiredViscosity(k, s + 50, v) >= Lubrication.RequiredViscosity(k, s, v));
                    Assert.True(Lubrication.RequiredViscosity(k, s, v + 0.5) <= Lubrication.RequiredViscosity(k, s, v));
                }
    }

    [Theory]
    [InlineData(1)] [InlineData(2)]
    public void CylindricalExamples_OilVolumeImmersion(int stages)
    {
        var r = ReducerAnalysis.Example(stages);
        var res = ReducerAnalysis.Run(r);
        var l = res.Lubrication!;
        Assert.Null(l.Thermal);                                       // тепловой расчёт — только у червячных
        Assert.Equal(stages, l.Stages.Count);
        Assert.Equal(l.Stages.Max(s => s.Viscosity), l.Viscosity);
        Assert.True(l.OilGradeViscosity >= 0.9 * l.Viscosity);
        Assert.Contains(l.Oil, Lubrication.Oils.Select(o => o.name));
        double p = res.Kinematics[0].Power / 1e3;
        Assert.Equal(0.4 * p * stages, l.Volume.min, 9);
        Assert.Equal(0.8 * p * stages, l.Volume.max, 9);
        Assert.Equal(Math.Max(10, 2 * res.Gears[^1].Module), l.Immersion.min, 9);
        Assert.Equal(0.25 * res.Gears[^1].D2, l.Immersion.max, 9);
        // Окружная скорость шестерни: v = π·d1·n1/60.
        Assert.Equal(Math.PI * res.Gears[0].D1 * 1e-3 * res.Kinematics[0].N / 60, l.Stages[0].Speed, 9);
        Assert.True(l.Ok);
        Assert.True(res.AllOk);
    }

    /// <summary>Тепловой баланс червячного: t = t0 + P1(1 − η)/(Kt·A·(1 + ψ)), A = 20·aw^1.7 — ручной пересчёт.</summary>
    [Fact]
    public void Worm_ThermalBalance_ByHand()
    {
        var r = ReducerAnalysis.Example(StageKind.Worm);
        var res = ReducerAnalysis.Run(r);
        var w = res.Gears[0].Worm!;
        var t = res.Lubrication!.Thermal!;
        double p1 = res.Kinematics[0].Power, loss = p1 * (1 - w.Efficiency), a = 20 * Math.Pow(w.Aw / 1000, 1.7);
        Assert.Equal(loss, t.Loss, 6);
        Assert.Equal(a, t.Area, 9);
        Assert.Equal(20 + loss / (14 * a * 1.3), t.Temperature, 6);
        Assert.True(t.TemperatureWithFan < t.Temperature);
        Assert.Equal(StageKind.Worm, res.Lubrication.Stages[0].Kind);
        Assert.Equal(w.Vs, res.Lubrication.Stages[0].Speed, 9);
        Assert.StartsWith("И-Т-Д", res.Lubrication.Oil);           // червячные — масла с присадками, высокой вязкости
        Assert.True(t.Ok, $"t = {t.Temperature:0} °C");
    }

    /// <summary>
    /// Перегрев при неизменной червячной паре (aw = 125 мм): момент ×2 — 108 °C, с вентилятором 93 °C (совет —
    /// вентилятор); ×3 — перегрев и с вентилятором (совет — больше aw или водяное охлаждение).
    /// </summary>
    [Theory]
    [InlineData(2.0, true)] [InlineData(3.0, false)]
    public void Worm_Overheat_IsReportedWithRemedy(double factor, bool fanHelps)
    {
        var r = ReducerAnalysis.Example(StageKind.Worm);
        var g = ReducerAnalysis.Run(r).Gears[0];
        r.T1 *= factor;
        r.Stages[0] = r.Stages[0] with { Module = g.Module, Z1 = g.Z1, Z2 = g.Z2, X2 = g.X2 };
        var res = ReducerAnalysis.Run(r);
        var t = res.Lubrication!.Thermal!;
        Assert.False(t.Ok);
        Assert.Equal(fanHelps, t.FanEnough);
        Assert.False(res.Lubrication.Ok);
        Assert.False(res.AllOk);
        Assert.Contains(res.Lubrication.Notes, n => n.Contains(fanHelps ? "вентилятор на вал" : "водяное"));
    }

    [Fact]
    public void FanCoefficient_GrowsWithSpeed()
    {
        Assert.True(Lubrication.FanKt(1450) > Lubrication.FanKt(960));
        Assert.True(Lubrication.FanKt(960) > Lubrication.FanKt(700));
        Assert.True(Lubrication.FanKt(700) > Lubrication.Kt);
    }

    [Fact]
    public void Oils_AreSortedByViscosity()
    {
        for (int k = 1; k < Lubrication.Oils.Count; k++) Assert.True(Lubrication.Oils[k].nu > Lubrication.Oils[k - 1].nu);
    }
}
