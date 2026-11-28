using Sopromat.Core.Analysis;
using Sopromat.Core.Model;
using Sopromat.Core.Results;
using Xunit;

namespace Sopromat.Core.Tests;

/// <summary>Общие заготовки: EI = 2·10⁷ Н·м², EA = 2·10⁹ Н.</summary>
internal sealed class TestKit
{
    public const double E = 2e11, A = 1e-2, I = 1e-4, EI = E * I;

    public StructuralModel Model { get; } = new();
    public Material Mat { get; }
    public Section Sec { get; }
    public LoadCase Case { get; }

    public TestKit(double area = A)
    {
        Mat = Model.AddMaterial("Тест", E);
        Sec = Model.AddSection(new Section(0, "Тест", area, I));
        Case = Model.AddLoadCase("Загружение 1");
    }

    public Node N(double x, double y = 0) => Model.AddNode(x, y);

    public Bar B(Node a, Node b, bool startHinge = false, bool endHinge = false) =>
        Model.AddBar(a, b, Mat, Sec, startHinge, endHinge);

    public LoadCaseResult Solve()
    {
        var r = StaticAnalysis.Run(Model);
        Assert.Empty(r.Warnings);
        foreach (var c in r.All)
        {
            double scale = 1 + c.Reactions.Sum(x => Math.Abs(x.Rx) + Math.Abs(x.Ry));
            Assert.True(Math.Abs(c.Equilibrium.Fx) < 1e-9 * scale, $"ΣFx = {c.Equilibrium.Fx}");
            Assert.True(Math.Abs(c.Equilibrium.Fy) < 1e-9 * scale, $"ΣFy = {c.Equilibrium.Fy}");
            Assert.True(Math.Abs(c.Equilibrium.Mz) < 1e-8 * scale, $"ΣM = {c.Equilibrium.Mz}");
        }
        return r.LoadCases[0];
    }

    public static void Close(double expected, double actual, double relTol = 1e-8)
    {
        double tol = relTol * Math.Max(1, Math.Abs(expected));
        Assert.True(Math.Abs(expected - actual) <= tol, $"Ожидалось {expected}, получено {actual}");
    }
}
