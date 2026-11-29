using Sopromat.Core.Analysis;
using Sopromat.Core.Model;
using Sopromat.Core.Results;
using Xunit;

namespace Sopromat.Core.Tests;

/// <summary>
/// Свойства решателя на случайных рамах и фермах (сотни схем с шарнирами, наклонными опорами, нагрузками в глобальных
/// и местных осях, трапециевидными на участке, «на проекцию»): равновесие, посчитанное независимо от решателя;
/// суперпозиция в сочетаниях; неизменность перемещений при разбиении стержня узлом; зеркальная симметрия.
/// Изменяемые системы должны отвергаться, а не давать неуравновешенный «ответ».
/// </summary>
public class SolverPropertyTests
{
    /// <summary>Случайная схема: 2…7 узлов, дерево стержней и лишние связи, 1…3 опоры, два загружения и сочетание.</summary>
    internal static StructuralModel RandomFrame(int seed)
    {
        var rnd = new Random(seed);
        double R(double a, double b) => a + rnd.NextDouble() * (b - a);
        var m = new StructuralModel();
        m.Materials.Add(new Material { Id = 1, Name = "Сталь", E = 2e11, YieldStrength = 245e6, Density = 7850 });
        m.Sections.Add(new Section { Id = 1, Name = "Л", A = 0.004, I = 2e-5, W = 2e-4 });
        m.Sections.Add(new Section { Id = 2, Name = "Т", A = 0.01, I = 8e-5, W = 5e-4 });
        int nn = 2 + rnd.Next(6);
        for (int i = 1; i <= nn; i++) m.Nodes.Add(new Node { Id = i, X = Math.Round(R(0, 8), 1), Y = Math.Round(R(0, 6), 1) });
        int bid = 1;
        var pairs = new HashSet<(int, int)>();
        void AddBar(int a, int b)
        {
            if (a == b || !pairs.Add((Math.Min(a, b), Math.Max(a, b)))) return;
            var na = m.Nodes[a - 1]; var nb = m.Nodes[b - 1];
            if (Math.Abs(na.X - nb.X) + Math.Abs(na.Y - nb.Y) < 0.2) return;
            m.Bars.Add(new Bar { Id = bid++, StartNodeId = a, EndNodeId = b, MaterialId = 1, SectionId = 1 + rnd.Next(2), StartHinge = rnd.Next(6) == 0, EndHinge = rnd.Next(6) == 0 });
        }
        for (int i = 2; i <= nn; i++) AddBar(i, 1 + rnd.Next(i - 1));
        for (int k = 0; k < rnd.Next(3); k++) AddBar(1 + rnd.Next(nn), 1 + rnd.Next(nn));
        foreach (int s in Enumerable.Range(1, nn).OrderBy(_ => rnd.Next()).Take(1 + rnd.Next(Math.Min(3, nn))))
            m.Supports.Add(new Support { NodeId = s, FixX = rnd.Next(4) != 0, FixY = rnd.Next(5) != 0, FixRz = rnd.Next(3) == 0, Angle = rnd.Next(5) == 0 ? Math.Round(R(-60, 60)) : 0 });
        for (int c = 1; c <= 2; c++)
        {
            var lc = new LoadCase { Id = c, Name = c == 1 ? "A" : "B" };
            for (int k = 0; k < 1 + rnd.Next(4) && m.Bars.Count > 0; k++)
            {
                var bar = m.Bars[rnd.Next(m.Bars.Count)];
                double L = Length(m, bar);
                switch (rnd.Next(3))
                {
                    case 0: lc.Loads.Add(new NodalLoad { NodeId = 1 + rnd.Next(nn), Fx = R(-1e4, 1e4), Fy = R(-1e4, 1e4), Mz = rnd.Next(3) == 0 ? R(-5e3, 5e3) : 0 }); break;
                    case 1: lc.Loads.Add(new BarPointLoad(bar.Id, R(0, L), R(-1e4, 1e4), R(-1e4, 1e4), rnd.Next(3) == 0 ? R(-5e3, 5e3) : 0, rnd.Next(2) == 0 ? LoadAxes.Global : LoadAxes.Local)); break;
                    default:
                        double s0 = rnd.Next(2) == 0 ? 0 : R(0, L * 0.6);
                        double? e0 = rnd.Next(2) == 0 ? null : R(s0 + 0.05 * L, L);
                        lc.Loads.Add(new BarDistributedLoad { BarId = bar.Id, Start = s0, End = e0, Q1 = R(-5e3, 5e3), Q2 = R(-5e3, 5e3), Direction = (LoadDirection)rnd.Next(4), Projected = rnd.Next(3) == 0 });
                        break;
                }
            }
            m.LoadCases.Add(lc);
        }
        m.Combinations.Add(new LoadCombination { Id = 1, Name = "1.2A − 0.7B", Terms = { new CombinationTerm { LoadCaseId = 1, Factor = 1.2 }, new CombinationTerm { LoadCaseId = 2, Factor = -0.7 } } });
        return m;
    }

    private static double Length(StructuralModel m, Bar b)
    {
        var a = m.Nodes.First(n => n.Id == b.StartNodeId); var e = m.Nodes.First(n => n.Id == b.EndNodeId);
        return Math.Sqrt(Math.Pow(e.X - a.X, 2) + Math.Pow(e.Y - a.Y, 2));
    }

    /// <summary>Решение или null, если схема отвергнута (изменяема или с ошибкой ввода) — это допустимый исход.</summary>
    private static AnalysisResult? TrySolve(StructuralModel m)
    {
        try { return StaticAnalysis.Run(m); }
        catch (Exception ex) when (ex is MechanismException or ModelValidationException) { return null; }
    }

    /// <summary>ΣFx, ΣFy, ΣM (относительно начала координат) нагрузок и реакций — своим счётом, а не решателя; и масштаб сил.</summary>
    internal static (double fx, double fy, double mz, double scale) Balance(StructuralModel m, LoadCase c, LoadCaseResult r)
    {
        double fx = 0, fy = 0, mz = 0, scale = 1;
        void F(double x, double y, double px, double py) { fx += px; fy += py; mz += x * py - y * px; scale = Math.Max(scale, Math.Abs(px) + Math.Abs(py)); }
        Node Nd(int id) => m.Nodes.First(n => n.Id == id);
        foreach (var l in c.Loads)
        {
            switch (l)
            {
                case NodalLoad p: F(Nd(p.NodeId).X, Nd(p.NodeId).Y, p.Fx, p.Fy); mz += p.Mz; break;
                case BarPointLoad p:
                {
                    var bar = m.Bars.First(b => b.Id == p.BarId); var a = Nd(bar.StartNodeId); var e = Nd(bar.EndNodeId);
                    double L = Length(m, bar), cs = (e.X - a.X) / L, sn = (e.Y - a.Y) / L;
                    double gx = p.Axes == LoadAxes.Global ? p.Fx : p.Fx * cs - p.Fy * sn;
                    double gy = p.Axes == LoadAxes.Global ? p.Fy : p.Fx * sn + p.Fy * cs;
                    F(a.X + cs * p.Position, a.Y + sn * p.Position, gx, gy); mz += p.Mz;
                    break;
                }
                case BarDistributedLoad d:
                {
                    var bar = m.Bars.First(b => b.Id == d.BarId); var a = Nd(bar.StartNodeId); var e = Nd(bar.EndNodeId);
                    double L = Length(m, bar), cs = (e.X - a.X) / L, sn = (e.Y - a.Y) / L, s0 = d.Start, s1 = d.End ?? L;
                    var (ux, uy) = d.Direction switch { LoadDirection.GlobalX => (1.0, 0.0), LoadDirection.GlobalY => (0.0, 1.0), LoadDirection.LocalX => (cs, sn), _ => (-sn, cs) };
                    double pf = !d.Projected ? 1 : d.Direction == LoadDirection.GlobalY ? Math.Abs(cs) : d.Direction == LoadDirection.GlobalX ? Math.Abs(sn) : 1;
                    const int N = 400;   // средние прямоугольники: для линейной нагрузки сила точна, момент — с ошибкой ~1/N²
                    double h = (s1 - s0) / N;
                    for (int k = 0; k < N; k++)
                    {
                        double s = s0 + (k + 0.5) * h, q = d.Q1 + (d.Q2 - d.Q1) * (s - s0) / (s1 - s0);
                        F(a.X + cs * s, a.Y + sn * s, q * pf * ux * h, q * pf * uy * h);
                    }
                    break;
                }
            }
        }
        foreach (var re in r.Reactions) { F(Nd(re.NodeId).X, Nd(re.NodeId).Y, re.Rx, re.Ry); mz += re.Mz; }
        return (fx, fy, mz, scale);
    }

    public static IEnumerable<object[]> Seeds(int from, int count) => Enumerable.Range(from, count).Select(s => new object[] { s });
    public static IEnumerable<object[]> EquilibriumSeeds => Seeds(1, 150);
    public static IEnumerable<object[]> SplitSeeds => Seeds(1001, 80);
    public static IEnumerable<object[]> MirrorSeeds => Seeds(2001, 80);

    [Theory, MemberData(nameof(EquilibriumSeeds))]
    public void RandomFrame_ReactionsBalanceLoads_AndCombinationIsSuperposition(int seed)
    {
        var m = RandomFrame(seed);
        if (TrySolve(m) is not { } res) return;
        foreach (var c in m.LoadCases)
        {
            var (fx, fy, mz, scale) = Balance(m, c, res.LoadCase(c.Id));
            Assert.True(Math.Abs(fx) < 1e-6 * scale * 10 && Math.Abs(fy) < 1e-6 * scale * 10, $"seed {seed}, «{c.Name}»: ΣFx = {fx}, ΣFy = {fy}");
            Assert.True(Math.Abs(mz) < 1e-3 * scale, $"seed {seed}, «{c.Name}»: ΣM = {mz}");
        }
        var comb = res.Combination(1);
        var (a, b) = (res.LoadCase(1), res.LoadCase(2));
        foreach (var (id, d) in comb.Displacements)
        {
            Assert.Equal(1.2 * a.Displacements[id].Ux - 0.7 * b.Displacements[id].Ux, d.Ux, 9);
            Assert.Equal(1.2 * a.Displacements[id].Uy - 0.7 * b.Displacements[id].Uy, d.Uy, 9);
            Assert.Equal(1.2 * a.Displacements[id].Rz - 0.7 * b.Displacements[id].Rz, d.Rz, 9);
        }
        foreach (var (id, br) in comb.Bars)
            foreach (double t in new[] { 0, 0.31, 0.5, 1.0 })
            {
                double x = t * br.Length;
                foreach (var q in new[] { Quantity.N, Quantity.Q, Quantity.M })
                {
                    double expected = 1.2 * a.Bars[id].Evaluate(q, x) - 0.7 * b.Bars[id].Evaluate(q, x);
                    Assert.True(Math.Abs(expected - br.Evaluate(q, x)) < 1e-6 * (1 + Math.Abs(expected)) + 1e-4, $"seed {seed}, стержень {id}, {q}({x:0.##})");
                }
            }
        foreach (var r in res.All)
            Assert.All(r.Displacements.Values, d => Assert.True(double.IsFinite(d.Ux) && double.IsFinite(d.Uy) && double.IsFinite(d.Rz)));
    }

    /// <summary>Узел в середине стержня (нагрузки стержня делятся между половинами) не меняет перемещения узлов схемы.</summary>
    [Theory, MemberData(nameof(SplitSeeds))]
    public void SplittingBar_KeepsNodeDisplacements(int seed)
    {
        var m = RandomFrame(seed);
        if (m.Bars.Count == 0 || TrySolve(m) is not { } before) return;
        var bar = m.Bars[seed % m.Bars.Count];
        double L = Length(m, bar), half = L / 2;
        var a = m.Nodes.First(n => n.Id == bar.StartNodeId); var e = m.Nodes.First(n => n.Id == bar.EndNodeId);
        var mid = new Node { Id = m.Nodes.Max(n => n.Id) + 1, X = (a.X + e.X) / 2, Y = (a.Y + e.Y) / 2 };
        m.Nodes.Add(mid);
        var second = new Bar { Id = m.Bars.Max(b => b.Id) + 1, StartNodeId = mid.Id, EndNodeId = bar.EndNodeId, MaterialId = bar.MaterialId, SectionId = bar.SectionId, EndHinge = bar.EndHinge };
        bar.EndNodeId = mid.Id; bar.EndHinge = false;
        m.Bars.Add(second);
        foreach (var c in m.LoadCases)
        {
            var moved = new List<Load>();
            foreach (var l in c.Loads.ToList())
            {
                if (l is BarPointLoad p && p.BarId == bar.Id && p.Position > half)
                {
                    c.Loads.Remove(p);
                    moved.Add(new BarPointLoad(second.Id, p.Position - half, p.Fx, p.Fy, p.Mz, p.Axes));
                }
                else if (l is BarDistributedLoad d && d.BarId == bar.Id)
                {
                    double s0 = d.Start, s1 = d.End ?? L;
                    double Q(double s) => d.Q1 + (d.Q2 - d.Q1) * (s - s0) / (s1 - s0);
                    if (s0 >= half) { c.Loads.Remove(d); moved.Add(new BarDistributedLoad { BarId = second.Id, Start = s0 - half, End = s1 - half, Q1 = d.Q1, Q2 = d.Q2, Direction = d.Direction, Projected = d.Projected }); }
                    else if (s1 > half)
                    {
                        c.Loads.Remove(d);
                        moved.Add(new BarDistributedLoad { BarId = bar.Id, Start = s0, End = half, Q1 = d.Q1, Q2 = Q(half), Direction = d.Direction, Projected = d.Projected });
                        moved.Add(new BarDistributedLoad { BarId = second.Id, Start = 0, End = s1 - half, Q1 = Q(half), Q2 = d.Q2, Direction = d.Direction, Projected = d.Projected });
                    }
                    else d.End = s1;
                }
            }
            c.Loads.AddRange(moved);
        }
        var after = StaticAnalysis.Run(m);
        foreach (var c in m.LoadCases)
            foreach (var (id, d0) in before.LoadCase(c.Id).Displacements)
            {
                var d1 = after.LoadCase(c.Id).Displacements[id];
                double scale = 1e-9 + Math.Abs(d0.Ux) + Math.Abs(d0.Uy);
                Assert.True(Math.Abs(d0.Ux - d1.Ux) < 1e-6 * scale && Math.Abs(d0.Uy - d1.Uy) < 1e-6 * scale, $"seed {seed}, узел {id}: ({d0.Ux}, {d0.Uy}) → ({d1.Ux}, {d1.Uy})");
            }
    }

    /// <summary>Зеркальная схема (x → −x) даёт зеркальный ответ: Ux и Rz меняют знак, Uy и реакция Ry — нет.</summary>
    [Theory, MemberData(nameof(MirrorSeeds))]
    public void MirroredFrame_GivesMirroredAnswer(int seed)
    {
        var m = RandomFrame(seed);
        if (TrySolve(m) is not { } res) return;
        var w = RandomFrame(seed);
        foreach (var n in w.Nodes) n.X = -n.X;
        foreach (var s in w.Supports) s.Angle = -s.Angle;
        foreach (var c in w.LoadCases)
            foreach (var l in c.Loads)
                switch (l)
                {
                    case NodalLoad p: p.Fx = -p.Fx; p.Mz = -p.Mz; break;
                    case BarPointLoad p when p.Axes == LoadAxes.Global: p.Fx = -p.Fx; p.Mz = -p.Mz; break;
                    case BarPointLoad p: p.Fy = -p.Fy; p.Mz = -p.Mz; break;   // местная ось y зеркального стержня — противоположна
                    case BarDistributedLoad d when d.Direction is LoadDirection.GlobalX or LoadDirection.LocalY: d.Q1 = -d.Q1; d.Q2 = -d.Q2; break;
                }
        var mir = StaticAnalysis.Run(w);
        foreach (var c in m.LoadCases)
            foreach (var (id, d) in res.LoadCase(c.Id).Displacements)
            {
                var q = mir.LoadCase(c.Id).Displacements[id];
                double s = 1e-9 + Math.Abs(d.Ux) + Math.Abs(d.Uy);
                Assert.True(Math.Abs(d.Ux + q.Ux) < 1e-7 * s && Math.Abs(d.Uy - q.Uy) < 1e-7 * s, $"seed {seed}, узел {id}");
                Assert.True(Math.Abs(d.Rz + q.Rz) < 1e-7 * (1e-9 + Math.Abs(d.Rz)) + 1e-12, $"seed {seed}, узел {id}: Rz");
            }
    }

    public static IEnumerable<object[]> StabilitySeeds => Seeds(3001, 60);

    /// <summary>
    /// Устойчивость: удвоение всех нагрузок вдвое уменьшает критический множитель, зеркальная схема даёт тот же
    /// множитель; множитель — конечное положительное число или null (нет сжатых стержней).
    /// </summary>
    [Theory, MemberData(nameof(StabilitySeeds))]
    public void Stability_ScalesWithLoad_AndIsMirrorInvariant(int seed)
    {
        var m = RandomFrame(seed);
        if (TrySolve(m) is not { } lin) return;
        var st = StabilityAnalysis.Run(m, lin);
        var m2 = RandomFrame(seed);
        foreach (var c in m2.LoadCases) c.Loads = c.Loads.Select(l => l.Scaled(2)).ToList();
        var st2 = StabilityAnalysis.Run(m2, StaticAnalysis.Run(m2));
        var w = RandomFrame(seed);
        foreach (var n in w.Nodes) n.X = -n.X;
        foreach (var s in w.Supports) s.Angle = -s.Angle;
        foreach (var c in w.LoadCases)
            foreach (var l in c.Loads)
                switch (l)
                {
                    case NodalLoad p: p.Fx = -p.Fx; p.Mz = -p.Mz; break;
                    case BarPointLoad p when p.Axes == LoadAxes.Global: p.Fx = -p.Fx; p.Mz = -p.Mz; break;
                    case BarPointLoad p: p.Fy = -p.Fy; p.Mz = -p.Mz; break;
                    case BarDistributedLoad d when d.Direction is LoadDirection.GlobalX or LoadDirection.LocalY: d.Q1 = -d.Q1; d.Q2 = -d.Q2; break;
                }
        var stw = StabilityAnalysis.Run(w, StaticAnalysis.Run(w));
        for (int i = 0; i < st.Count; i++)
        {
            Assert.Equal(st[i].CriticalFactor is null, st2[i].CriticalFactor is null);
            Assert.Equal(st[i].CriticalFactor is null, stw[i].CriticalFactor is null);
            if (st[i].CriticalFactor is not { } f) continue;
            Assert.True(double.IsFinite(f) && f > 0, $"seed {seed}: λ = {f}");
            Assert.True(Math.Abs(st2[i].CriticalFactor!.Value - f / 2) < 1e-6 * f, $"seed {seed}: λ(2P) = {st2[i].CriticalFactor} ≠ {f / 2}");
            Assert.True(Math.Abs(stw[i].CriticalFactor!.Value - f) < 1e-6 * f, $"seed {seed}: зеркальная λ = {stw[i].CriticalFactor} ≠ {f}");
        }
    }

    /// <summary>Генератор действительно даёт рабочие схемы: проверки свойств выше не проходят «вхолостую».</summary>
    [Fact]
    public void RandomFrames_AreMostlySolvable_AndOftenHaveCompression()
    {
        int solved = 0, buckling = 0;
        foreach (int seed in Enumerable.Range(1, 150))
        {
            var m = RandomFrame(seed);
            if (TrySolve(m) is not { } lin) continue;
            solved++;
            if (StabilityAnalysis.Run(m, lin).Any(r => r.CriticalFactor is not null)) buckling++;
        }
        Assert.True(solved >= 50, $"решено {solved} из 150");
        Assert.True(buckling >= 25, $"с потерей устойчивости {buckling}");
    }

    // ---------- Изменяемые системы, которые раньше проходили разложение ----------

    /// <summary>
    /// Два жёстких диска, связанных одним шарнирным стержнем: 5 связей на 6 степеней свободы. Ведущий элемент был
    /// 6·10⁻¹¹ от диагонали (порог 10⁻¹¹) — решатель выдавал реакции 100 кН на нагрузку 10 кН.
    /// </summary>
    [Fact]
    public void TwoDisksOnOneLink_IsMechanism()
    {
        var m = RandomFrame(1);
        m.Nodes.Clear(); m.Bars.Clear(); m.Supports.Clear();
        foreach (var lc in m.LoadCases) lc.Loads.Clear();
        (double x, double y)[] xy = { (1.9, 1.5), (6.8, 4.2), (6.4, 0.2), (0.7, 4.6), (1.5, 3.4) };
        for (int i = 0; i < xy.Length; i++) m.Nodes.Add(new Node { Id = i + 1, X = xy[i].x, Y = xy[i].y });
        m.Bars.Add(new Bar { Id = 1, StartNodeId = 2, EndNodeId = 1, MaterialId = 1, SectionId = 1 });
        m.Bars.Add(new Bar { Id = 2, StartNodeId = 3, EndNodeId = 1, MaterialId = 1, SectionId = 2 });
        m.Bars.Add(new Bar { Id = 3, StartNodeId = 4, EndNodeId = 3, MaterialId = 1, SectionId = 2, StartHinge = true, EndHinge = true });
        m.Bars.Add(new Bar { Id = 4, StartNodeId = 5, EndNodeId = 4, MaterialId = 1, SectionId = 1 });
        m.Supports.Add(new Support { NodeId = 3, FixY = true });
        m.Supports.Add(new Support { NodeId = 1, FixY = true, Angle = -8 });
        m.Supports.Add(new Support { NodeId = 5, FixX = true, FixY = true });
        m.LoadCases[0].Loads.Add(new NodalLoad { NodeId = 1, Fx = -1855.6, Fy = 1283.4 });
        Assert.Throws<MechanismException>(() => StaticAnalysis.Run(m));
    }

    /// <summary>
    /// Узел на одном стержне с шарнирами по концам и поперечная сила в нём: жёсткость поперёк стержня после
    /// конденсации была шумом округления, а не нулём, — «решение» не уравновешивало момент.
    /// </summary>
    [Theory]
    [InlineData(0.0)] [InlineData(30.0)] [InlineData(90.0)] [InlineData(137.0)]
    public void NodeHangingOnPinnedBar_IsMechanism(double angleDeg)
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(4);
        double r = angleDeg * Math.PI / 180;
        var c = t.N(4 + 3 * Math.Cos(r), 3 * Math.Sin(r));
        t.B(a, b);
        t.B(b, c, startHinge: true, endHinge: true);
        t.Model.AddSupport(Support.Fixed(a.Id));
        t.Case.Add(new NodalLoad(c.Id, fx: -3 * Math.Sin(r) * 1000, fy: 3 * Math.Cos(r) * 1000));   // поперёк стержня
        Assert.Throws<MechanismException>(() => StaticAnalysis.Run(t.Model));
    }

    /// <summary>
    /// Схема из случайной проверки: узел 5 висит на горизонтальном стержне с двумя шарнирами, в нём сила поперёк.
    /// Раньше силы сходились, а невязка момента была 26 кН·м — решатель не замечал изменяемости.
    /// </summary>
    [Fact]
    public void HangingNodeInFrame_FromRandomCheck_IsMechanism()
    {
        var m = RandomFrame(1);
        m.Nodes.Clear(); m.Bars.Clear(); m.Supports.Clear();
        foreach (var lc in m.LoadCases) lc.Loads.Clear();
        (double x, double y)[] xy = { (1.1, 2.3), (4.5, 1.3), (3.4, 2), (3.4, 5.2), (4.4, 2.3), (3.3, 0.1) };
        for (int i = 0; i < xy.Length; i++) m.Nodes.Add(new Node { Id = i + 1, X = xy[i].x, Y = xy[i].y });
        void B(int id, int a, int b, int sec, bool h1 = false, bool h2 = false) =>
            m.Bars.Add(new Bar { Id = id, StartNodeId = a, EndNodeId = b, MaterialId = 1, SectionId = sec, StartHinge = h1, EndHinge = h2 });
        B(1, 2, 1, 2); B(2, 3, 2, 2, h2: true); B(3, 4, 3, 1); B(4, 5, 1, 2, true, true); B(5, 6, 1, 1); B(6, 6, 3, 1);
        m.Supports.Add(new Support { NodeId = 2, FixY = true });
        m.Supports.Add(new Support { NodeId = 4, FixX = true, FixY = true, Angle = -59 });
        m.Supports.Add(new Support { NodeId = 3, FixX = true, FixY = true, FixRz = true });
        m.LoadCases[0].Loads.Add(new NodalLoad { NodeId = 5, Fx = -758.98, Fy = 7861.45 });
        var ex = Assert.Throws<MechanismException>(() => StaticAnalysis.Run(m));
        Assert.Contains("изменяем", ex.Message);
    }

    /// <summary>Висящий узел изменяем и при силе вдоль стержня: механизм — свойство схемы, а не нагрузки.</summary>
    [Fact]
    public void NodeHangingOnPinnedBar_EvenWithoutTransverseLoad_IsMechanism()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(4); var c = t.N(7);
        t.B(a, b);
        t.B(b, c, startHinge: true, endHinge: true);
        t.Model.AddSupport(Support.Fixed(a.Id));
        t.Case.Add(new NodalLoad(c.Id, fx: 1000));
        Assert.Throws<MechanismException>(() => StaticAnalysis.Run(t.Model));
    }

    /// <summary>Ферма с висящим узлом, подпёртым вторым стержнем, — неизменяема и решается точно.</summary>
    [Fact]
    public void TriangleTruss_StillSolves()
    {
        var t = new TestKit();
        var a = t.N(0); var b = t.N(4); var c = t.N(2, 2);
        t.B(a, b, true, true); t.B(a, c, true, true); t.B(b, c, true, true);
        t.Model.AddSupport(Support.Pinned(a.Id)); t.Model.AddSupport(Support.Roller(b.Id));
        t.Case.Add(new NodalLoad(c.Id, fy: -10000));
        var r = t.Solve();
        Close(5000, r.Reaction(a.Id).Ry);
        Close(5000, r.Reaction(b.Id).Ry);
    }

    private static void Close(double e, double a) => TestKit.Close(e, a, 1e-8);
}
