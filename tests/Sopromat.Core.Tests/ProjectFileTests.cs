using Sopromat.Core.Analysis;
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

    [Fact]
    public void ForeignJson_IsRejected()
    {
        Assert.Throws<ProjectFormatException>(() => ProjectFile.Deserialize("{\"format\":\"other\"}"));
        Assert.Throws<ProjectFormatException>(() => ProjectFile.Deserialize("not json"));
    }
}
