using Sopromat.Core.Model;
using Sopromat.Core.Shafts;
using Xunit;

namespace Sopromat.Core.Tests;

/// <summary>
/// Справочные данные — каждая запись каталога подшипников (обозначение ↔ размеры, грузоподъёмность по сериям,
/// e·Y конических), шпонки ГОСТ 23360; свойства расчёта вала на случайных валах — равновесие реакций в обеих
/// плоскостях, зеркальная симметрия, пропорциональность нагрузке.
/// </summary>
public class CatalogAndShaftPropertyTests
{
    public static IEnumerable<object[]> AllBearings => ShaftStandards.Bearings.Select(b => new object[] { b.Designation });

    private static BearingSize Get(string designation) => ShaftStandards.Bearings.Single(b => b.Designation == designation);

    [Theory, MemberData(nameof(AllBearings))]
    public void Bearing_DesignationMatchesSizes(string designation)
    {
        var b = Get(designation);
        // Две последние цифры обозначения × 5 = d (для d ≥ 20 мм, ГОСТ 3189).
        Assert.Equal(int.Parse(designation[^2..]) * 5, b.D, 9);
        Assert.True(b.OuterD > b.D, $"{designation}: D = {b.OuterD} ≤ d = {b.D}");
        // Ширина меньше радиальной высоты — у всех, кроме игольчатых (узкое сечение, широкое кольцо).
        Assert.True(b.B > 0 && (b.Kind == BearingKind.NeedleRoller ? b.B < b.OuterD : b.B < b.OuterD - b.D), $"{designation}: B = {b.B}");
        Assert.True(b.C > 0 && b.C0 > 0, designation);
        Assert.True(b.C < 1e6 && b.C0 < 1e6, $"{designation}: C в Н, не в кН·10³");
        if (b.Kind == BearingKind.TaperedRoller)
        {
            // e = 1.5·tg α, Y = 0.4·ctg α → e·Y = 0.6: опечатка в e или Y сразу видна.
            Assert.True(Math.Abs(b.E * b.Y - 0.6) < 0.05, $"{designation}: e·Y = {b.E * b.Y:0.###}");
            Assert.InRange(b.E, 0.25, 0.5);
        }
        if (b.Kind == BearingKind.SphericalRoller) Assert.InRange(b.E, 0.15, 0.5);
    }

    [Fact]
    public void Bearings_DesignationsAreUnique() =>
        Assert.Equal(ShaftStandards.Bearings.Count, ShaftStandards.Bearings.Select(b => b.Designation).Distinct().Count());

    /// <summary>В пределах серии больше диаметр — больше наружный диаметр и не меньше грузоподъёмность.</summary>
    [Fact]
    public void Bearings_WithinSeries_GrowWithBore()
    {
        foreach (var series in ShaftStandards.Bearings.GroupBy(b => (b.Kind, b.Designation[..^2])))
        {
            var list = series.OrderBy(b => b.D).ToList();
            for (int k = 1; k < list.Count; k++)
            {
                Assert.True(list[k].OuterD > list[k - 1].OuterD, $"{list[k].Designation}: D не растёт");
                Assert.True(list[k].C >= list[k - 1].C, $"{list[k].Designation}: C = {list[k].C} < {list[k - 1].C} у {list[k - 1].Designation}");
            }
        }
    }

    /// <summary>Шариковые радиальные одного диаметра: особо лёгкая 100 &lt; лёгкая 200 &lt; средняя 300 &lt; тяжёлая 400.</summary>
    [Theory]
    [InlineData(25)] [InlineData(30)] [InlineData(40)] [InlineData(50)] [InlineData(60)] [InlineData(65)]
    public void BallSeries_HeavierCarriesMore(int d)
    {
        var balls = ShaftStandards.BearingsFor(d).Where(b => b.Kind == BearingKind.BallRadial).OrderBy(b => b.Designation[0]).ToList();
        Assert.True(balls.Count >= 3, $"d = {d}: {balls.Count}");
        for (int k = 1; k < balls.Count; k++)
        {
            Assert.True(balls[k].C > balls[k - 1].C, $"{balls[k].Designation} ≤ {balls[k - 1].Designation}");
            Assert.True(balls[k].OuterD > balls[k - 1].OuterD);
        }
    }

    public static IEnumerable<object[]> KeyDiameters => Enumerable.Range(6, 100).Select(k => new object[] { k * 2.0 });

    [Theory, MemberData(nameof(KeyDiameters))]
    public void Key_Gost23360_IsSane(double d)
    {
        var (b, h, t1) = ShaftStandards.Key(d);
        Assert.True(b > 0 && h > 0 && t1 > 0, $"⌀{d}");
        Assert.True(t1 < h, $"⌀{d}: t1 = {t1} ≥ h = {h}");
        Assert.True(b <= d / 2.5, $"⌀{d}: b = {b}");
        Assert.True(t1 < d / 4, $"⌀{d}: t1 = {t1}");
        var (b2, h2, t2) = ShaftStandards.Key(d + 2);
        Assert.True(b2 >= b && h2 >= h && t2 >= t1, $"⌀{d} → ⌀{d + 2}: шпонка уменьшилась");
    }

    // ---------- Свойства расчёта вала ----------

    /// <summary>Случайный вал: 2…6 ступеней, две опоры, нагрузки в двух плоскостях, уравновешенный момент.</summary>
    internal static Shaft RandomShaft(int seed)
    {
        var rnd = new Random(seed);
        double R(double a, double b) => a + rnd.NextDouble() * (b - a);
        var s = new Shaft
        {
            Material = new Material(1, "Сталь 45", 2e11, 355e6, 600e6, 7850),
            Design = new ShaftDesign { Speed = R(50, 2000) },
        };
        int n = 2 + rnd.Next(5);
        for (int k = 0; k < n; k++) s.Steps.Add(new ShaftStep(Math.Round(R(0.02, 0.1), 3), Math.Round(R(0.025, 0.07), 3), rnd.Next(2) == 0 ? 0.001 : 0));
        double L = s.Length;
        double a = Math.Round(R(0, L * 0.3), 3), b = Math.Round(R(L * 0.7, L), 3);
        s.Bearings.Add(new ShaftBearing { X = a, Axial = true, C = 50000, C0 = 30000, Designation = "" });
        s.Bearings.Add(new ShaftBearing { X = b, C = 50000, C0 = 30000, Designation = "" });
        double t = R(20, 400);
        s.Loads.Add(new ShaftLoad { X = R(0, L), Fv = R(-5000, 5000), Fh = R(-5000, 5000), T = t });
        s.Loads.Add(new ShaftLoad { X = R(0, L), Fv = R(-3000, 3000), Fh = R(-3000, 3000), T = -t });
        if (rnd.Next(2) == 0) s.Loads.Add(new ShaftLoad { X = R(0, L), Fv = R(-2000, 2000) });
        return s;
    }

    public static IEnumerable<object[]> ShaftSeeds => Enumerable.Range(1, 80).Select(k => new object[] { k });

    [Theory, MemberData(nameof(ShaftSeeds))]
    public void RandomShaft_ReactionsBalanceLoads_InBothPlanes(int seed)
    {
        var s = RandomShaft(seed);
        var r = ShaftAnalysis.Run(s);
        double fv = s.Loads.Sum(l => l.Fv) + r.Reactions.Sum(x => x.Rv);
        double fh = s.Loads.Sum(l => l.Fh) + r.Reactions.Sum(x => x.Rh);
        double mv = s.Loads.Sum(l => l.Fv * l.X) + r.Reactions.Sum(x => x.Rv * x.X);
        double mh = s.Loads.Sum(l => l.Fh * l.X) + r.Reactions.Sum(x => x.Rh * x.X);
        double scale = s.Loads.Sum(l => Math.Abs(l.Fv) + Math.Abs(l.Fh));
        Assert.True(Math.Abs(fv) < 1e-6 * scale && Math.Abs(fh) < 1e-6 * scale, $"seed {seed}: ΣFв = {fv}, ΣFг = {fh}");
        Assert.True(Math.Abs(mv) < 1e-6 * scale && Math.Abs(mh) < 1e-6 * scale, $"seed {seed}: ΣMв = {mv}, ΣMг = {mh}");
        Assert.All(r.Sections, x => Assert.True(double.IsFinite(x.SigmaEq) && x.SigmaEq >= 0));
    }

    /// <summary>Нагрузки ×2 — реакции ×2, номинальные напряжения ×2, запас статической прочности ÷2.</summary>
    [Theory, MemberData(nameof(ShaftSeeds))]
    public void RandomShaft_IsLinearInLoad(int seed)
    {
        var s1 = RandomShaft(seed);
        var s2 = RandomShaft(seed);
        foreach (var l in s2.Loads) { l.Fv *= 2; l.Fh *= 2; l.T *= 2; }
        var (r1, r2) = (ShaftAnalysis.Run(s1), ShaftAnalysis.Run(s2));
        for (int k = 0; k < r1.Reactions.Count; k++)
        {
            Assert.Equal(2 * r1.Reactions[k].Rv, r2.Reactions[k].Rv, 6);
            Assert.Equal(2 * r1.Reactions[k].Rh, r2.Reactions[k].Rh, 6);
        }
        for (int k = 0; k < r1.Sections.Count; k++)
            Assert.True(Math.Abs(2 * r1.Sections[k].SigmaEq - r2.Sections[k].SigmaEq) < 1e-6 * (1 + r2.Sections[k].SigmaEq), $"seed {seed}: сечение {k}");
    }

    /// <summary>Вертикальная и горизонтальная плоскости независимы: перестановка Fв ↔ Fг переставляет реакции.</summary>
    [Theory, MemberData(nameof(ShaftSeeds))]
    public void RandomShaft_PlanesAreSymmetric(int seed)
    {
        var s1 = RandomShaft(seed);
        var s2 = RandomShaft(seed);
        foreach (var l in s2.Loads) (l.Fv, l.Fh) = (l.Fh, l.Fv);
        var (r1, r2) = (ShaftAnalysis.Run(s1), ShaftAnalysis.Run(s2));
        for (int k = 0; k < r1.Reactions.Count; k++)
        {
            Assert.Equal(r1.Reactions[k].Rv, r2.Reactions[k].Rh, 6);
            Assert.Equal(r1.Reactions[k].Rh, r2.Reactions[k].Rv, 6);
            Assert.Equal(r1.Reactions[k].R, r2.Reactions[k].R, 6);
        }
        Assert.Equal(r1.Critical?.S ?? double.NaN, r2.Critical?.S ?? double.NaN, 6);
    }

    /// <summary>
    /// Нагрузка в сотых долях миллиметра от подшипника — короткий элемент с жёсткостью ~10²⁰: вал неизменяем
    /// и должен считаться (порог вырожденности сравнивает ведущий элемент со своей диагональю, а не со всей системой).
    /// </summary>
    [Theory]
    [InlineData(1e-5)] [InlineData(1e-6)] [InlineData(3e-8)]
    public void LoadAlmostOnBearing_IsSolved(double gap)
    {
        var s = new Shaft
        {
            Material = new Material(1, "Сталь 45", 2e11, 355e6, 600e6, 7850),
            Steps = { new ShaftStep(0.1, 0.04), new ShaftStep(0.12, 0.05) },
            Bearings = { new ShaftBearing { X = 0.057, Axial = true, C = 50000, C0 = 30000 }, new ShaftBearing { X = 0.189, C = 50000, C0 = 30000 } },
            Loads = { new ShaftLoad { X = 0.057 - gap, Fv = -3000, T = 100 }, new ShaftLoad { X = 0.12, Fh = 2000, T = -100 } },
            Design = new ShaftDesign { Speed = 500 },
        };
        var r = ShaftAnalysis.Run(s);
        // Элемент длиной до 30 нм: равновесие — с точностью округления (~10⁻⁶ относительно).
        Assert.True(Math.Abs(3000 - r.Reactions.Sum(x => x.Rv)) < 1e-5 * 3000);
        Assert.True(Math.Abs(-2000 - r.Reactions.Sum(x => x.Rh)) < 1e-5 * 2000);
    }
}
