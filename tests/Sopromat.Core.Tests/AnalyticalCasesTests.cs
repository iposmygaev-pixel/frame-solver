using Sopromat.Core.Model;
using Sopromat.Core.Results;
using Xunit;
using static Sopromat.Core.Tests.TestKit;

namespace Sopromat.Core.Tests;

/// <summary>
/// Балки с известными решениями при разных положениях нагрузки и пролётах (справочные формулы сопромата).
/// Нагрузка вниз — отрицательная; M &gt; 0 — растянуто нижнее волокно.
/// </summary>
public class AnalyticalCasesTests
{
    private static (TestKit t, Node a, Node b, Bar bar) Beam(double l, Support left, Support? right)
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(l);
        var bar = t.B(a, b);
        left.NodeId = a.Id;
        t.Model.AddSupport(left);
        if (right is not null) { right.NodeId = b.Id; t.Model.AddSupport(right); }
        return (t, a, b, bar);
    }

    [Theory]
    [InlineData(4, 0.1)] [InlineData(4, 0.25)] [InlineData(4, 0.5)] [InlineData(4, 0.75)] [InlineData(4, 0.9)]
    [InlineData(9, 0.2)] [InlineData(9, 1.0 / 3)] [InlineData(9, 0.6)]
    public void SimplySupported_PointLoad_AnyPosition(double l, double frac)
    {
        double p = 7e3, a = frac * l, b = l - a;
        var (t, na, nb, bar) = Beam(l, Support.Pinned(0), Support.Roller(0));
        t.Case.Add(new BarPointLoad(bar.Id, a, fy: -p));
        var r = t.Solve();
        var br = r.Bars[bar.Id];
        Close(p * b / l, r.Reaction(na.Id).Ry);
        Close(p * a / l, r.Reaction(nb.Id).Ry);
        Close(p * a * b / l, br.Evaluate(Quantity.M, a));
        Close(-p * a * a * b * b / (3 * EI * l), br.Evaluate(Quantity.Deflection, a));
        Close(p * b / l, br.Evaluate(Quantity.Q, a, Side.Left));
        Close(-p * a / l, br.Evaluate(Quantity.Q, a, Side.Right));
    }

    [Theory]
    [InlineData(3, 0.3)] [InlineData(3, 0.5)] [InlineData(3, 1.0)] [InlineData(5, 0.8)] [InlineData(5, 0.15)]
    public void Cantilever_PointLoad_AnyPosition(double l, double frac)
    {
        double p = 4e3, a = frac * l;
        var (t, na, nb, bar) = Beam(l, Support.Fixed(0), null);
        t.Case.Add(new BarPointLoad(bar.Id, a, fy: -p));
        var r = t.Solve();
        Close(p, r.Reaction(na.Id).Ry);
        Close(p * a, r.Reaction(na.Id).Mz);
        Close(-p * a, r.Bars[bar.Id].Evaluate(Quantity.M, 0));
        Close(-p * a * a * (3 * l - a) / (6 * EI), r.Displacements[nb.Id].Uy);    // прогиб конца
        Close(0, r.Bars[bar.Id].Evaluate(Quantity.M, Math.Min(l, a + 1e-9)), 1e-6);  // за силой момента нет
    }

    [Theory]
    [InlineData(2)] [InlineData(5)] [InlineData(12)]
    public void Cantilever_Uniform(double l)
    {
        double q = 3e3;
        var (t, na, nb, bar) = Beam(l, Support.Fixed(0), null);
        t.Case.Add(BarDistributedLoad.Uniform(bar.Id, -q));
        var r = t.Solve();
        Close(q * l, r.Reaction(na.Id).Ry);
        Close(-q * l * l / 2, r.Bars[bar.Id].Evaluate(Quantity.M, 0));
        Close(-q * Math.Pow(l, 4) / (8 * EI), r.Displacements[nb.Id].Uy);
        Close(-q * Math.Pow(l, 3) / (6 * EI), r.Displacements[nb.Id].Rz);
    }

    [Theory]
    [InlineData(1e3)] [InlineData(-2.5e3)]
    public void Cantilever_EndMoment_PureBending(double m)
    {
        double l = 4;
        var (t, na, nb, bar) = Beam(l, Support.Fixed(0), null);
        t.Case.Add(new NodalLoad(nb.Id, mz: m));
        var r = t.Solve();
        var br = r.Bars[bar.Id];
        // Момент против часовой на правом конце растягивает нижнее волокно: M = +m по всей длине, Q = 0.
        Close(m, br.Evaluate(Quantity.M, 0));
        Close(m, br.Evaluate(Quantity.M, l / 2));
        Close(0, br.Evaluate(Quantity.Q, l / 3), 1e-9);
        Close(m * l * l / (2 * EI), r.Displacements[nb.Id].Uy);
        Close(m * l / EI, r.Displacements[nb.Id].Rz);
    }

    [Theory]
    [InlineData(0.25)] [InlineData(0.5)] [InlineData(0.8)]
    public void FixedFixed_PointLoad(double frac)
    {
        double l = 6, p = 10e3, a = frac * l, b = l - a;
        var (t, na, nb, bar) = Beam(l, Support.Fixed(0), Support.Fixed(0));
        t.Case.Add(new BarPointLoad(bar.Id, a, fy: -p));
        var r = t.Solve();
        var br = r.Bars[bar.Id];
        Close(-p * a * b * b / (l * l), br.Evaluate(Quantity.M, 0));
        Close(-p * a * a * b / (l * l), br.Evaluate(Quantity.M, l));
        Close(p * b * b * (3 * a + b) / Math.Pow(l, 3), r.Reaction(na.Id).Ry);
        Close(2 * p * a * a * b * b / Math.Pow(l, 3), br.Evaluate(Quantity.M, a));
    }

    [Theory]
    [InlineData(0.3)] [InlineData(0.5)] [InlineData(0.7)]
    public void ProppedCantilever_PointLoad(double frac)
    {
        double l = 5, p = 6e3, a = frac * l, b = l - a;
        var (t, na, nb, bar) = Beam(l, Support.Fixed(0), Support.Roller(0));
        t.Case.Add(new BarPointLoad(bar.Id, a, fy: -p));
        var r = t.Solve();
        double rb = p * a * a * (3 * l - a) / (2 * Math.Pow(l, 3));
        Close(rb, r.Reaction(nb.Id).Ry);
        Close(p - rb, r.Reaction(na.Id).Ry);
        Close(-p * a * b * (l + b) / (2 * l * l), r.Bars[bar.Id].Evaluate(Quantity.M, 0));
    }

    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public void ContinuousBeam_EqualSpans_SupportMoment(int spans)
    {
        // Табличные коэффициенты момента на первой промежуточной опоре: −0.125 (2 пр.), −0.100 (3), −0.1071 (4)… здесь 3–5.
        double l = 4, q = 10e3;
        var t = new TestKit();
        var nodes = Enumerable.Range(0, spans + 1).Select(i => t.N(i * l)).ToList();
        var bars = nodes.Zip(nodes.Skip(1), (x, y) => t.B(x, y)).ToList();
        t.Model.AddSupport(Support.Pinned(nodes[0].Id));
        foreach (var n in nodes.Skip(1)) t.Model.AddSupport(Support.Roller(n.Id));
        foreach (var b in bars) t.Case.Add(BarDistributedLoad.Uniform(b.Id, -q));
        var r = t.Solve();
        double k = spans switch { 3 => 0.1, 4 => 0.10714285714, _ => 0.10526315789 };
        Close(-k * q * l * l, r.Bars[bars[0].Id].End.M, 1e-6);
        // Симметрия: моменты на опорах симметричны.
        Close(r.Bars[bars[0].Id].End.M, r.Bars[bars[^1].Id].Start.M, 1e-8);
        Close(q * l * spans, r.Reactions.Sum(x => x.Ry));
    }

    [Theory]
    [InlineData(0.0)] [InlineData(30.0)] [InlineData(45.0)] [InlineData(60.0)]
    public void Axial_Bar_AnyInclination(double angle)
    {
        // Стержень под углом, сила вдоль оси: N = P, удлинение PL/EA, M = 0.
        double l = 3, p = 50e3, c = Math.Cos(angle * Math.PI / 180), s = Math.Sin(angle * Math.PI / 180);
        var t = new TestKit();
        var a = t.N(0); var b = t.N(l * c, l * s);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Fixed(a.Id));
        t.Case.Add(new NodalLoad(b.Id, p * c, p * s));
        var r = t.Solve();
        Close(p, r.Bars[bar.Id].Evaluate(Quantity.N, l / 2));
        Close(0, r.Bars[bar.Id].Evaluate(Quantity.M, 0), 1e-6);
        var d = r.Displacements[b.Id];
        Close(p * l / (E * A), d.Ux * c + d.Uy * s);
    }

    [Theory]
    [InlineData(2.0)] [InlineData(4.0)] [InlineData(8.0)]
    public void ThreeHingedArch_Symmetric_ThrustIsQL2Over8f(double rise)
    {
        // Трёхшарнирная рама-«арка» из двух стоек и полуригелей: распор H = q·L²/(8f) при нагрузке по ригелю.
        double l = 10, q = 2e3;
        var t = new TestKit();
        var a = t.N(0); var b = t.N(0, rise); var c = t.N(l / 2, rise); var d = t.N(l, rise); var e = t.N(l, 0);
        t.B(a, b); var r1 = t.B(b, c, endHinge: true); var r2 = t.B(c, d); t.B(d, e);
        t.Model.AddSupport(Support.Pinned(a.Id));
        t.Model.AddSupport(Support.Pinned(e.Id));
        t.Case.Add(BarDistributedLoad.Uniform(r1.Id, -q)).Add(BarDistributedLoad.Uniform(r2.Id, -q));
        var r = t.Solve();
        Close(q * l * l / (8 * rise), Math.Abs(r.Reaction(a.Id).Rx), 1e-6);
        Close(q * l / 2, r.Reaction(a.Id).Ry, 1e-8);
        Close(0, r.Bars[r1.Id].End.M, 1e-6);   // шарнир в ключе
    }

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(6)]
    public void TrapezoidalLoad_ReactionsAreStatic(int variant)
    {
        double l = 6;
        (double q1, double q2) = variant switch { 1 => (-2e3, -8e3), 2 => (-8e3, -2e3), 3 => (4e3, -4e3), _ => (-5e3, -5e3) };
        var (t, na, nb, bar) = Beam(l, Support.Pinned(0), Support.Roller(0));
        t.Case.Add(new BarDistributedLoad(bar.Id, q1, q2));
        var r = t.Solve();
        // Равнодействующая трапеции и её момент относительно левой опоры.
        double total = (q1 + q2) / 2 * l;
        double momentA = q1 * l * l / 2 + (q2 - q1) * l * l / 3;
        Close(-momentA / l, r.Reaction(nb.Id).Ry, 1e-8);
        Close(-total + momentA / l, r.Reaction(na.Id).Ry, 1e-8);
    }

    [Theory]
    [InlineData(0, 2)] [InlineData(1, 4)] [InlineData(2.5, 6)] [InlineData(0, 6)]
    public void PartialDistributedLoad_TotalReaction(double start, double end)
    {
        double l = 6, q = 3e3;
        var (t, na, nb, bar) = Beam(l, Support.Pinned(0), Support.Roller(0));
        t.Case.Add(new BarDistributedLoad(bar.Id, -q, start: start, end: end));
        var r = t.Solve();
        double w = q * (end - start), x = (start + end) / 2;
        Close(w * x / l, r.Reaction(nb.Id).Ry);
        Close(w * (l - x) / l, r.Reaction(na.Id).Ry);
    }

    [Theory]
    [InlineData(LoadDirection.LocalY)] [InlineData(LoadDirection.GlobalY)]
    public void InclinedBeam_LocalVersusGlobalLoad(LoadDirection dir)
    {
        // Наклонный стержень 3–4–5: местная нагрузка перпендикулярна оси, глобальная — вертикальна по длине стержня.
        var t = new TestKit();
        var a = t.N(0); var b = t.N(4, 3);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Pinned(a.Id));
        t.Model.AddSupport(Support.Pinned(b.Id));
        t.Case.Add(BarDistributedLoad.Uniform(bar.Id, -1e3, dir));
        var r = t.Solve();
        double total = Math.Abs(r.Reactions.Sum(x => x.Ry) * (dir == LoadDirection.GlobalY ? 1 : 0)
                                + Math.Sqrt(Math.Pow(r.Reactions.Sum(x => x.Rx), 2) + Math.Pow(r.Reactions.Sum(x => x.Ry), 2)) * (dir == LoadDirection.LocalY ? 1 : 0));
        Close(5e3, total, 1e-8);   // q·L по длине стержня 5 м
        // Перпендикулярная составляющая q даёт qₙL²/8 в середине.
        double qn = dir == LoadDirection.LocalY ? 1e3 : 1e3 * 0.8;
        Close(qn * 25 / 8, Math.Abs(r.Bars[bar.Id].Evaluate(Quantity.M, 2.5)), 1e-6);
    }
}
