using Sopromat.Core.Analysis;
using Sopromat.Core.Model;
using Sopromat.Core.Shafts;
using Xunit;

namespace Sopromat.Core.Tests;

public class ShaftTests
{
    private const double MPa = 1e6;

    /// <summary>
    /// Гладкий вал ⌀40, L = 300 мм на двух опорах; в x = 100 мм сила 3000 Н (верт.) и 4000 Н (гор.) — суммарно 5000 Н,
    /// и подводимый момент 200 Н·м, снимаемый в x = 300 мм. Сталь σт = 355, σв = 600 МПа.
    /// </summary>
    private static Shaft Simple()
    {
        var s = new Shaft
        {
            Material = new Material(1, "Сталь 45", 2e11, 355 * MPa, 600 * MPa, 7850),
            Steps = { new ShaftStep(0.3, 0.04) },
            Bearings = { new ShaftBearing { X = 0, Axial = true }, new ShaftBearing { X = 0.3 } },
            Loads =
            {
                new ShaftLoad { X = 0.1, Fv = -3000, Fh = -4000, T = 200 },
                new ShaftLoad { X = 0.3, T = -200 },
            },
        };
        return s;
    }

    [Fact]
    public void TwoPlanes_ReactionsMomentDeflection_MatchHandCalculation()
    {
        var r = ShaftAnalysis.Run(Simple());
        // R = F·b/L: 5000·0.2/0.3 = 3333 Н слева, 1667 Н справа.
        Assert.Equal(2000, r.Reactions[0].Rv, 6);
        Assert.Equal(4000 * 2.0 / 3, r.Reactions[0].Rh, 6);
        Assert.Equal(5000 * 2.0 / 3, r.Reactions[0].R, 6);
        Assert.Equal(5000 / 3.0, r.Reactions[1].R, 6);
        // M = F·a·b/L = 5000·0.1·0.2/0.3 = 333.3 Н·м под силой.
        var under = r.Stations.Where(s => Math.Abs(s.X - 0.1) < 1e-9).MaxBy(s => s.M);
        Assert.Equal(1000.0 / 3, under.M, 6);
        // f = F·a²·b²/(3EIL)
        double i = Math.PI * Math.Pow(0.04, 4) / 64;
        Assert.Equal(5000 * 0.01 * 0.04 / (3 * 2e11 * i * 0.3), under.W, 9);
        // Кручение: 200 Н·м между нагрузками, 0 слева.
        Assert.Equal(200, r.Stations.First(s => s.X > 0.15 && s.X < 0.25).T, 9);
        Assert.Equal(0, r.Stations.First(s => s.X > 0.01 && s.X < 0.09).T, 9);
    }

    [Fact]
    public void SmoothSection_StaticAndFatigueSafety_MatchHandCalculation()
    {
        var r = ShaftAnalysis.Run(Simple());
        var s = r.Sections.Single(c => c.Kind == ShaftSectionKind.Smooth);
        Assert.Equal(0.1, s.X, 6);
        double w = Math.PI * Math.Pow(0.04, 3) / 32, wp = 2 * w;
        Assert.Equal(1000.0 / 3 / w, s.SigmaBend, 3);
        Assert.Equal(200 / wp, s.Tau, 3);
        double eq = Math.Sqrt(Math.Pow(1000.0 / 3 / w, 2) + 4 * Math.Pow(200 / wp, 2));
        Assert.Equal(eq, s.SigmaEq, 3);
        Assert.Equal(355 * MPa / eq, s.StaticSafety, 6);

        // Выносливость по ГОСТ 25.504 (расчёт вручную): Kd = 0.840, KFσ = 0.916, σ−1 = 258 МПа, τ−1 = 149.6 МПа.
        Assert.InRange(s.Kd, 0.835, 0.845);
        Assert.InRange(s.KFSigma, 0.911, 0.921);
        Assert.InRange(s.SSigma, 3.77, 3.81);
        Assert.InRange(s.STau, 14.2, 14.5);
        Assert.InRange(s.S, 3.65, 3.69);
        Assert.True(r.FatigueOk);
    }

    [Fact]
    public void FilletFactors_MatchPetersonCharts_AndDropWithRadius()
    {
        // D/d = 1.2, r/d = 0.05: по графикам Петерсона ασ ≈ 1.95, ατ ≈ 1.55.
        Assert.InRange(StressConcentration.FilletBending(0.048, 0.04, 0.002), 1.90, 2.00);
        Assert.InRange(StressConcentration.FilletTorsion(0.048, 0.04, 0.002), 1.50, 1.62);
        double sharp = StressConcentration.FilletBending(0.048, 0.04, 0.0002);
        double r1 = StressConcentration.FilletBending(0.048, 0.04, 0.001);
        double r3 = StressConcentration.FilletBending(0.048, 0.04, 0.003);
        Assert.True(sharp > r1 && r1 > r3 && r3 > 1);
        // Эффективный коэффициент меньше теоретического, но не меньше 1.
        double k = StressConcentration.Effective(r1, 0.001, 600 * MPa, false);
        Assert.InRange(k, 1, r1);
    }

    [Fact]
    public void Joints_ReduceFatigueSafety_AndKeywayReducesW()
    {
        var plain = ShaftAnalysis.Run(Simple());
        var s = Simple();
        s.Joints.Add(new ShaftJoint { Kind = JointKind.Keyway, Start = 0.08, Length = 0.04, Width = 0.012, Depth = 0.005 });
        var keyed = ShaftAnalysis.Run(s);
        var key = keyed.Sections.Single(c => c.Kind == ShaftSectionKind.Keyway);
        // W = πd³/32 − b·t1·(d − t1)²/(2d) = 6283 − 919 = 5364 мм³
        Assert.Equal(5364.4e-9, key.W, 10);
        Assert.True(key.S < plain.Sections.Single(c => c.Kind == ShaftSectionKind.Smooth).S / 1.5);

        foreach (var kind in new[] { JointKind.StraightSpline, JointKind.InvoluteSpline, JointKind.PressFit, JointKind.RingGroove })
        {
            var t = Simple();
            t.Joints.Add(new ShaftJoint { Kind = kind, Start = 0.08, Length = 0.04, Width = 0.002, Depth = 0.0015 });
            var c = ShaftAnalysis.Run(t).Sections.Single(x => x.Kind != ShaftSectionKind.Smooth);
            Assert.True(c.KSigmaD > 1.2, kind.ToString());
            Assert.True(c.S < plain.Critical!.S, kind.ToString());
        }
    }

    [Fact]
    public void SteppedShaft_FilletSectionIsChecked()
    {
        var s = Simple();
        s.Steps.Clear();
        s.Steps.Add(new ShaftStep(0.1, 0.04, filletRight: 0.001));
        s.Steps.Add(new ShaftStep(0.2, 0.048));
        var r = ShaftAnalysis.Run(s);
        var f = r.Sections.Single(c => c.Kind == ShaftSectionKind.Fillet);
        Assert.Equal(0.1, f.X, 9);
        Assert.Equal(0.04, f.D, 9);
        Assert.NotNull(f.AlphaSigma);
        Assert.True(f.KSigma > 1.2);
        Assert.DoesNotContain(r.Warnings, w => w.Contains("без галтели"));

        s.Steps[0].FilletRight = 0;
        Assert.Contains(ShaftAnalysis.Run(s).Warnings, w => w.Contains("без галтели"));
    }

    [Fact]
    public void Validation_TorqueBalanceAndBearings()
    {
        var s = Simple();
        s.Loads[1].T = -150;
        var ex = Assert.Throws<ModelValidationException>(() => ShaftAnalysis.Run(s));
        Assert.Contains("не уравновешены", ex.Message);
        s = Simple();
        s.Bearings.RemoveAt(1);
        Assert.Throws<ModelValidationException>(() => ShaftAnalysis.Run(s));
    }

    [Fact]
    public void Validation_RejectsJointsDeeperThanSection_AndWarnsWithoutAxialBearing()
    {
        var s = Simple();
        s.Joints.Add(new ShaftJoint { Kind = JointKind.Keyway, Start = 0.08, Length = 0.04, Width = 0.012, Depth = 0.015 });
        var ex = Assert.Throws<ModelValidationException>(() => ShaftAnalysis.Run(s));
        Assert.Contains("слишком велика", ex.Message);
        s.Joints[0] = s.Joints[0] with { Depth = 0.005, Width = 0.05 };
        Assert.Contains("шире вала", Assert.Throws<ModelValidationException>(() => ShaftAnalysis.Run(s)).Message);

        var t = Simple();
        t.Bearings[0].Axial = false;
        Assert.Contains(ShaftAnalysis.Run(t).Warnings, w => w.Contains("Осевая опора не отмечена"));
    }

    [Fact]
    public void AxialForce_GoesToAxialBearing()
    {
        var s = Simple();
        s.Loads[0].Fa = 1500;
        s.Bearings[0].Axial = false; s.Bearings[1].Axial = true;
        var r = ShaftAnalysis.Run(s);
        Assert.Equal(0, r.Reactions[0].Ra, 9);
        Assert.Equal(-1500, r.Reactions[1].Ra, 6);
    }
}

public class ShaftFileTests
{
    [Fact]
    public void Example_RoundTripsAndPassesChecks()
    {
        var shaft = Sopromat.Project.ShaftFile.GearboxShaft();
        var copy = Sopromat.Project.ShaftFile.Deserialize(Sopromat.Project.ShaftFile.Serialize(shaft));
        Assert.Equal(Sopromat.Project.ShaftFile.Serialize(shaft), Sopromat.Project.ShaftFile.Serialize(copy));
        var r = ShaftAnalysis.Run(copy);
        Assert.Empty(r.Warnings);
        Assert.True(r.StaticOk);
        Assert.True(r.FatigueOk, string.Join("; ", r.Sections.Select(s => $"{s.Name}: S = {s.S:0.00}")));
        Assert.Contains(r.Sections, s => s.Kind == ShaftSectionKind.PressFit);
        Assert.True(r.AllOk, "пример должен проходить все проверки");
        Assert.Equal(3, r.Joints.Count);
        Assert.All(r.Bearings, b => Assert.False(double.IsNaN(b.Lh)));
        Assert.Equal(900, Math.Abs(r.Reactions[1].Ra), 6);
    }

    [Fact]
    public void ExampleFile_IsUpToDate()
    {
        var file = Sopromat.Project.ProjectFile.ResolvePath(Path.Combine("examples", "gearbox" + Sopromat.Project.ShaftFile.Extension));
        Assert.True(File.Exists(file), file);
        static string Norm(string t) => t.Replace("\r\n", "\n").TrimEnd('\n');
        // SOPROMAT_UPDATE_EXAMPLES=1 — перезаписать пример после изменения формата.
        if (Environment.GetEnvironmentVariable("SOPROMAT_UPDATE_EXAMPLES") == "1")
            File.WriteAllText(file, Sopromat.Project.ShaftFile.Serialize(Sopromat.Project.ShaftFile.GearboxShaft()) + "\n");
        Assert.Equal(Norm(Sopromat.Project.ShaftFile.Serialize(Sopromat.Project.ShaftFile.GearboxShaft())), Norm(File.ReadAllText(file)));
    }
}
