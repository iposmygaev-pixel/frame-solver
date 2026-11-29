using Sopromat.Core.Machine;
using Xunit;

namespace Sopromat.Core.Tests;

/// <summary>Резьбовые соединения, сварные швы, пружины — сравнение с расчётом вручную.</summary>
public class MachinePartsTests
{
    private static List<BoltPosition> Square(double a) => new() { new(-a, -a), new(a, -a), new(a, a), new(-a, a) };

    [Fact]
    public void Bolts_FrictionJoint_SelectsThread()
    {
        // 4 болта 8.8 с зазором, сдвиг 8000 Н: на болт 2000 Н; Fзат = 1.4·2000/(1·0.15) = 18 667 Н.
        var r = Bolts.Run(new BoltJoint { Bolts = Square(0.05), Qy = 8000 });
        Assert.Equal(2000, r.Worst.Shear, 6);
        Assert.Equal(1.4 * 2000 / 0.15, r.Worst.Tightening, 6);
        // M10: A1 = 55.1 мм² → 440 МПа > 320; M12: A1 = 80.2 мм² → 302.5 МПа ≤ 320 — подбирается M12.
        Assert.Equal("M12", r.Thread.Name);
        Assert.True(r.Selected && r.Ok);
        Assert.Equal(1.3 * (1.4 * 2000 / 0.15) / r.Thread.Area, r.Worst.Stress, 3);
        Assert.False(Bolts.Run(new BoltJoint { Bolts = Square(0.05), Qy = 8000, Thread = "M10" }).Ok);
    }

    [Fact]
    public void Bolts_MomentInPlane_AndFittedBolts()
    {
        // Момент 400 Н·м на 4 болта по углам квадрата 100×100: F = M·r/Σr² = 400·0.0707/0.02 = 1414 Н.
        var r = Bolts.Run(new BoltJoint { Bolts = Square(0.05), Mz = 400 });
        Assert.All(r.Bolts, b => Assert.Equal(400 * Math.Sqrt(0.005) / 0.02, b.Shear, 6));
        // Призонные M12: τ = 2000/(π·12²/4) = 17.7 МПа; σсм = 2000/(12·10) = 16.7 МПа.
        var f = Bolts.Run(new BoltJoint { Bolts = Square(0.05), Qy = 8000, Mode = ShearMode.Fitted, Thread = "M12" });
        Assert.Equal(2000 / (Math.PI * 0.012 * 0.012 / 4), f.Worst.ShearStress, 3);
        Assert.Equal(2000 / (0.012 * 0.01), f.Worst.BearingStress, 3);
    }

    [Fact]
    public void Bolts_Tearing_TighteningWithLoadFactor()
    {
        // Отрыв 10 000 Н на 4 болта: 2500 Н; Fзат = 1.5·(1 − 0.25)·2500 = 2812.5; Fрасч = 2812.5 + 0.25·2500 = 3437.5 Н.
        var r = Bolts.Run(new BoltJoint { Bolts = Square(0.05), N = 10000 });
        Assert.Equal(2812.5, r.Worst.Tightening, 6);
        Assert.Equal(3437.5, r.Worst.Design, 6);
        // Отрывающий момент: верхние болты (y > 0) растянуты сильнее: N/z + Mx·y/Σy² = 0 + 500·0.05/0.01.
        var m = Bolts.Run(new BoltJoint { Bolts = Square(0.05), Mx = 500 });
        Assert.Equal(2500, m.Bolts.Max(b => b.Axial), 6);
        Assert.Equal(0, m.Bolts.Min(b => b.Axial), 6);
    }

    [Fact]
    public void Welds_FlankWelds_AndGroupMoment()
    {
        // Два фланговых шва по 100 мм, катет 6 мм, сила 20 кН вдоль швов: τ = F/(2·0.7·k·l) = 23.8 МПа.
        var lines = new List<WeldLine> { new(-0.05, -0.05, 0.05, -0.05, 0.006), new(-0.05, 0.05, 0.05, 0.05, 0.006) };
        var r = Welds.Run(new WeldGroup { Lines = lines, Fx = 20000 });
        Assert.Equal(20000 / (2 * 0.7 * 0.006 * 0.1), r.Tau, 3);
        // Момент 1000 Н·м: Ip = 2·[a·(l² + t²)/12 + a·0.05²], a = 0.7·k·l; τ в конце шва = M·r/Ip.
        double a = 0.7 * 0.006 * 0.1, t = 0.7 * 0.006;
        double ip = 2 * (a * (0.01 + t * t) / 12 + a * 0.0025);
        var m = Welds.Run(new WeldGroup { Lines = lines, Mz = 1000 });
        Assert.Equal(ip, m.Ip, 15);
        Assert.Equal(1000 * Math.Sqrt(0.005) / ip, m.Tau, 3);
        // Сила с плечом даёт момент относительно центра швов.
        var arm = Welds.Run(new WeldGroup { Lines = lines, Fy = 10000, Px = 0.1 });
        Assert.Equal(1000, arm.Moment, 9);
        Assert.Equal(0.6 * 245e6 / 1.5, r.Allowable, 3);

        var (sigma, allow) = Welds.Butt(50000, 0, 0.01, 0.1, WeldProcess.Manual, 245e6, 1.5);
        Assert.Equal(50e6, sigma, 3);
        Assert.Equal(0.9 * 245e6 / 1.5, allow, 3);
    }

    [Fact]
    public void Spring_CheckAndDesign()
    {
        // d = 4, D = 28, n = 10, F2 = 500 Н: c = 7, k = 1.2129, τ = k·8·F·D/(π·d³) = 675.7 МПа; жёсткость 11.44 Н/мм.
        var r = Springs.Run(new SpringInput { F1 = 100, F2 = 500, Spring = new Spring(0.004, 0.028, 10) });
        Assert.Equal((27.0 / 24) + 0.615 / 7, r.Wahl, 12);
        Assert.Equal(r.Wahl * 8 * 500 * 0.028 / (Math.PI * Math.Pow(0.004, 3)), r.Tau2, 3);
        Assert.Equal(78.5e9 * Math.Pow(0.004, 4) / (8 * Math.Pow(0.028, 3) * 10), r.Stiffness, 6);
        Assert.True(r.StressOk);
        // Подбор: F1 = 100, F2 = 500, ход 20 мм, c = 7, [τ] = 700 МПа → d = 3.93 → 4 мм; n = 5.72 → 5.5.
        var d = Springs.Run(new SpringInput { F1 = 100, F2 = 500, Stroke = 0.02, Index = 7 });
        Assert.Equal(0.004, d.Spring.WireD, 12);
        Assert.Equal(0.028, d.Spring.MeanD, 12);
        Assert.Equal(5.5, d.Spring.Coils, 12);
        Assert.True(d.Ok);
        Assert.Throws<ArgumentException>(() => Springs.Run(new SpringInput { F1 = 600, F2 = 500 }));
    }
}
