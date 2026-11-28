using Sopromat.Core.Analysis;
using Sopromat.Project;
using Xunit;

namespace Sopromat.Core.Tests;

public class ResultsCsvTests
{
    [Fact]
    public void Csv_HasAllCasesAndExcelFriendlyNumbers()
    {
        var model = Examples.PortalFrame();
        var csv = ResultsCsv.Build(model, StaticAnalysis.Run(model));
        Assert.Contains("Загружение;1;Снег", csv);
        Assert.Contains("Сочетание;1;", csv);
        Assert.Matches(@";-?\d+,\d{3};", csv);   // десятичная запятая для русского Excel
    }
}
