using Sopromat.Core.Analysis;
using Sopromat.Core.Editing;
using Sopromat.Core.Model;
using Sopromat.Core.Results;
using Xunit;
using static Sopromat.Core.Tests.TestKit;

namespace Sopromat.Core.Tests;

/// <summary>
/// Типичные проблемные случаи: неверный ввод, изменяемые системы, вырожденная геометрия,
/// большой разброс жёсткостей, пружины, наклонные опоры, большие модели.
/// </summary>
public class EdgeCaseTests
{
    private static (TestKit t, Node a, Node b, Bar bar) SimpleBeam(double l = 6)
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(l);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Pinned(a.Id));
        t.Model.AddSupport(Support.Roller(b.Id));
        return (t, a, b, bar);
    }

    private static void Rejected(StructuralModel m, string fragment) =>
        Assert.Contains(ModelValidator.Check(m), e => e.Contains(fragment, StringComparison.OrdinalIgnoreCase));

    // ---------- Неверные числа в нагрузках (NaN, ∞ — например, после ошибочного ввода) ----------

    public static IEnumerable<object[]> BadNumbers => new[] { new object[] { double.NaN }, new object[] { double.PositiveInfinity }, new object[] { double.NegativeInfinity } };

    [Theory, MemberData(nameof(BadNumbers))]
    public void NodalLoad_NonFinite_IsRejected(double v)
    {
        var (t, _, b, _) = SimpleBeam();
        t.Case.Add(new NodalLoad(b.Id, fy: v));
        Rejected(t.Model, "неверное значение");
    }

    [Theory, MemberData(nameof(BadNumbers))]
    public void DistributedLoad_NonFinite_IsRejected(double v)
    {
        var (t, _, _, bar) = SimpleBeam();
        t.Case.Add(new BarDistributedLoad(bar.Id, -1e3, v));
        Rejected(t.Model, "неверное значение");
    }

    [Theory, MemberData(nameof(BadNumbers))]
    public void PointLoad_NonFinite_IsRejected(double v)
    {
        var (t, _, _, bar) = SimpleBeam();
        t.Case.Add(new BarPointLoad(bar.Id, 2, mz: v));
        Rejected(t.Model, "неверное значение");
    }

    [Fact]
    public void Temperature_NonFinite_IsRejected()
    {
        var (t, _, _, bar) = SimpleBeam();
        t.Mat.ThermalExpansion = 1.2e-5;
        t.Case.Add(new BarTemperatureLoad(bar.Id, double.NaN));
        Rejected(t.Model, "неверное значение");
    }

    [Fact]
    public void CombinationFactor_NonFinite_IsRejected()
    {
        var (t, _, _, bar) = SimpleBeam();
        t.Case.Add(BarDistributedLoad.Uniform(bar.Id, -1e3));
        t.Model.AddCombination("Σ", (t.Case, double.NaN));
        Rejected(t.Model, "коэффициент");
    }

    [Theory, MemberData(nameof(BadNumbers))]
    public void SupportAngleOrSpring_NonFinite_IsRejected(double v)
    {
        var (t, a, _, _) = SimpleBeam();
        t.Model.Supports.First(s => s.NodeId == a.Id).Angle = v;
        Rejected(t.Model, "опора");
    }

    [Fact]
    public void Position_NaN_IsRejected()
    {
        var (t, _, _, bar) = SimpleBeam();
        t.Case.Add(new BarPointLoad(bar.Id, double.NaN, fy: -1));
        Rejected(t.Model, "вне стержня");
    }

    // ---------- Неверная схема ----------

    [Fact]
    public void EmptyModel_IsRejected() => Rejected(new StructuralModel(), "нет ни одного стержня");

    [Fact]
    public void NoLoadCases_IsRejected()
    {
        var t = new TestKit();
        t.Model.LoadCases.Clear();
        t.B(t.N(0), t.N(1));
        Rejected(t.Model, "нет ни одного загружения");
    }

    [Fact]
    public void ZeroLengthBar_IsRejected()
    {
        var t = new TestKit();
        var a = t.N(1, 1); var b = t.N(1, 1);
        t.B(a, b);
        Rejected(t.Model, "нулевая длина");
    }

    [Fact]
    public void BarToItself_IsRejected()
    {
        var t = new TestKit();
        var a = t.N(0);
        t.Model.Bars.Add(new Bar(5, a.Id, a.Id, t.Mat.Id, t.Sec.Id));
        Rejected(t.Model, "нулевая длина");
    }

    [Fact]
    public void FreeNode_IsRejected()
    {
        var (t, _, _, _) = SimpleBeam();
        t.N(3, 3);
        Rejected(t.Model, "не соединён");
    }

    [Fact]
    public void MissingSectionAndMaterial_AreRejected()
    {
        var (t, _, _, bar) = SimpleBeam();
        bar.SectionId = 99; bar.MaterialId = 98;
        var errors = ModelValidator.Check(t.Model);
        Assert.Contains(errors, e => e.Contains("нет сечения 99"));
        Assert.Contains(errors, e => e.Contains("нет материала 98"));
    }

    [Theory]
    [InlineData(0.0)] [InlineData(-1.0)] [InlineData(double.NaN)]
    public void NonPositiveStiffness_IsRejected(double v)
    {
        var (t, _, _, _) = SimpleBeam();
        t.Mat.E = v;
        Rejected(t.Model, "модуль упругости");
    }

    [Theory]
    [InlineData(0.0, 1e-4)] [InlineData(1e-2, 0.0)] [InlineData(-1e-2, 1e-4)]
    public void NonPositiveSection_IsRejected(double a, double i)
    {
        var (t, _, _, _) = SimpleBeam();
        t.Sec.A = a; t.Sec.I = i;
        Rejected(t.Model, "площадь и момент инерции");
    }

    [Fact]
    public void DuplicateSupports_AreRejected()
    {
        var (t, a, _, _) = SimpleBeam();
        t.Model.Supports.Add(Support.Fixed(a.Id));
        Rejected(t.Model, "несколько опор");
    }

    [Fact]
    public void DistributedLoad_EmptyInterval_IsRejected()
    {
        var (t, _, _, bar) = SimpleBeam();
        t.Case.Add(new BarDistributedLoad(bar.Id, -1e3, start: 4, end: 4));
        Rejected(t.Model, "неверный участок");
    }

    [Fact]
    public void DistributedLoad_BeyondBar_IsRejected()
    {
        var (t, _, _, bar) = SimpleBeam();
        t.Case.Add(new BarDistributedLoad(bar.Id, -1e3, start: 2, end: 9));
        Rejected(t.Model, "неверный участок");
    }

    [Fact]
    public void Settlement_WithoutSupport_IsRejected()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(3);
        t.B(a, b);
        t.Model.AddSupport(Support.Fixed(a.Id));
        t.Case.Add(new SupportDisplacement(b.Id, dy: -0.01));
        Rejected(t.Model, "без опоры");
    }

    [Fact]
    public void EmptyCombination_AndMissingCase_AreRejected()
    {
        var (t, _, _, _) = SimpleBeam();
        t.Model.Combinations.Add(new LoadCombination(1, "Пустое"));
        t.Model.Combinations.Add(new LoadCombination(2, "Чужое", (77, 1.0)));
        var errors = ModelValidator.Check(t.Model);
        Assert.Contains(errors, e => e.Contains("пустое"));
        Assert.Contains(errors, e => e.Contains("несуществующее загружение 77"));
    }

    // ---------- Изменяемые системы ----------

    [Fact]
    public void NoSupports_IsMechanism()
    {
        var t = new TestKit();
        var bar = t.B(t.N(0), t.N(4));
        t.Case.Add(BarDistributedLoad.Uniform(bar.Id, -1e3));
        Assert.Throws<MechanismException>(() => StaticAnalysis.Run(t.Model));
    }

    [Fact]
    public void SquareTrussWithoutDiagonal_IsMechanism()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(3); var c = t.N(3, 3); var d = t.N(0, 3);
        t.B(a, b, true, true); t.B(b, c, true, true); t.B(c, d, true, true); t.B(d, a, true, true);
        t.Model.AddSupport(Support.Pinned(a.Id)); t.Model.AddSupport(Support.Roller(b.Id));
        t.Case.Add(new NodalLoad(d.Id, fx: 1e3));
        Assert.Throws<MechanismException>(() => StaticAnalysis.Run(t.Model));
        t.B(a, c, true, true);   // диагональ — система неизменяема
        var r = t.Solve();
        Close(-1e3, r.Reactions.Sum(x => x.Rx));
    }

    [Fact]
    public void ThreeHingesOnOneLine_IsMechanism()
    {
        // Мгновенно изменяемая система: три шарнира на одной прямой.
        var t = new TestKit();
        var a = t.N(0); var b = t.N(2); var c = t.N(4);
        t.B(a, b, endHinge: true); t.B(b, c);
        t.Model.AddSupport(Support.Pinned(a.Id)); t.Model.AddSupport(Support.Pinned(c.Id));
        t.Case.Add(new NodalLoad(b.Id, fy: -1e3));
        Assert.ThrowsAny<Exception>(() => StaticAnalysis.Run(t.Model));
    }

    [Fact]
    public void ParallelRollerReactions_IsMechanism()
    {
        // Все опорные связи вертикальны — ничто не держит по горизонтали.
        var t = new TestKit();
        var a = t.N(0); var b = t.N(3); var c = t.N(6);
        t.B(a, b); t.B(b, c);
        foreach (var n in new[] { a, b, c }) t.Model.AddSupport(Support.Roller(n.Id));
        t.Case.Add(new NodalLoad(b.Id, fy: -1e3));
        var ex = Assert.Throws<MechanismException>(() => StaticAnalysis.Run(t.Model));
        Assert.Contains("изменяема", ex.Message);
    }

    // ---------- Опоры: наклон, пружины ----------

    [Theory]
    [InlineData(30.0)] [InlineData(45.0)] [InlineData(-20.0)]
    public void InclinedRoller_ReactionIsNormalToSurface(double angle)
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(5);
        var bar = t.B(a, b);
        t.Model.AddSupport(Support.Pinned(a.Id));
        t.Model.AddSupport(Support.Roller(b.Id, angle));
        t.Case.Add(BarDistributedLoad.Uniform(bar.Id, -2e3));
        var r = t.Solve();
        var rb = r.Reaction(b.Id);
        double c = Math.Cos(angle * Math.PI / 180), s = Math.Sin(angle * Math.PI / 180);
        // Составляющая реакции вдоль поверхности (ось x опоры) равна нулю.
        Close(0, rb.Rx * c + rb.Ry * s, 1e-9);
        Close(0, rb.LocalRx, 1e-9);
        Close(5e3, rb.Ry, 1e-9);   // вертикальная составляющая — половина нагрузки
    }

    [Theory]
    [InlineData(1e5)] [InlineData(1e7)] [InlineData(1e9)]
    public void SpringSupport_DeflectionIsForceOverStiffness(double k)
    {
        // Консоль на жёсткой заделке + вертикальная пружина на конце: сила делится по жёсткостям.
        double l = 3, p = 1e4, kb = 3 * EI / (l * l * l);
        var t = new TestKit();
        var a = t.N(0); var b = t.N(l);
        t.B(a, b);
        t.Model.AddSupport(Support.Fixed(a.Id));
        t.Model.AddSupport(new Support { NodeId = b.Id, SpringY = k });
        t.Case.Add(new NodalLoad(b.Id, fy: -p));
        var r = StaticAnalysis.Run(t.Model).LoadCases[0];
        Close(-p / (k + kb), r.Displacements[b.Id].Uy, 1e-8);
        Close(p * k / (k + kb), r.Reaction(b.Id).Ry, 1e-8);
    }

    [Fact]
    public void RotationalSpring_BetweenHingeAndFixed()
    {
        // Консоль с поворотной пружиной в основании: φ = M/kφ + ML/EI.
        double l = 2, m = 5e3, kr = 4e6;
        var t = new TestKit();
        var a = t.N(0); var b = t.N(l);
        t.B(a, b);
        t.Model.AddSupport(new Support { NodeId = a.Id, FixX = true, FixY = true, SpringRz = kr });
        t.Case.Add(new NodalLoad(b.Id, mz: m));
        var r = StaticAnalysis.Run(t.Model).LoadCases[0];
        Close(m / kr + m * l / EI, r.Displacements[b.Id].Rz, 1e-8);
        Close(-m, r.Reaction(a.Id).Mz, 1e-8);
    }

    // ---------- Численные крайности ----------

    [Theory]
    [InlineData(1e-6)] [InlineData(1e6)]
    public void HugeStiffnessContrast_StaysInEquilibrium(double ratio)
    {
        // Рама со стойками и ригелем, отличающимися по жёсткости в 10⁶ раз.
        var t = new TestKit();
        var stiff = t.Model.AddSection(new Section(0, "Жёсткое", A, I * ratio));
        var a = t.N(0); var b = t.N(0, 4); var c = t.N(6, 4); var d = t.N(6);
        t.B(a, b); t.Model.AddBar(b, c, t.Mat, stiff); t.B(c, d);
        t.Model.AddSupport(Support.Fixed(a.Id)); t.Model.AddSupport(Support.Fixed(d.Id));
        t.Case.Add(new NodalLoad(b.Id, fx: 1e4)).Add(BarDistributedLoad.Uniform(t.Model.Bars[1].Id, -5e3));
        t.Solve();
    }

    [Theory]
    [InlineData(1e-3)] [InlineData(1e3)]
    public void VeryShortOrLongBars_Work(double l)
    {
        var (t, a, b, bar) = SimpleBeam(l);
        t.Case.Add(new BarPointLoad(bar.Id, l / 2, fy: -1));
        var r = t.Solve();
        Close(l / 4, r.Bars[bar.Id].Evaluate(Quantity.M, l / 2), 1e-7);
    }

    [Fact]
    public void LargeModel_SolvesQuickly()
    {
        // Ферма-балка из 1000 панелей (≈ 4000 стержней), пролёт/высота = 100 — ленточный решатель должен справиться за секунды.
        var t = new TestKit();
        var bottom = new List<Node>(); var top = new List<Node>();
        for (int i = 0; i <= 1000; i++) { bottom.Add(t.N(i)); top.Add(t.N(i, 10)); }
        for (int i = 0; i < 1000; i++)
        {
            t.B(bottom[i], bottom[i + 1], true, true); t.B(top[i], top[i + 1], true, true);
            t.B(bottom[i], top[i + 1], true, true);
        }
        for (int i = 0; i <= 1000; i++) t.B(bottom[i], top[i], true, true);
        t.Model.AddSupport(Support.Pinned(bottom[0].Id)); t.Model.AddSupport(Support.Roller(bottom[^1].Id));
        foreach (var n in top) t.Case.Add(new NodalLoad(n.Id, fy: -1e3));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var all = StaticAnalysis.Run(t.Model);
        Assert.True(sw.Elapsed.TotalSeconds < 10, $"{sw.Elapsed.TotalSeconds:F1} с");
        Assert.Empty(all.Warnings);   // усилия в поясах ~10⁷ Н при реакциях ~10⁵ — невязка мерится от наибольших сил
        var r = all.LoadCases[0];
        Close(1001e3 / 2, r.Reaction(bottom[0].Id).Ry, 1e-8);
        // Усилие в нижнем поясе посередине ≈ M/h = qL²/8 (узловые силы 1 кН через 1 м).
        var mid = t.Model.Bars.First(b => b.StartNodeId == bottom[500].Id && b.EndNodeId == bottom[501].Id);
        Close(1e3 * 1000 * 1000 / 8 / 10, r.Bars[mid.Id].Evaluate(Quantity.N, 0.5), 1e-3);
    }

    [Fact]
    public void LoadAtBarEnds_EqualsNodalLoad()
    {
        var (t1, _, _, bar1) = SimpleBeam();
        t1.Case.Add(new BarPointLoad(bar1.Id, 0, fy: -1e3)).Add(new BarPointLoad(bar1.Id, 6, fy: -2e3));
        var r1 = t1.Solve();
        var (t2, a, b, _) = SimpleBeam();
        t2.Case.Add(new NodalLoad(a.Id, fy: -1e3)).Add(new NodalLoad(b.Id, fy: -2e3));
        var r2 = t2.Solve();
        Close(r2.Reaction(a.Id).Ry, r1.Reaction(a.Id).Ry);
        Close(r2.Reaction(b.Id).Ry, r1.Reaction(b.Id).Ry);
    }

    [Fact]
    public void EmptyLoadCase_GivesZeroResults()
    {
        var (t, a, _, bar) = SimpleBeam();
        var r = t.Solve();
        Assert.Equal(0, r.Reaction(a.Id).Ry);
        Assert.Equal(0, r.Bars[bar.Id].Extremes(Quantity.M).Max);
    }

    [Fact]
    public void HingeAtBothEndsOfBeam_InFrame_ZeroEndMoments()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(0, 3); var c = t.N(5, 3); var d = t.N(5);
        t.B(a, b); var beam = t.B(b, c, true, true); t.B(c, d);
        t.Model.AddSupport(Support.Fixed(a.Id)); t.Model.AddSupport(Support.Fixed(d.Id));
        t.Case.Add(BarDistributedLoad.Uniform(beam.Id, -4e3));
        var r = t.Solve();
        Close(0, r.Bars[beam.Id].Start.M, 1e-9);
        Close(0, r.Bars[beam.Id].End.M, 1e-9);
        Close(4e3 * 25 / 8, r.Bars[beam.Id].Evaluate(Quantity.M, 2.5), 1e-8);
    }

    [Fact]
    public void SplitBar_AtPointLoad_MakesNodalLoad()
    {
        var (t, _, _, bar) = SimpleBeam();
        t.Case.Add(new BarPointLoad(bar.Id, 2, fy: -3e3));
        var node = t.Model.SplitBar(bar.Id, 2);
        Assert.Contains(t.Case.Loads, l => l is NodalLoad n && n.NodeId == node.Id && n.Fy == -3e3);
    }

    [Theory]
    [InlineData(0.0)] [InlineData(6.0)] [InlineData(-1.0)]
    public void SplitBar_AtEndsOrOutside_Throws(double pos)
    {
        var (t, _, _, bar) = SimpleBeam();
        Assert.Throws<ArgumentOutOfRangeException>(() => t.Model.SplitBar(bar.Id, pos));
    }

    [Fact]
    public void SplitBar_PartialTrapezoid_KeepsResultant()
    {
        var (t, a, b, bar) = SimpleBeam();
        t.Case.Add(new BarDistributedLoad(bar.Id, -1e3, -4e3, start: 1, end: 5));
        var before = t.Solve();
        t.Model.SplitBar(bar.Id, 3);
        var after = StaticAnalysis.Run(t.Model).LoadCases[0];
        Close(before.Reaction(a.Id).Ry, after.Reaction(a.Id).Ry, 1e-9);
        Close(before.Reaction(b.Id).Ry, after.Reaction(b.Id).Ry, 1e-9);
    }
}
