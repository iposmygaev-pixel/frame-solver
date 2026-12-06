using Sopromat.Core.Analysis;
using Sopromat.Core.Machine;
using Sopromat.Core.Reducers;
using Sopromat.Core.Shafts;
using Sopromat.Project;
using Xunit;

namespace Sopromat.Core.Tests;

/// <summary>Редукторы с коническими и червячными ступенями, крутильные колебания привода.</summary>
public class ReducerKindsTorsionTests
{
    [Theory]
    [InlineData(StageKind.Bevel)] [InlineData(StageKind.Worm)]
    public void Examples_PassAllChecks(StageKind kind)
    {
        var r = ReducerAnalysis.Example(kind);
        var res = ReducerAnalysis.Run(r);
        Assert.True(res.AllOk, string.Join("; ", res.ShaftErrors.Where(e => e is not null)) + " " + string.Join("; ", res.Torsion?.Resonances ?? Array.Empty<string>()));
        Assert.Equal(kind, res.Gears[0].Kind);
    }

    [Fact]
    public void Bevel_ForcesSwapOnWheel()
    {
        var res = ReducerAnalysis.Run(ReducerAnalysis.Example(StageKind.Bevel));
        var g = res.Gears[0];
        Assert.Equal(g.Pinion.Fr, g.Wheel.Fa, 9);              // радиальная шестерни = осевая колеса
        Assert.Equal(g.Pinion.Fa, g.Wheel.Fr, 9);
        var pinion = res.LoadedShafts[0].Loads.Single(l => l.Note.Contains("шестерня"));
        var wheel = res.LoadedShafts[1].Loads.Single(l => l.Note.Contains("колесо"));
        Assert.Equal(g.Pinion.Fa, Math.Abs(pinion.Fa), 9);
        Assert.Equal(g.Wheel.Fa, Math.Abs(wheel.Fa), 9);
    }

    [Fact]
    public void Bevel_PinionIsCantilevered()
    {
        var r = ReducerAnalysis.Example(StageKind.Bevel);
        var s = r.Shafts[0];
        Assert.True(r.Stages[0].PinionX > s.Bearings.Max(b => b.X));   // шестерня за опорами
        Assert.All(s.Bearings, b => Assert.Equal(BearingKind.TaperedRoller, b.Kind));
    }

    [Fact]
    public void Worm_AxialForceOnWormIsWheelTangential_AndEfficiencyInKinematics()
    {
        var res = ReducerAnalysis.Run(ReducerAnalysis.Example(StageKind.Worm));
        var g = res.Gears[0];
        Assert.Equal(g.Worm!.Ft2, g.Pinion.Fa, 9);
        Assert.Equal(g.Worm.Ft1, g.Wheel.Fa, 9);
        Assert.Equal(g.Worm.Efficiency * 0.99, g.Efficiency, 9);
        Assert.Equal(res.Kinematics[0].T * g.U * g.Efficiency, res.Kinematics[1].T, 9);
        Assert.InRange(res.Efficiency, 0.7, 0.9);
        var worm = res.LoadedShafts[0].Loads.Single(l => l.Note.Contains("червяк"));
        Assert.Equal(0, worm.Mass);                             // червяк — часть вала
    }

    [Fact]
    public void Worm_WrongRatio_IsRejected()
    {
        var r = ReducerAnalysis.Example(StageKind.Worm);
        r.Stages[0].U = 4;
        Assert.Contains("от 8 до 80", Assert.Throws<ModelValidationException>(() => ReducerAnalysis.Run(r)).Message);
    }

    [Fact]
    public void MixedReducer_FileRoundTrip()
    {
        var r = ReducerAnalysis.Example(StageKind.Bevel);
        var back = ReducerFile.Deserialize(ReducerFile.Serialize(r));
        Assert.Equal(StageKind.Bevel, back.Stages[0].Kind);
        Assert.Equal(ReducerAnalysis.Run(r).Gears[0].Aw, ReducerAnalysis.Run(back).Gears[0].Aw, 9);
    }

    // ---------- Крутильные колебания ----------

    [Fact]
    public void Jacobi_TwoMassSystem_MatchesFormula()
    {
        // J1 = 2, J2 = 3, k = 600: ω² = k·(J1 + J2)/(J1·J2) = 500; второй корень 0.
        double j1 = 2, j2 = 3, k = 600;
        var a = new double[,] { { k / j1, -k / Math.Sqrt(j1 * j2) }, { -k / Math.Sqrt(j1 * j2), k / j2 } };
        var w = TorsionAnalysis.Jacobi(a).OrderBy(x => x).ToArray();
        Assert.Equal(0, w[0], 9);
        Assert.Equal(k * (j1 + j2) / (j1 * j2), w[1], 9);
    }

    [Fact]
    public void Jacobi_ThreeMassChain()
    {
        // Три одинаковые массы J и две пружины k: ω² = 0, k/J, 3k/J.
        double j = 1, k = 100;
        var a = new double[,] { { k, -k, 0 }, { -k, 2 * k, -k }, { 0, -k, k } };
        var w = TorsionAnalysis.Jacobi(a).OrderBy(x => x).ToArray();
        Assert.Equal(new[] { 0, k / j, 3 * k / j }, w.Select(x => Math.Round(x, 9)));
    }

    [Fact]
    public void ShaftStiffness_IsGIpOverL()
    {
        var s = new Shaft { Material = new Sopromat.Core.Model.Material(1, "Сталь", 2e11, 3e8, 5e8, 7850), Steps = { new ShaftStep(0.2, 0.04) } };
        double g = 2e11 / 2.6, ip = Math.PI * Math.Pow(0.04, 4) / 32;
        Assert.Equal(g * ip / 0.1, TorsionAnalysis.ShaftStiffness(s, 0.05, 0.15), 6);
        Assert.Equal(7850 * ip * 0.2, TorsionAnalysis.ShaftInertia(s, 0, 0.2), 12);
    }

    [Fact]
    public void Torsion_SofterCoupling_LowersFirstFrequency()
    {
        double F1(double k)
        {
            var r = ReducerAnalysis.Example(1);
            r.InputCouplingStiffness = k;
            return ReducerAnalysis.Run(r).Torsion!.Modes[0].Frequency;
        }
        Assert.True(F1(1e3) < F1(1e4));
    }

    [Fact]
    public void Torsion_TwoMassLimit()
    {
        // Жёсткие валы и выходная муфта, мягкая входная: двигатель против всего остального — f ≈ √(k·(J1 + J2)/(J1·J2))/2π.
        var r = ReducerAnalysis.Example(1);
        r.InputCouplingStiffness = 500; r.OutputCouplingStiffness = 0; r.MotorInertia = 0.05;
        var res = ReducerAnalysis.Run(r);
        var t = res.Torsion!;
        double jRest = t.Masses.Skip(1).Sum(m => m.J), j1 = t.Masses[0].J;
        double f = Math.Sqrt(500 * (j1 + jRest) / (j1 * jRest)) / (2 * Math.PI);
        Assert.InRange(t.Modes[0].Frequency / f, 0.98, 1.0);       // упругость валов чуть снижает частоту
    }

    /// <summary>Жёсткость входной муфты, при которой первая частота (двухмассовая модель) равна f, Гц.</summary>
    private static Reducer TunedTo(Func<Reducer, double> frequency)
    {
        var r = ReducerAnalysis.Example(1);
        r.OutputCouplingStiffness = 0;
        var t0 = ReducerAnalysis.Run(r).Torsion!;
        double jm = t0.Masses[0].J, jr = t0.Masses.Skip(1).Sum(m => m.J);
        double w = 2 * Math.PI * frequency(r);
        r.InputCouplingStiffness = w * w * jm * jr / (jm + jr);
        return r;
    }

    /// <summary>Совпадение с частотой вращения — слабое возбуждение: предупреждение, итог не валит.</summary>
    [Fact]
    public void Torsion_CoincidenceWithShaftRotation_IsWarning()
    {
        var res = ReducerAnalysis.Run(TunedTo(r => r.N1 / 60));
        Assert.True(res.Torsion!.Ok);
        Assert.Empty(res.Torsion.Resonances);
        Assert.Contains(res.Torsion.Warnings, x => x.Contains("вращение вала 1"));
    }

    /// <summary>Совпадение с зубцовой частотой z1·n1/60 — резонанс: проверка не проходит.</summary>
    [Fact]
    public void Torsion_CoincidenceWithMeshFrequency_IsResonance()
    {
        var res = ReducerAnalysis.Run(TunedTo(r => ReducerAnalysis.Run(r).Gears[0].Z1 * r.N1 / 60));
        Assert.False(res.Torsion!.Ok);
        Assert.False(res.AllOk);
        Assert.Contains(res.Torsion.Resonances, x => x.Contains("зубцовая частота ступени 1"));
    }

    [Fact]
    public void Torsion_BadInertia_IsRejected()
    {
        var r = ReducerAnalysis.Example(1);
        r.MotorInertia = 0;
        Assert.Throws<ModelValidationException>(() => ReducerAnalysis.Run(r));
    }

    [Theory]
    [InlineData(StageKind.Cylindrical)]
    [InlineData(StageKind.Bevel)]
    [InlineData(StageKind.Worm)]
    public void HugeTorque_GivesReadableError_NotCrash(StageKind kind)
    {
        var r = ReducerAnalysis.Example(kind);
        r.T1 = 5e6;
        var ex = Record.Exception(() => ReducerAnalysis.Run(r));
        // Либо понятный отказ (ArgumentException), либо результат с непрошедшими проверками — но не InvalidOperationException.
        Assert.True(ex is null or ArgumentException or Sopromat.Core.Analysis.ModelValidationException, ex?.GetType().Name + ": " + ex?.Message);
        if (ex is ArgumentException) Assert.Contains("слишком", ex.Message);
    }

    [Fact]
    public void Worm_FixedDesign_KeepsStandardCentreDistance()
    {
        var r = ReducerAnalysis.Example(StageKind.Worm);
        var designed = ReducerAnalysis.Run(r).Gears[0];
        Assert.Contains(designed.Aw, WormGears.CentreDistances);
        var st = r.Stages[0];
        st.Module = designed.Module; st.Z1 = designed.Z1; st.Z2 = designed.Z2; st.X2 = designed.X2;
        var fixedRes = ReducerAnalysis.Run(r).Gears[0];
        Assert.False(fixedRes.Designed);
        Assert.Equal(designed.Aw, fixedRes.Aw, 6);
        Assert.Equal(designed.Worm!.SigmaH, fixedRes.Worm!.SigmaH, 6);
        st.X2 = 1.5;
        Assert.Throws<ArgumentException>(() => ReducerAnalysis.Run(r));
    }
}
