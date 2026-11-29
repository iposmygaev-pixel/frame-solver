using Sopromat.Core.Analysis;
using Sopromat.Core.Model;
using Xunit;

namespace Sopromat.Core.Tests;

public class ValidationTests
{
    [Fact]
    public void BeamOnTwoRollers_IsMechanism()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(6);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Roller(a.Id));
        t.Model.AddSupport(Support.Roller(b.Id));
        t.Case.Add(BarDistributedLoad.Uniform(bar.Id, -1e3));

        var ex = Assert.Throws<MechanismException>(() => StaticAnalysis.Run(t.Model));
        Assert.Contains("геометрически изменяема", ex.Message);
    }

    [Fact]
    public void MomentAtTrussNode_IsRejected()
    {
        var t = new TestKit();
        var a = t.N(0); var top = t.N(2, 2); var c = t.N(4);
        t.B(a, top, true, true); t.B(top, c, true, true); t.B(a, c, true, true);
        t.Model.AddSupport(Support.Pinned(a.Id));
        t.Model.AddSupport(Support.Roller(c.Id));
        t.Case.Add(new NodalLoad(top.Id, mz: 1e3));

        var ex = Assert.Throws<ModelValidationException>(() => StaticAnalysis.Run(t.Model));
        Assert.Contains("шарнирно", ex.Message);
    }

    [Fact]
    public void LengthsInMessages_UseProjectUnits()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(0.3);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Pinned(a.Id));
        t.Model.AddSupport(Support.Roller(b.Id));
        t.Case.Add(new BarPointLoad(bar.Id, 0.5, fy: -1e3));

        t.Model.Units = UnitPreset.Mechanical;
        Assert.Contains(ModelValidator.Check(t.Model), e => e.Contains("500 мм") && e.Contains("L = 300 мм"));
        t.Model.Units = UnitPreset.Structural;
        Assert.Contains(ModelValidator.Check(t.Model), e => e.Contains("0.5 м") && e.Contains("L = 0.3 м"));
    }

    [Fact]
    public void NonFiniteCoordinates_AreRejected()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(1);
        t.B(a, b);
        b.X = double.NaN;
        Assert.Contains(ModelValidator.Check(t.Model), e => e.Contains("неверные координаты"));
    }

    [Fact]
    public void AllErrorsAreCollected()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(6);
        var bar = t.B(a, b);
        t.Model.Bars.Add(new Bar(99, a.Id, 42, t.Mat.Id, t.Sec.Id));
        t.Case.Add(new BarPointLoad(bar.Id, 7, fy: -1));
        t.Model.Supports.Add(Support.Pinned(77));

        var errors = ModelValidator.Check(t.Model);
        Assert.Contains(errors, e => e.Contains("нет узла 42"));
        Assert.Contains(errors, e => e.Contains("вне стержня"));
        Assert.Contains(errors, e => e.Contains("несуществующий узел 77"));
    }
}
