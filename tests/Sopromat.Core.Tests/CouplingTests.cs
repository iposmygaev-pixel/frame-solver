using Sopromat.Core.Reducers;
using Xunit;

namespace Sopromat.Core.Tests;

/// <summary>Муфты: каталог, подбор по моменту, отверстиям и частоте; связь с редуктором и крутильным расчётом.</summary>
public class CouplingTests
{
    [Theory]
    [InlineData(CouplingKind.Elastic)] [InlineData(CouplingKind.Gear)]
    public void Catalog_GrowsWithTorque(CouplingKind kind)
    {
        var list = Couplings.Sizes.Where(s => s.Kind == kind).OrderBy(s => s.Torque).ToList();
        Assert.True(list.Count >= 8);
        for (int k = 0; k < list.Count; k++)
        {
            Assert.True(list[k].DMin < list[k].DMax, list[k].Designation);
            Assert.True(list[k].Stiffness > 0);
            if (k == 0) continue;
            Assert.True(list[k].DMax >= list[k - 1].DMax, list[k].Designation);
            Assert.True(list[k].MaxSpeed <= list[k - 1].MaxSpeed, list[k].Designation);   // больше муфта — меньше частота
        }
    }

    /// <summary>T = 30 Н·м: Kр·T = 39 Н·м → МУВП 63 (⌀20…24) для валов ⌀22 и ⌀24 при 1410 об/мин.</summary>
    [Fact]
    public void Elastic_SmallestFittingSize()
    {
        var c = Couplings.Select(CouplingKind.Elastic, 30, 1410, new[] { 22.0, 24.0 }, out string why);
        Assert.NotNull(c);
        Assert.Equal(63, c!.Torque);
        Assert.Equal("", why);
        Assert.Equal(63 / (1.5 * Math.PI / 180), c.Stiffness, 6);
    }

    [Fact]
    public void BoreBiggerThanTorqueSize_TakesLargerCoupling_WithNote()
    {
        // По моменту хватает МУВП 31.5, но вал ⌀38 — нужна МУВП 250 (⌀32…40); вал ⌀20 — с втулкой.
        var c = Couplings.Select(CouplingKind.Elastic, 10, 1000, new[] { 20.0, 38.0 }, out string why);
        Assert.NotNull(c);
        Assert.Equal(250, c!.Torque);
        Assert.Contains("втулкой", why);
    }

    [Fact]
    public void Overload_Speed_AndTooBig_AreReported()
    {
        Assert.Null(Couplings.Select(CouplingKind.Elastic, 20000, 100, new[] { 110.0 }, out string w1));
        Assert.Contains("больше", w1);
        Assert.Null(Couplings.Select(CouplingKind.Elastic, 3000, 2900, new[] { 85.0 }, out string w2));   // МУВП 4000 — до 1800 об/мин
        Assert.Contains("частотой", w2);
        Assert.NotNull(Couplings.Select(CouplingKind.Gear, 3000, 1400, new[] { 55.0 }, out _));
    }

    [Fact]
    public void Gear_IsMuchStifferThanElastic()
    {
        var e = Couplings.Select(CouplingKind.Elastic, 500, 1000, new[] { 50.0 }, out _)!;
        var g = Couplings.Select(CouplingKind.Gear, 500, 1000, new[] { 50.0 }, out _)!;
        Assert.True(g.Stiffness > 10 * e.Stiffness);
    }

    [Fact]
    public void Reducer_SelectsBothCouplings_AndUsesTheirStiffness()
    {
        var r = ReducerAnalysis.Example(2);
        ReducerAnalysis.ApplyDrive(r, 3000, 60);
        Assert.StartsWith("МУВП", r.InputCouplingName);
        Assert.StartsWith("МУВП", r.OutputCouplingName);
        var input = Couplings.Sizes.Single(s => s.Designation == r.InputCouplingName);
        Assert.Equal(Math.Round(input.Stiffness / 10) * 10, r.InputCouplingStiffness, 9);
        // Входная полумуфта садится и на вал двигателя АИР100L4 (⌀28).
        Assert.InRange(28, input.DMin, input.DMax);
        // Зубчатая на выходе — крутильно жёстче: собственные частоты привода не ниже.
        var res1 = ReducerAnalysis.Run(r);
        r.OutputCouplingKind = CouplingKind.Gear;
        var notes = ReducerAnalysis.SelectCouplings(r);
        Assert.StartsWith("Зубчатая", r.OutputCouplingName);
        var res2 = ReducerAnalysis.Run(r);
        Assert.True(res2.Torsion!.Modes[0].Frequency >= res1.Torsion!.Modes[0].Frequency * (1 - 1e-9));
        Assert.All(notes, n => Assert.DoesNotContain("Нет муфты", n));
    }

    [Fact]
    public void Reducer_WithoutCouplings_LeavesThemEmpty()
    {
        var r = ReducerAnalysis.Example(1);
        r.InputCoupling = r.OutputCoupling = false;
        double k1 = r.InputCouplingStiffness;
        Assert.Empty(ReducerAnalysis.SelectCouplings(r));
        Assert.Equal("", r.InputCouplingName);
        Assert.Equal(k1, r.InputCouplingStiffness);
    }

    [Fact]
    public void CouplingChoice_SurvivesSaveAndLoad()
    {
        var r = ReducerAnalysis.Example(1);
        r.OutputCouplingKind = CouplingKind.Gear;
        ReducerAnalysis.SelectCouplings(r);
        var back = Sopromat.Project.ReducerFile.Deserialize(Sopromat.Project.ReducerFile.Serialize(r));
        Assert.Equal(CouplingKind.Gear, back.OutputCouplingKind);
        Assert.Equal(r.OutputCouplingName, back.OutputCouplingName);
        Assert.Equal(r.OutputCouplingName, r.Clone().OutputCouplingName);
    }
}
