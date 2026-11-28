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
