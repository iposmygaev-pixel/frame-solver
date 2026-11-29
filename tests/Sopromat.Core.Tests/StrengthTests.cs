using Sopromat.Core.Analysis;
using Sopromat.Core.Catalogs;
using Sopromat.Core.Design;
using Sopromat.Core.Model;
using Xunit;
using static Sopromat.Core.Tests.TestKit;

namespace Sopromat.Core.Tests;

public class StrengthTests
{
    /// <summary>Свободно опёртая балка 6 м, двутавр 20, сталь 20 (σт = 245 МПа), q = 10 кН/м.</summary>
    private static (StructuralModel m, Bar bar, Section sec) Beam(double q = -10e3)
    {
        var m = new StructuralModel();
        var mat = m.AddMaterial(Material.Steel());
        var sec = m.AddSection(Catalog.IBeams.Profiles.First(p => p.Name == "Двутавр 20").Clone(0));
        var a = m.AddNode(0, 0); var b = m.AddNode(6, 0);
        var bar = m.AddBar(a, b, mat, sec);
        m.AddSupport(Support.Pinned(a.Id));
        m.AddSupport(Support.Roller(b.Id));
        m.AddLoadCase("q").Add(BarDistributedLoad.Uniform(bar.Id, q));
        return (m, bar, sec);
    }

    [Fact]
    public void Bending_SigmaIsMOverW()
    {
        var (m, bar, _) = Beam();
        var r = StrengthCheck.Run(m, StaticAnalysis.Run(m)).Single();
        Close(45e3 / 184e-6, r.SigmaMax, 1e-9);
        Close(245e6 / 1.5, r.Allowable);
        Close(3, r.X, 1e-6);
        Assert.Equal(StrengthStatus.Exceeded, r.Status);
        Close(45e3 / 184e-6 / (245e6 / 1.5), r.Utilization, 1e-9);
    }

    [Fact]
    public void SafetyFactorChangesAllowable()
    {
        var (m, _, _) = Beam(-6e3);   // M = 27 кН·м, σ = 146.7 МПа
        m.Design.SafetyFactor = 1.5;
        Assert.Equal(StrengthStatus.Ok, StrengthCheck.Run(m, StaticAnalysis.Run(m)).Single().Status);
        m.Design.SafetyFactor = 2.0;
        Assert.Equal(StrengthStatus.Exceeded, StrengthCheck.Run(m, StaticAnalysis.Run(m)).Single().Status);
    }

    [Fact]
    public void AxialPlusBending()
    {
        // Консольная стойка 2 м: сжатие 100 кН и горизонтальная сила 5 кН в верхнем узле.
        var m = new StructuralModel();
        var mat = m.AddMaterial(Material.Steel());
        var sec = m.AddSection(Section.Rectangle(0, 0.05, 0.1));
        var a = m.AddNode(0, 0); var b = m.AddNode(0, 2);
        m.AddBar(a, b, mat, sec);
        m.AddSupport(Support.Fixed(a.Id));
        m.AddLoadCase("1").Add(new NodalLoad(b.Id, fx: 5e3, fy: -100e3));
        var r = StrengthCheck.Run(m, StaticAnalysis.Run(m)).Single();
        double expected = 100e3 / (0.05 * 0.1) + 10e3 / (0.05 * 0.01 / 6);
        Close(expected, r.SigmaMax, 1e-9);
        Close(0, r.X, 1e-9);
    }

    [Fact]
    public void Envelope_PicksWorstCase()
    {
        var (m, bar, _) = Beam(-2e3);
        m.AddLoadCase("Тяжёлое").Add(new BarPointLoad(bar.Id, 2, fy: -20e3));
        var r = StrengthCheck.Run(m, StaticAnalysis.Run(m)).Single();
        Assert.Equal("Тяжёлое", r.CaseName);
        Close(2, r.X, 1e-6);
        Close(20e3 * 2 * 4 / 6 / 184e-6, r.SigmaMax, 1e-8);
    }

    [Fact]
    public void MissingData_IsReported()
    {
        var (m, _, sec) = Beam();
        sec.W = 0;
        Assert.Equal(StrengthStatus.NoData, StrengthCheck.Run(m, StaticAnalysis.Run(m)).Single().Status);
    }

    [Fact]
    public void SelectsLightestSufficientIBeam()
    {
        var (m, _, sec) = Beam();
        var chosen = StrengthCheck.SelectProfile(m, sec.Id, Catalog.IBeams.Profiles);
        Assert.Equal("Двутавр 24", chosen!.Name);       // нужно W ≥ 45 кН·м / 163.3 МПа = 275.5 см³
        Assert.Equal("Двутавр 20", sec.Name);           // модель не изменилась
    }

    [Fact]
    public void SelectedProfile_CarriesAllProperties_IncludingIMin()
    {
        // Подбор меняет сечение целиком: Imin старого профиля не должен остаться для проверки устойчивости.
        var (m, _, sec) = Beam();
        var chosen = StrengthCheck.SelectProfile(m, sec.Id, Catalog.IBeams.Profiles)!;
        sec.CopyPropertiesFrom(chosen);
        Assert.Equal(chosen.IMin, sec.IMin);
        Assert.Equal(chosen.W, sec.W);
        Assert.True(sec.IMin > 0 && sec.IMin < sec.I);
    }

    [Fact]
    public void Selection_ReturnsNullWhenNothingFits()
    {
        var (m, _, sec) = Beam(-500e3);
        Assert.Null(StrengthCheck.SelectProfile(m, sec.Id, Catalog.Channels.Profiles));
    }

    [Fact]
    public void SectionFormulas()
    {
        var r = Section.RectangularTube(0, 0.1, 0.1, 0.005);
        Close((0.1 * 0.1 - 0.09 * 0.09), r.A);
        Close((Math.Pow(0.1, 4) - Math.Pow(0.09, 4)) / 12, r.I);
        Close(r.I / 0.05, r.W);
        var c = Section.Circle(0, 0.04);
        Close(Math.PI * 0.04 * 0.04 * 0.04 / 32, c.W);
    }
}
