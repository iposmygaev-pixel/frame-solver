using Sopromat.Core.Machine;
using Xunit;

namespace Sopromat.Core.Tests;

/// <summary>
/// Проектировочный расчёт передач по сетке исходных данных (передаточное число × момент × материал × вид зуба):
/// то, что обязан выполнять любой подбор — передача проходит, фактическое u отличается от заданного не больше
/// допускаемого, межосевое расстояние из стандартного ряда, силы согласованы с моментом и геометрией, нет подрезания.
/// </summary>
public class GearGridTests
{
    private static readonly double[] Ratios = { 1.6, 2.5, 3.15, 4, 5, 6.3 };
    private static readonly double[] Torques = { 25, 150, 800 };

    public static IEnumerable<object[]> CylindricalGrid() =>
        from u in Ratios from t in Torques from helical in new[] { false, true } from hard in new[] { false, true }
        select new object[] { u, t, helical, hard };

    [Theory, MemberData(nameof(CylindricalGrid))]
    public void Cylindrical_DesignIsConsistent(double u, double t, bool helical, bool hard)
    {
        var mat = hard ? new GearMaterial(GearTreatment.Hardening, 48) : new GearMaterial(GearTreatment.Improvement, 280);
        var wheel = hard ? new GearMaterial(GearTreatment.Hardening, 45) : new GearMaterial(GearTreatment.Improvement, 250);
        var g = Gears.Run(new GearInput { T1 = t, N1 = 960, U = u, Pinion = mat, Wheel = wheel, Beta = helical ? 12 : 0 });
        string at = $"u = {u}, T = {t}, {(helical ? "косозубая" : "прямозубая")}, {(hard ? "закалка" : "улучшение")}";
        Assert.True(g.Designed, at);
        Assert.True(g.Ok, $"{at}: σH {g.SigmaH:0}/{g.AllowH:0}, σF {g.SigmaF1:0}/{g.AllowF1:0}, {g.SigmaF2:0}/{g.AllowF2:0}");
        Assert.Contains(g.Aw, Gears.CentreDistances);
        Assert.Contains(g.Module, Gears.Modules);
        Assert.True(Math.Abs(g.U - u) / u <= 0.04, $"{at}: u факт. {g.U:0.###}");                 // ГОСТ 2185: ±4 %
        Assert.Equal((double)g.Z2 / g.Z1, g.U, 9);
        double cosB = Math.Cos(g.Beta * Math.PI / 180);
        Assert.Equal(g.Module * g.Z1 / cosB, g.D1, 6);
        Assert.Equal(g.Module * g.Z2 / cosB, g.D2, 6);
        Assert.Equal(2000 * t / g.D1, g.Ft, 6);                                                     // Ft = 2T1/d1
        double dw1 = 2 * g.Aw / (g.U + 1);
        Assert.Equal(2000 * t / dw1 * Math.Tan(g.AlphaTw * Math.PI / 180), g.Fr, 6);               // Fr = 2T/dw1·tg αtw
        Assert.Equal(g.Ft * Math.Tan(g.Beta * Math.PI / 180), g.Fa, 6);
        if (!helical) Assert.Equal(0, g.Fa, 9);
        else Assert.InRange(g.Beta, 8, 20);
        // Без подрезания: z1 ≥ 17·cos³β, либо положительное смещение не меньше нужного.
        double zv1 = g.Z1 / Math.Pow(cosB, 3);
        Assert.True(zv1 >= 17 - 1e-9 || g.X1 >= Gears.MinShift(zv1) - 1e-9, $"{at}: z1 = {g.Z1}, x1 = {g.X1}");
        Assert.True(g.B1 >= g.B2, at);
        Assert.True(g.EpsAlpha > 1.1, $"{at}: εα = {g.EpsAlpha}");
        Assert.True(g.Da1 > g.D1 && g.Df1 < g.D1 && g.Da2 > g.D2 && g.Df2 < g.D2, at);
    }

    public static IEnumerable<object[]> BevelGrid() =>
        from u in new[] { 1.0, 1.6, 2.5, 3.15, 4, 5 } from t in Torques select new object[] { u, t };

    [Theory, MemberData(nameof(BevelGrid))]
    public void Bevel_DesignIsConsistent(double u, double t)
    {
        var b = BevelGears.Run(new BevelInput { T1 = t, N1 = 960, U = u });
        string at = $"u = {u}, T = {t}";
        // Предел ряда ГОСТ 12289 (de2 ≤ 630 мм): дальше — отказ с объяснением, а не «проходит».
        if (!b.Ok) { Assert.Equal(BevelGears.De2Series[^1], b.De2); Assert.Contains(b.Notes, n => n.Contains("недостаточно")); return; }
        Assert.True(Math.Abs(b.U - u) / u <= 0.04, $"{at}: u факт. {b.U}");
        Assert.Equal(90, b.Delta1 + b.Delta2, 9);                                                   // Σ = 90°
        Assert.Equal(Math.Atan(b.U) * 180 / Math.PI, b.Delta2, 9);
        Assert.Equal(b.Me * b.Z2, b.De2, 6);
        Assert.Contains(b.De2, BevelGears.De2Series);
        Assert.Equal(0.5 * b.Me * Math.Sqrt(b.Z1 * b.Z1 + b.Z2 * b.Z2), b.Re, 6);
        Assert.True(b.B <= 0.3 * b.Re + 1, $"{at}: b = {b.B}, Re = {b.Re}");                       // Kbe ≤ 0.3
        Assert.Equal(2000 * t / b.Dm1, b.Ft, 6);
        double tan20 = Math.Tan(20 * Math.PI / 180), d1 = b.Delta1 * Math.PI / 180;
        Assert.Equal(b.Ft * tan20 * Math.Cos(d1), b.Fr1, 6);
        Assert.Equal(b.Ft * tan20 * Math.Sin(d1), b.Fa1, 6);
        Assert.True(b.Dm1 < b.De1, at);
    }

    public static IEnumerable<object[]> WormGrid() =>
        from u in new[] { 10.0, 16, 25, 31.5, 40, 50 } from t in new[] { 10.0, 40, 120 }
        from mat in new[] { WormWheelMaterial.TinBronze, WormWheelMaterial.AluminiumBronze }
        select new object[] { u, t, mat };

    [Theory, MemberData(nameof(WormGrid))]
    public void Worm_DesignIsConsistent(double u, double t, WormWheelMaterial mat)
    {
        var w = WormGears.Run(new WormInput { T1 = t, N1 = 1450, U = u, Material = mat });
        string at = $"u = {u}, T = {t}, {mat}";
        // Безоловянная бронза при скольжении > 8 м/с не годится — допустим отказ, но с советом взять оловянную.
        if (mat == WormWheelMaterial.AluminiumBronze && w.Vs > 8 && !w.Ok) Assert.Contains(w.Notes, n => n.Contains("оловянную"));
        else Assert.True(w.Ok, $"{at}: σH {w.SigmaH:0}/{w.AllowH:0}, σF {w.SigmaF:0}/{w.AllowF:0}");
        Assert.Contains(w.Aw, WormGears.CentreDistances);
        Assert.Contains(w.Module, WormGears.Modules);
        Assert.InRange(w.X, -1, 1);
        Assert.Equal(0.5 * w.Module * (w.Q + w.Z2 + 2 * w.X), w.Aw, 6);                           // aw = 0.5·m·(q + z2 + 2x)
        Assert.True(Math.Abs(w.U - u) / u <= 0.04 + 1e-9, $"{at}: u факт. {w.U}");
        Assert.Equal(WormGears.Starts(u), w.Z1);
        Assert.Equal(w.Q * w.Module, w.D1, 9);
        Assert.Equal(w.Z2 * w.Module, w.D2, 9);
        Assert.InRange(w.Efficiency, 0.5, 0.95);
        Assert.Equal(t * w.U * w.Efficiency, w.T2, 6);
        Assert.Equal(2000 * t / w.D1, w.Ft1, 6);                                                   // Ft1 = Fa2
        Assert.Equal(2000 * w.T2 / w.D2, w.Ft2, 6);                                                // Ft2 = Fa1
        Assert.Equal(w.Ft2 * Math.Tan(20 * Math.PI / 180), w.Fr, 6);
        Assert.Equal(Math.Atan(w.Z1 / w.Q) * 180 / Math.PI, w.Gamma, 9);
        Assert.True(w.HeatLoss > 0, at);
        Assert.True(w.Z2 >= 28, $"{at}: z2 = {w.Z2}");                                             // без подрезания колеса
    }

    /// <summary>Больше момент — не меньше межосевое расстояние (монотонность подбора).</summary>
    [Theory]
    [InlineData(2.5)] [InlineData(4.0)] [InlineData(6.3)]
    public void Cylindrical_CentreDistanceGrowsWithTorque(double u)
    {
        double prev = 0;
        foreach (double t in new[] { 10, 30, 100, 300, 1000, 3000 })
        {
            var g = Gears.Run(new GearInput { T1 = t, N1 = 960, U = u });
            Assert.True(g.Aw >= prev, $"T = {t}: aw = {g.Aw} < {prev}");
            prev = g.Aw;
        }
    }

    [Theory]
    [InlineData(10.0)] [InlineData(25.0)] [InlineData(50.0)]
    public void Worm_CentreDistanceGrowsWithTorque(double u)
    {
        double prev = 0;
        foreach (double t in new[] { 5, 15, 50, 150 })
        {
            var w = WormGears.Run(new WormInput { T1 = t, N1 = 1450, U = u });
            Assert.True(w.Aw >= prev, $"T = {t}: aw = {w.Aw} < {prev}");
            prev = w.Aw;
        }
    }
}
