using Sopromat.Core.Machine;
using Sopromat.Core.Model;
using Sopromat.Core.Shafts;
using Sopromat.Project;
using Xunit;

namespace Sopromat.Core.Tests;

/// <summary>Повреждённые и чужие файлы: понятная ошибка вместо падения программы.</summary>
public class FileEdgeTests
{
    private const string Head = "{\"format\":\"sopromat\",\"version\":1,\"model\":";

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{")]
    [InlineData("{\"format\":\"other\",\"version\":1,\"model\":{}}")]
    [InlineData("{\"format\":\"sopromat\",\"version\":99,\"model\":{}}")]
    [InlineData("{\"format\":\"sopromat\",\"version\":1}")]
    [InlineData(Head + "{\"nodes\":[{\"id\":1,\"x\":\"abc\",\"y\":0}]}}")]
    [InlineData(Head + "{\"loadCases\":[{\"id\":1,\"name\":\"a\",\"loads\":[{\"type\":\"unknown\",\"nodeId\":1}]}]}}")]
    [InlineData(Head + "{\"loadCases\":[{\"id\":1,\"name\":\"a\",\"loads\":[{\"nodeId\":1,\"fx\":5}]}]}}")]
    [InlineData(Head + "{\"nodes\":{\"id\":1}}}")]
    [InlineData("ï»¿{garbage")]
    public void BrokenProject_GivesFormatError(string json) =>
        Assert.Throws<ProjectFormatException>(() => ProjectFile.Deserialize(json));

    [Fact]
    public void NullListsAndNames_AreRepaired()
    {
        var m = ProjectFile.Deserialize(Head + "{\"nodes\":null,\"bars\":[null],\"loadCases\":[{\"id\":1,\"name\":null,\"loads\":null}],\"combinations\":[{\"id\":1,\"terms\":null}]}}");
        Assert.Empty(m.Nodes);
        Assert.Empty(m.Bars);
        Assert.Equal("", m.LoadCases[0].Name);
        Assert.Empty(m.LoadCases[0].Loads);
        Assert.Empty(m.Combinations[0].Terms);
    }

    [Fact]
    public void UnknownProperties_AreIgnored()
    {
        var m = ProjectFile.Deserialize(Head + "{\"nodes\":[{\"id\":1,\"x\":2,\"y\":3,\"color\":\"red\"}],\"futureField\":42}}");
        Assert.Equal(2, m.Nodes[0].X);
    }

    [Fact]
    public void AllLoadTypes_RoundTrip()
    {
        var m = new StructuralModel();
        var lc = m.AddLoadCase("Все");
        lc.Add(new NodalLoad(1, 1, 2, 3)).Add(new BarPointLoad(2, 0.5, 4, 5, 6, LoadAxes.Local))
          .Add(new BarDistributedLoad(3, -1, -2, LoadDirection.LocalX, 0.1, 0.9, projected: true))
          .Add(new BarTemperatureLoad(4, 30, -10)).Add(new SupportDisplacement(5, 0.001, -0.002, 0.003));
        var back = ProjectFile.Deserialize(ProjectFile.Serialize(m)).LoadCases[0].Loads;
        Assert.Equal(5, back.Count);
        var d = Assert.IsType<BarDistributedLoad>(back[2]);
        Assert.Equal((LoadDirection.LocalX, 0.1, 0.9, true, -2.0), (d.Direction, d.Start, d.End!.Value, d.Projected, d.Q2));
        Assert.Equal(LoadAxes.Local, Assert.IsType<BarPointLoad>(back[1]).Axes);
        Assert.Equal(-10, Assert.IsType<BarTemperatureLoad>(back[3]).Gradient);
        Assert.Equal(0.003, Assert.IsType<SupportDisplacement>(back[4]).Rz);
    }

    [Fact]
    public void Save_IsAtomic_AndLoadReadsBack()
    {
        string dir = Path.Combine(Path.GetTempPath(), "sopromat-test-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "a.sopromat.json");
            var m = Examples.PortalFrame();
            ProjectFile.Save(m, path);
            Assert.False(File.Exists(path + ".tmp"));
            Assert.Equal(m.Bars.Count, ProjectFile.Load(path).Bars.Count);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("{\"format\":\"sopromat\",\"version\":1,\"model\":{}}")]
    public void BrokenShaftFile_GivesFormatError(string json) =>
        Assert.Throws<ProjectFormatException>(() => ShaftFile.Deserialize(json));

    [Fact]
    public void ShaftExample_RoundTrips()
    {
        var s = ShaftFile.Deserialize(ShaftFile.Serialize(ShaftFile.GearboxShaft()));
        Assert.Equal(6, s.Steps.Count);
        Assert.Equal(2, s.Bearings.Count);
        Sopromat.Core.Shafts.ShaftAnalysis.Run(s);
    }
}

/// <summary>Детали машин: вырожденные и крайние исходные данные.</summary>
public class MachineEdgeTests
{
    private static List<BoltPosition> Square(double a) => new() { new(-a, -a), new(a, -a), new(a, a), new(-a, a) };

    [Fact]
    public void Bolts_NoBolts_IsRejected() => Assert.Throws<ArgumentException>(() => Bolts.Run(new BoltJoint { Qy = 100 }));

    [Fact]
    public void Bolts_MomentOnSingleBolt_IsRejected() =>
        Assert.Throws<ArgumentException>(() => Bolts.Run(new BoltJoint { Bolts = { new(0, 0) }, Mz = 100 }));

    [Fact]
    public void Bolts_UnknownThreadOrClass_IsRejected()
    {
        Assert.Throws<ArgumentException>(() => Bolts.Run(new BoltJoint { Bolts = Square(0.05), Qy = 100, Thread = "M7" }));
        Assert.Throws<ArgumentException>(() => Bolts.Run(new BoltJoint { Bolts = Square(0.05), Qy = 100, BoltClass = "99.9" }));
    }

    [Fact]
    public void Bolts_NoLoad_IsFineWithSmallestThread()
    {
        var r = Bolts.Run(new BoltJoint { Bolts = Square(0.05) });
        Assert.True(r.Ok);
        Assert.Equal(0, r.Worst.Shear);
    }

    [Theory]
    [InlineData(double.NaN)] [InlineData(double.PositiveInfinity)]
    public void Bolts_NonFiniteLoad_IsRejected(double v) =>
        Assert.Throws<ArgumentException>(() => Bolts.Run(new BoltJoint { Bolts = Square(0.05), Qy = v }));

    [Fact]
    public void Bolts_ShearIsSymmetricForSymmetricGroup()
    {
        var r = Bolts.Run(new BoltJoint { Bolts = Square(0.05), Qx = 3000, Qy = 4000 });
        Assert.All(r.Bolts, b => Assert.Equal(5000 / 4.0, b.Shear, 9));
    }

    [Fact]
    public void Bolts_CompressionDoesNotOverloadBolts()
    {
        // Сжимающая сила (N < 0) прижимает стык — болты не догружаются растяжением.
        var r = Bolts.Run(new BoltJoint { Bolts = Square(0.05), N = -10000 });
        Assert.All(r.Bolts, b => Assert.True(b.Axial <= 1e-9));
    }

    [Fact]
    public void Welds_NoLines_IsRejected() => Assert.Throws<ArgumentException>(() => Welds.Run(new WeldGroup { Fx = 1 }));

    [Fact]
    public void Welds_ZeroLengthLine_IsRejected() =>
        Assert.Throws<ArgumentException>(() => Welds.Run(new WeldGroup { Lines = { new(0, 0, 0, 0, 0.006) }, Fx = 100 }));

    [Fact]
    public void Welds_NonPositiveLeg_IsRejected() =>
        Assert.Throws<ArgumentException>(() => Welds.Run(new WeldGroup { Lines = { new(0, 0, 0.1, 0, 0) }, Fx = 100 }));

    [Theory]
    [InlineData(double.NaN)] [InlineData(double.NegativeInfinity)]
    public void Welds_NonFiniteLoad_IsRejected(double v) =>
        Assert.Throws<ArgumentException>(() => Welds.Run(new WeldGroup { Lines = { new(0, 0, 0.1, 0, 0.006) }, Fy = v }));

    [Fact]
    public void Welds_SingleLine_TorsionUsesLineInertia()
    {
        // Один шов 100 мм, момент вокруг его середины: Ip = a·l²/12 (+ малая добавка по толщине).
        var r = Welds.Run(new WeldGroup { Lines = { new(-0.05, 0, 0.05, 0, 0.006) }, Mz = 100 });
        double a = 0.7 * 0.006 * 0.1, t = 0.7 * 0.006;
        Assert.Equal(a * (0.01 + t * t) / 12, r.Ip, 15);
    }

    [Theory]
    [InlineData(0, 500)] [InlineData(499, 500)]
    public void Spring_ValidForceRange(double f1, double f2) =>
        Assert.True(Springs.Run(new SpringInput { F1 = f1, F2 = f2, Stroke = 0.02, Index = 7 }).Spring.WireD > 0);

    [Theory]
    [InlineData(500, 500)] [InlineData(-1, 500)] [InlineData(0, 0)] [InlineData(0, double.NaN)]
    public void Spring_BadForces_AreRejected(double f1, double f2) =>
        Assert.Throws<ArgumentException>(() => Springs.Run(new SpringInput { F1 = f1, F2 = f2, Stroke = 0.02 }));

    [Theory]
    [InlineData(3.9)] [InlineData(12.1)] [InlineData(double.NaN)]
    public void Spring_IndexOutsideRange_IsRejected(double c) =>
        Assert.Throws<ArgumentException>(() => Springs.Run(new SpringInput { F1 = 100, F2 = 500, Stroke = 0.02, Index = c }));

    [Theory]
    [InlineData(4)] [InlineData(6)] [InlineData(10)] [InlineData(12)]
    public void Spring_WahlFactor_DecreasesWithIndex(double c)
    {
        Assert.True(Springs.Wahl(c) > 1);
        Assert.True(Springs.Wahl(c) > Springs.Wahl(c + 1));
    }

    [Fact]
    public void Spring_TooHeavyForWireSeries_IsExplained()
    {
        var ex = Assert.Throws<ArgumentException>(() => Springs.Run(new SpringInput { F1 = 1e4, F2 = 2e5, Stroke = 0.03, Index = 8 }));
        Assert.Contains("несколько пружин", ex.Message);
    }

    [Fact]
    public void Spring_Designed_MeetsAllowableStress()
    {
        foreach (double f2 in new[] { 50.0, 300, 2000, 10000 })
        {
            var r = Springs.Run(new SpringInput { F1 = f2 / 5, F2 = f2, Stroke = 0.03, Index = 8 });
            Assert.True(r.Tau2 <= r.Allowable * 1.001, $"F2 = {f2}: τ = {r.Tau2 / 1e6:0} МПа");
        }
    }
}
