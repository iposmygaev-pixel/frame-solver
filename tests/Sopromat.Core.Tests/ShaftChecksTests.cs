using Sopromat.Core.Model;
using Sopromat.Core.Shafts;
using Xunit;

namespace Sopromat.Core.Tests;

/// <summary>Соединения, подшипники, жёсткость и колебания вала — сравнение с расчётом вручную.</summary>
public class ShaftChecksTests
{
    private const double MPa = 1e6, mm = 1e-3;

    /// <summary>Гладкий вал ⌀40 × 300 на опорах в торцах; в x = 100 мм — колесо: сила 3000 Н, момент 200 Н·м снимается в x = 300.</summary>
    private static Shaft Shaft()
    {
        return new Shaft
        {
            Material = new Material(1, "Сталь 45", 2e11, 355 * MPa, 600 * MPa, 7850),
            Steps = { new ShaftStep(0.3, 0.04) },
            Bearings =
            {
                new ShaftBearing { X = 0, Axial = true, C = 33200, C0 = 18600, Designation = "209" },
                new ShaftBearing { X = 0.3, C = 33200, C0 = 18600 },
            },
            Loads =
            {
                new ShaftLoad { X = 0.1, Fv = -3000, T = 200 },
                new ShaftLoad { X = 0.3, T = -200 },
            },
            Design = new ShaftDesign { Speed = 200 },
        };
    }

    [Fact]
    public void Keyway_CrushAndShear()
    {
        var s = Shaft();
        s.Joints.Add(new ShaftJoint { Kind = JointKind.Keyway, Start = 0.075, Length = 0.05, Width = 0.012, Depth = 0.005 });
        var j = ShaftAnalysis.Run(s).Joints.Single();
        // h = 8 мм по ГОСТ для ⌀40; lp = l − b = 38 мм; σсм = 2·200/(0.04·0.038·0.003) = 87.7 МПа; τ = 2·200/(0.04·0.012·0.038) = 21.9 МПа.
        Assert.Equal(200, j.Torque, 9);
        Assert.Equal(0.038, j.WorkingLength, 12);
        Assert.Equal(2 * 200 / (0.04 * 0.038 * 0.003), j.Crush, 3);
        Assert.Equal(2 * 200 / (0.04 * 0.012 * 0.038), j.Shear, 3);
        Assert.True(j.Ok);
    }

    [Fact]
    public void PressFit_PressureAndInterference_ByLame()
    {
        var s = Shaft();
        s.Joints.Add(new ShaftJoint { Kind = JointKind.PressFit, Start = 0.075, Length = 0.05 });
        var j = ShaftAnalysis.Run(s).Joints.Single();
        double p = 2.0 * (2 * 200 / 0.04) / (Math.PI * 0.04 * 0.05 * 0.08);          // 39.8 МПа
        Assert.Equal(p, j.Pressure, 3);
        double c1 = 1 - 0.3, k = Math.Pow(0.04 / 0.064, 2), c2 = (1 + k) / (1 - k) + 0.3;
        Assert.Equal(p * 0.04 * (c1 + c2) / 2e11, j.Interference, 12);               // ≈ 26 мкм
        Assert.InRange(j.Interference * 1e6, 25, 27);
        Assert.True(j.MeasuredInterference > j.Interference);
        // С поправкой на смятие неровностей нужно ≥ 44 мкм, а у H7/u7 для ⌀40 наименьший натяг 35 мкм — посадки из ряда нет.
        Assert.Null(j.Fit);
        Assert.False(j.Ok);
        Assert.Contains("Нет посадки", j.Detail);

        s.Loads[0].T = 100; s.Loads[1].T = -100;
        var light = ShaftAnalysis.Run(s).Joints.Single();
        Assert.Equal("H7/u7", light.Fit!.Name);
        Assert.True(light.Ok);
    }

    [Fact]
    public void Splines_Crush()
    {
        var s = Shaft();
        s.Joints.Add(new ShaftJoint { Kind = JointKind.StraightSpline, Start = 0.075, Length = 0.05, Depth = 0.003 });
        var j = ShaftAnalysis.Run(s).Joints.Single();
        double h = 0.003 - 0.0006, dm = (0.04 + 0.034) / 2;
        Assert.Equal(2 * 200 / (0.75 * 8 * h * 0.05 * dm), j.Crush, 3);              // z = 8 для ⌀40
    }

    [Fact]
    public void BearingLife_RadialAndWithAxialForce()
    {
        var r = ShaftAnalysis.Run(Shaft());
        var a = r.Bearings[0];
        Assert.Equal(2000, a.Fr, 6);                                                 // 3000·200/300
        Assert.Equal(2000 * 1.3, a.P, 6);
        double l10 = Math.Pow(33200 / 2600.0, 3);
        Assert.Equal(l10, a.L10, 6);
        Assert.Equal(l10 * 1e6 / (60 * 200), a.Lh, 3);
        Assert.True(a.LifeOk && a.SlopeOk);

        var s = Shaft();
        s.Loads[0].Fa = 900;
        var b = ShaftAnalysis.Run(s).Bearings[0];
        // Fa/C0 = 0.0484 → e = 0.249, Y = 1.786; Fa/Fr = 0.45 > e → X = 0.56.
        Assert.Equal(0.56, b.X, 9);
        Assert.InRange(b.Y, 1.78, 1.79);
        Assert.Equal((0.56 * 2000 + b.Y * 900) * 1.3, b.P, 6);
    }

    [Fact]
    public void Twist_AngleAndRate()
    {
        var r = ShaftAnalysis.Run(Shaft());
        double g = 2e11 / 2.6, ip = Math.PI * Math.Pow(0.04, 4) / 32;
        Assert.Equal(200 * 0.2 / (g * ip), r.Stiffness!.TotalTwist, 9);
        Assert.Equal(200 / (g * ip), r.Stiffness.TwistRate, 9);
        Assert.True(r.Stiffness.TwistOk);                                             // 0.59 °/м < 1 °/м
    }

    [Fact]
    public void CriticalSpeed_SmoothShaft_MatchesExactSolution()
    {
        var s = new Shaft
        {
            Material = new Material(1, "Сталь", 2e11, 355 * MPa, 600 * MPa, 7850),
            Steps = { new ShaftStep(0.5, 0.04) },
            Bearings = { new ShaftBearing { X = 0, Axial = true }, new ShaftBearing { X = 0.5 } },
            Design = new ShaftDesign { Speed = 3000 },
        };
        var r = ShaftAnalysis.Run(s);
        double ei = 2e11 * Math.PI * Math.Pow(0.04, 4) / 64, rhoA = 7850 * Math.PI * 0.04 * 0.04 / 4;
        double exact = Math.PI * Math.PI * Math.Sqrt(ei / (rhoA * Math.Pow(0.5, 4))) * 60 / (2 * Math.PI);   // ≈ 19 000 об/мин
        Assert.InRange(r.Stiffness!.CriticalSpeed!.Value / exact, 0.995, 1.01);
        Assert.True(r.Stiffness.CriticalOk);

        // Тяжёлое колесо посередине снижает критическую частоту.
        s.Loads.Add(new ShaftLoad { X = 0.25, Mass = 30 });
        Assert.True(ShaftAnalysis.Run(s).Stiffness!.CriticalSpeed < exact * 0.5);
    }

    [Fact]
    public void Deflection_InSpanAndUnderGear()
    {
        var s = Shaft();
        s.Loads[0].Module = 2.5 * mm;
        var st = ShaftAnalysis.Run(s).Stiffness!;
        var span = st.Deflections.Single(d => d.Name.StartsWith("Пролёт"));
        Assert.Equal(0.0002 * 0.3, span.Allowable, 12);
        var gear = st.Deflections.Single(d => d.Name.StartsWith("Под колесом"));
        Assert.Equal(0.025 * mm, gear.Allowable, 12);
        double i = Math.PI * Math.Pow(0.04, 4) / 64;
        Assert.Equal(3000 * 0.01 * 0.04 / (3 * 2e11 * i * 0.3), gear.F, 9);
    }
}

public class ShaftRegressionTests
{
    [Fact]
    public void MaterialWithoutDensity_DoesNotBreakAnalysis()
    {
        var s = Sopromat.Project.ShaftFile.GearboxShaft();
        s.Material.Density = 0;
        foreach (var l in s.Loads) l.Mass = 0;
        var r = ShaftAnalysis.Run(s);
        Assert.Null(r.Stiffness!.CriticalSpeed);
        s.Loads[1].Mass = 12;                                     // только масса колеса — частота считается
        Assert.NotNull(ShaftAnalysis.Run(s).Stiffness!.CriticalSpeed);
    }

    [Fact]
    public void CylindricalRollerUnderAxialForce_FailsCheck()
    {
        var s = Sopromat.Project.ShaftFile.GearboxShaft();
        s.Bearings[1].Kind = BearingKind.CylindricalRoller;      // осевая опора B
        var r = ShaftAnalysis.Run(s);
        Assert.False(r.Bearings[1].AxialOk);
        Assert.False(r.BearingsOk);
    }

    [Fact]
    public void ShaftClone_PreservesEverything()
    {
        var s = Sopromat.Project.ShaftFile.GearboxShaft();
        s.Design = s.Design with { Hardening = 1.4, SigmaMinus1 = 300e6, FitFriction = 0.12 };
        s.Joints[0] = s.Joints[0] with { KeyHeight = 0.009, Teeth = 0 };
        Assert.Equal(Sopromat.Project.ShaftFile.Serialize(s), Sopromat.Project.ShaftFile.Serialize(s.Clone()));
    }

    [Fact]
    public void HubSmallerThanShaft_IsInputError()
    {
        var s = Sopromat.Project.ShaftFile.GearboxShaft();
        s.Joints[2] = s.Joints[2] with { HubDiameter = 0.05 };
        Assert.Throws<Sopromat.Core.Analysis.ModelValidationException>(() => ShaftAnalysis.Run(s));
    }
}

public class AngularBearingsAndModesTests
{
    private const double MPa = 1e6;

    /// <summary>Вал ⌀40 × 300, опоры A (x = 0) и B (x = 300) — конические 7208; сила 6000 Н в x = 100 мм → Fr = 4000 и 2000 Н; Fa = 1000 Н вдоль +x.</summary>
    private static Shaft Pair(BearingArrangement arrangement)
    {
        var b = ShaftStandards.Bearings.Single(x => x.Designation == "7208");
        ShaftBearing Make(double x) => new() { X = x, Kind = b.Kind, C = b.C, C0 = b.C0, E = b.E, Y = b.Y, Designation = "7208" };
        var s = new Shaft
        {
            Material = new Material(1, "Сталь 45", 2e11, 355 * MPa, 600 * MPa, 7850),
            Steps = { new ShaftStep(0.3, 0.04) },
            Bearings = { Make(0), Make(0.3) },
            Loads = { new ShaftLoad { X = 0.1, Fv = -6000, Fa = 1000 } },
            Design = new ShaftDesign { Speed = 300, Arrangement = arrangement },
        };
        s.Bearings[0].Axial = true;
        return s;
    }

    [Fact]
    public void TaperedPair_FaceToFace_AxialLoadsByInducedForces()
    {
        var r = ShaftAnalysis.Run(Pair(BearingArrangement.FaceToFace));
        double s1 = 0.83 * 0.38 * 4000, s2 = 0.83 * 0.38 * 2000;
        var a = r.Bearings[0]; var b = r.Bearings[1];
        Assert.Equal(4000, a.Fr, 6);
        Assert.Equal(s1, a.Induced, 6);
        // «Враспор»: Fa (+x) воспринимает правая опора B: A_B = S_A + Fa, A_A = S_A.
        Assert.Equal(s1, a.Fa, 6);
        Assert.Equal(s1 + 1000, b.Fa, 6);
        // B: Fa/Fr = 1.13 > e → X = 0.4, Y = 1.56; P = (0.4·2000 + 1.56·(S1 + 1000))·1.3.
        Assert.Equal(0.4, b.X, 9);
        Assert.Equal((0.4 * 2000 + 1.56 * (s1 + 1000)) * 1.3, b.P, 6);
        // A: Fa/Fr = 0.315 < e → X = 1, Y = 0.
        Assert.Equal(1, a.X, 9);
        Assert.Equal(4000 * 1.3, a.P, 6);
        Assert.Equal(Math.Pow(58300 / a.P, 10.0 / 3) * 1e6 / (60 * 300), a.Lh, 3);
        _ = s2;
    }

    [Fact]
    public void TaperedPair_BackToBack_LeftBearingTakesExternalForce()
    {
        var r = ShaftAnalysis.Run(Pair(BearingArrangement.BackToBack));
        double s1 = 0.83 * 0.38 * 4000, s2 = 0.83 * 0.38 * 2000;
        // «Врастяжку»: +x воспринимает левая A; S_B + Fa = 1631 ≥ S_A = 1262 → A_A = S_B + Fa, A_B = S_B.
        Assert.Equal(s2 + 1000, r.Bearings[0].Fa, 6);
        Assert.Equal(s2, r.Bearings[1].Fa, 6);
        _ = s1;
    }

    [Fact]
    public void LoadModes_ScaleToMaxLongTerm_AndReduceBearingLoad()
    {
        var s = Pair(BearingArrangement.FaceToFace);
        var nominal = ShaftAnalysis.Run(s);
        s.Design.Modes.Add(new LoadMode(0.3, 1.2));
        s.Design.Modes.Add(new LoadMode(0.7, 1.0));
        var r = ShaftAnalysis.Run(s);
        Assert.Equal(1.2, r.LoadFactor, 12);
        // Эпюры и сечения — при наибольшем длительном режиме (×1.2).
        Assert.Equal(1.2 * nominal.Sections[0].M, r.Sections[0].M, 6);
        // Подшипник: P = P(×1.2)·Kэ, Kэ = ((0.3·1.2^p + 0.7)^(1/p))/1.2, p = 10/3.
        double p = 10.0 / 3, ke = Math.Pow(0.3 * Math.Pow(1.2, p) + 0.7, 1 / p) / 1.2;
        Assert.Equal(ke, ShaftAnalysis.EquivalenceFactor(s.Design, p), 12);
        Assert.Equal(nominal.Bearings[0].P * 1.2 * ke, r.Bearings[0].P, 6);
    }

    [Fact]
    public void PeakFactor_AppliesToStaticCheckOnly()
    {
        var s = Pair(BearingArrangement.FaceToFace);
        var r0 = ShaftAnalysis.Run(s);
        s.Design.PeakFactor = 2.5;
        var r = ShaftAnalysis.Run(s);
        Assert.Equal(r0.Sections[0].StaticSafety / 2.5, r.Sections[0].StaticSafety, 9);
        Assert.Equal(r0.Sections[0].S, r.Sections[0].S, 9);
        s.Design.PeakFactor = 0.5;
        Assert.Throws<Sopromat.Core.Analysis.ModelValidationException>(() => ShaftAnalysis.Run(s));
    }
}
