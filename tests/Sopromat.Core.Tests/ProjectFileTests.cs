using Sopromat.Core.Analysis;
using Sopromat.Core.Model;
using Sopromat.Core.Results;
using Sopromat.Project;
using Xunit;

namespace Sopromat.Core.Tests;

public class ProjectFileTests
{
    [Theory]
    [InlineData("beam")]
    [InlineData("frame")]
    [InlineData("truss")]
    [InlineData("shaft")]
    public void RoundTrip_GivesSameResults(string example)
    {
        var original = Examples.All[example]();
        var json = ProjectFile.Serialize(original);
        var restored = ProjectFile.Deserialize(json);
        Assert.Equal(json, ProjectFile.Serialize(restored));

        var r1 = StaticAnalysis.Run(original);
        var r2 = StaticAnalysis.Run(restored);
        foreach (var (c1, c2) in r1.All.Zip(r2.All))
            foreach (var id in c1.Bars.Keys)
                Assert.Equal(c1.Bars[id].Extremes(Quantity.M).Max, c2.Bars[id].Extremes(Quantity.M).Max);
    }

    /// <summary>Файлы в examples/ должны совпадать с примерами в коде (пересоздать: sopromat example &lt;имя&gt; examples/&lt;имя&gt;.sopromat.json).</summary>
    [Theory]
    [InlineData("beam")]
    [InlineData("frame")]
    [InlineData("truss")]
    [InlineData("shaft")]
    public void ExampleFiles_AreUpToDate(string example)
    {
        var file = ProjectFile.ResolvePath(Path.Combine("examples", example + ProjectFile.Extension));
        Assert.True(File.Exists(file), file);
        static string Norm(string t) => t.Replace("\r\n", "\n").TrimEnd('\n');   // CRLF на Windows, LF на macOS
        Assert.Equal(Norm(ProjectFile.Serialize(Examples.All[example]())), Norm(File.ReadAllText(file)));
    }

    [Theory]
    [InlineData("beam")]
    [InlineData("frame")]
    [InlineData("truss")]
    public void Clone_IsDeepAndComplete(string example)
    {
        var m = Examples.All[example]();
        var c = m.Clone();
        Assert.Equal(ProjectFile.Serialize(m), ProjectFile.Serialize(c));   // все поля скопированы
        c.Nodes[0].X += 1; c.Sections[0].W = 0; c.LoadCases[0].Loads.Clear(); c.Design.SafetyFactor = 3;
        Assert.Equal(ProjectFile.Serialize(Examples.All[example]()), ProjectFile.Serialize(m)); // оригинал не тронут
    }

    [Fact]
    public void ForeignJson_IsRejected()
    {
        Assert.Throws<ProjectFormatException>(() => ProjectFile.Deserialize("{\"format\":\"other\"}"));
        Assert.Throws<ProjectFormatException>(() => ProjectFile.Deserialize("not json"));
        Assert.Throws<ProjectFormatException>(() => ProjectFile.Deserialize("{\"format\":\"sopromat\",\"version\":1,\"model\":null}"));
    }

    [Fact]
    public void NullListsAreTolerated()
    {
        var m = ProjectFile.Deserialize("{\"format\":\"sopromat\",\"version\":1,\"model\":{\"nodes\":null,\"loadCases\":[{\"id\":1,\"name\":\"a\",\"loads\":null}, null]}}");
        Assert.Empty(m.Nodes);
        Assert.Single(m.LoadCases);
        Assert.Empty(m.LoadCases[0].Loads);
        Assert.Equal(1.5, m.Design.SafetyFactor);
    }

    /// <summary>Копия модели совпадает с оригиналом во всех сохраняемых свойствах (ловит забытые при копировании поля).</summary>
    [Fact]
    public void Clone_PreservesEverySerializedProperty()
    {
        foreach (var create in Examples.All.Values)
        {
            var m = create();
            m.Materials[0].ThermalExpansion = 1.1e-5;
            m.Materials[0].ProportionalLimit = 200e6;
            m.Sections[0].IMin = m.Sections[0].I / 3;
            m.Design.SafetyFactor = 1.7;
            m.Design.StabilitySafetyFactor = 2.5;
            m.LoadCases[0].Loads.Add(new BarTemperatureLoad(m.Bars[0].Id, 25, -10));
            m.LoadCases[0].Loads.Add(new SupportDisplacement(m.Supports[0].NodeId, 0, -0.002, 0));
            m.LoadCases[0].SelfWeight = true;
            Assert.Equal(ProjectFile.Serialize(m), ProjectFile.Serialize(m.Clone()));
        }
    }
}
