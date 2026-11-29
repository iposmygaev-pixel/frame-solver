using Sopromat.Core.Analysis;
using Sopromat.Core.Reducers;
using Sopromat.Core.Shafts;
using Sopromat.Project;
using Xunit;

namespace Sopromat.Core.Tests;

/// <summary>Редуктор: кинематика, передача сил на валы, валы по умолчанию, файл.</summary>
public class ReducerTests
{
    [Theory]
    [InlineData(1)] [InlineData(2)]
    public void Example_PassesAllChecks(int stages)
    {
        var r = ReducerAnalysis.Example(stages);
        Assert.Equal(stages + 1, r.Shafts.Count);
        var res = ReducerAnalysis.Run(r);
        Assert.True(res.AllOk, string.Join("; ", res.ShaftErrors.Where(e => e is not null)));
        Assert.All(res.Shafts, s => Assert.NotNull(s));
    }

    [Fact]
    public void Kinematics_TorqueSpeedAndPower()
    {
        var r = ReducerAnalysis.Example(2);
        var res = ReducerAnalysis.Run(r);
        for (int k = 0; k < r.Stages.Count; k++)
        {
            Assert.Equal(res.Kinematics[k].N / res.Gears[k].U, res.Kinematics[k + 1].N, 9);
            Assert.Equal(res.Kinematics[k].T * res.Gears[k].U * r.StageEfficiency, res.Kinematics[k + 1].T, 9);
        }
        Assert.Equal(r.StageEfficiency * r.StageEfficiency, res.Efficiency, 9);
        Assert.Equal(res.Gears[0].U * res.Gears[1].U, res.TotalRatio, 9);
    }

    [Fact]
    public void AutoLoads_BalanceTorqueOnEveryShaft()
    {
        var res = ReducerAnalysis.Run(ReducerAnalysis.Example(2));
        foreach (var s in res.LoadedShafts)
        {
            Assert.Equal(0, s.Loads.Sum(l => l.T), 9);
            Assert.All(s.Loads, l => Assert.StartsWith(ReducerAnalysis.AutoTag, l.Note));
        }
    }

    [Fact]
    public void MeshForces_AreEqualAndOpposite()
    {
        var r = ReducerAnalysis.Example(1);
        var res = ReducerAnalysis.Run(r);
        var pinion = res.LoadedShafts[0].Loads.Single(l => l.Note.Contains("шестерня"));
        var wheel = res.LoadedShafts[1].Loads.Single(l => l.Note.Contains("колесо"));
        Assert.Equal(-pinion.Fh, wheel.Fh, 9);
        Assert.Equal(-pinion.Fv, wheel.Fv, 9);
        Assert.Equal(-pinion.Fa, wheel.Fa, 9);
        Assert.Equal(res.Gears[0].Ft, Math.Abs(pinion.Fh), 9);
        Assert.True(Math.Abs(pinion.Fa) > 0);                   // косозубая
        Assert.True(wheel.Mass > pinion.Mass);
    }

    [Fact]
    public void UserLoads_AreKept_AutoLoadsReplaced()
    {
        var r = ReducerAnalysis.Example(1);
        r.Shafts[0].Loads.Add(new ShaftLoad { X = 0.05, Fv = -100, Note = "вентилятор" });
        r.Shafts[0].Loads.Add(new ShaftLoad { X = 0.05, T = 999, Note = ReducerAnalysis.AutoTag + " старая" });
        var s = ReducerAnalysis.Run(r).LoadedShafts[0];
        Assert.Contains(s.Loads, l => l.Note == "вентилятор");
        Assert.DoesNotContain(s.Loads, l => l.Note.Contains("старая"));
    }

    [Fact]
    public void OutputCoupling_IsLowSpeedConsole()
    {
        var r = ReducerAnalysis.Example(1);
        var res = ReducerAnalysis.Run(r);
        var output = res.LoadedShafts[1].Loads.Single(l => l.Note.Contains("выход"));
        Assert.Equal(ShaftGearing.Coupling(res.Kinematics[1].T, lowSpeed: true), -output.Fv, 9);
        r.OutputCoupling = false;
        Assert.Equal(0, ReducerAnalysis.Run(r).LoadedShafts[1].Loads.Single(l => l.Note.Contains("выход")).Fv);
    }

    [Fact]
    public void MoreTorque_ThickerShafts()
    {
        double End(double t)
        {
            var r = ReducerAnalysis.Example(1);
            r.T1 = t;
            ReducerAnalysis.CreateShafts(r);
            return r.Shafts[1].Steps[0].Diameter;
        }
        Assert.True(End(400) > End(120));
    }

    [Theory]
    [InlineData(100, 25)] [InlineData(40, 24)] [InlineData(1000, 63)]
    public void EndDiameter_FromStrengthAndStiffness(double t, double atLeastMm) =>
        Assert.True(ReducerAnalysis.EndDiameter(t) * 1e3 >= atLeastMm - 1e-9, $"{ReducerAnalysis.EndDiameter(t) * 1e3}");

    [Fact]
    public void Validation_CatchesWrongShaftCountAndPositions()
    {
        var r = ReducerAnalysis.Example(1);
        r.Shafts.RemoveAt(1);
        Assert.Contains("Валов должно быть", Assert.Throws<ModelValidationException>(() => ReducerAnalysis.Run(r)).Message);
        r = ReducerAnalysis.Example(1);
        r.Stages[0].PinionX = 5;
        Assert.Contains("шестерня вне вала", Assert.Throws<ModelValidationException>(() => ReducerAnalysis.Run(r)).Message);
    }

    [Fact]
    public void ShaftError_IsReportedNotThrown()
    {
        var r = ReducerAnalysis.Example(1);
        r.Shafts[1].Bearings.RemoveAt(1);   // одна опора — вал не рассчитать
        var res = ReducerAnalysis.Run(r);
        Assert.Null(res.Shafts[1]);
        Assert.Contains("две опоры", res.ShaftErrors[1]);
        Assert.False(res.AllOk);
    }

    [Fact]
    public void File_RoundTrip()
    {
        var r = ReducerAnalysis.Example(2);
        var back = ReducerFile.Deserialize(ReducerFile.Serialize(r));
        Assert.Equal(2, back.Stages.Count);
        Assert.Equal(r.Stages[1].Wheel, back.Stages[1].Wheel);
        Assert.Equal(r.Shafts[2].Steps.Count, back.Shafts[2].Steps.Count);
        Assert.Equal(ReducerAnalysis.Run(r).Gears[1].Aw, ReducerAnalysis.Run(back).Gears[1].Aw);
    }

    [Theory]
    [InlineData("{}")] [InlineData("[]")] [InlineData("{\"format\":\"sopromat-reducer\",\"version\":1}")]
    public void File_Broken_IsFormatError(string json) => Assert.Throws<ProjectFormatException>(() => ReducerFile.Deserialize(json));

    [Fact]
    public void ShaftKeepsOwnSpeedAndLife()
    {
        var r = ReducerAnalysis.Example(1);
        var res = ReducerAnalysis.Run(r);
        Assert.Equal(res.Kinematics[1].N, res.LoadedShafts[1].Design.Speed, 9);
        Assert.Equal(r.Life, res.LoadedShafts[1].Design.RequiredLife);
    }
}
