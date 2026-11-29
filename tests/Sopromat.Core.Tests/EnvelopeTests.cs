using Sopromat.Core.Analysis;
using Sopromat.Core.Model;
using Sopromat.Core.Results;
using Xunit;
using static Sopromat.Core.Tests.TestKit;

namespace Sopromat.Core.Tests;

public class EnvelopeTests
{
    [Fact]
    public void Envelope_IsMaxAndMinOverCases_WithJumps()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(6);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Pinned(a.Id)); t.Model.AddSupport(Support.Roller(b.Id));
        t.Case.Add(BarDistributedLoad.Uniform(bar.Id, -10e3));                  // M(3) = 45 кН·м
        t.Model.AddLoadCase("Вверх").Add(new BarPointLoad(bar.Id, 2, fy: 30e3)); // M(2) = −40 кН·м, скачок Q

        var r = StaticAnalysis.Run(t.Model);
        var env = Envelope.Of(r, Quantity.M)[bar.Id];
        var mid = env.Single(p => Math.Abs(p.X - 3) < 1e-9);
        Close(45e3, mid.Max);
        Close(-30e3, mid.Min);   // сила 30 кН вверх в x = 2: R_A = −20 кН, M(3) = −20·3 + 30·1 = −30 кН·м

        var q = Envelope.Of(r, Quantity.Q)[bar.Id];
        var jump = q.Where(p => Math.Abs(p.X - 2) < 1e-9).ToList();
        Assert.Equal(2, jump.Count);                                          // слева и справа от силы
        Assert.NotEqual(jump[0].Min, jump[1].Min);

        // Одно загружение: огибающая совпадает с эпюрой.
        foreach (var p in env.Where(p => p.X is > 2.1 and < 6))
            Assert.True(p.Max >= r.LoadCases[0].Bars[bar.Id].Evaluate(Quantity.M, p.X) - 1e-6);
    }
}
