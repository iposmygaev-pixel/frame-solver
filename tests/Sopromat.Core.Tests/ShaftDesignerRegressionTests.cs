using Sopromat.Core.Model;
using Sopromat.Core.Shafts;
using Xunit;

namespace Sopromat.Core.Tests;

/// <summary>Проектировочный расчёт вала: ошибки, найденные проверкой «подбор → применение → полная проверка».</summary>
public class ShaftDesignerRegressionTests
{
    /// <summary>Вал ⌀30 с колесом и шпонкой 30 мм; момент требует ⌀50…60.</summary>
    private static Shaft Heavy(double stepLength = 0.08, double torque = 700)
    {
        var s = new Shaft
        {
            Material = new Material(1, "Сталь 45", 2e11, 355e6, 600e6, 7850),
            Steps = { new ShaftStep(0.04, 0.03, 0.001), new ShaftStep(stepLength, 0.03, 0.001), new ShaftStep(0.04, 0.03) },
            Bearings =
            {
                new ShaftBearing { X = 0.02, Axial = true, C = 19500, C0 = 10000, Designation = "206" },
                new ShaftBearing { X = 0.06 + stepLength, C = 19500, C0 = 10000, Designation = "206" },
            },
            Loads = { new ShaftLoad { X = 0.04 + stepLength / 2, Fv = -6000, T = torque }, new ShaftLoad { X = 0.0, T = -torque } },
            Design = new ShaftDesign { Speed = 100 },
        };
        s.Joints.Add(new ShaftJoint { Kind = JointKind.Keyway, Start = 0.04 + stepLength / 2 - 0.015, Length = 0.03, Width = 0.008, Depth = 0.004 });
        return s;
    }

    /// <summary>
    /// Шпонка нового сечения длиннее прежней (до 1.5·d в пределах ступени): раньше длина 30 мм сохранялась, и на ⌀60
    /// шпонка 18 мм работала на 12 мм — смятие в 3…4 раза выше допускаемого.
    /// </summary>
    [Fact]
    public void Apply_LengthensKey_WithinStep()
    {
        var s = Heavy();
        ShaftDesigner.Apply(s, ShaftDesigner.Propose(s));
        var j = s.Joints[0];
        double d = s.Steps[1].Diameter;
        Assert.True(d >= 0.045, $"⌀{d * 1e3}");
        Assert.True(j.Length > 0.03, $"l = {j.Length * 1e3}");
        Assert.True(j.Start >= 0.04 + 0.002 - 1e-12 && j.End <= 0.12 - 0.002 + 1e-12, $"{j.Start * 1e3}…{j.End * 1e3}");
        var (b, _, _) = ShaftStandards.Key(d * 1e3);
        Assert.Equal(b * 1e-3, j.Width, 9);
        Assert.True(ShaftAnalysis.Run(s).Joints[0].Ok);
    }

    /// <summary>Ступень короче нужной шпонки: шпонка во всю ступень без исключения при равных (с округлением) границах.</summary>
    [Theory]
    [InlineData(0.03)] [InlineData(0.034)] [InlineData(0.045)]
    public void Apply_KeyOnShortStep_DoesNotThrow(double stepLength)
    {
        var s = Heavy(stepLength, 300);
        var ex = Record.Exception(() => ShaftDesigner.Apply(s, ShaftDesigner.Propose(s)));
        Assert.Null(ex);
        var j = s.Joints[0];
        Assert.True(j.Start >= 0.04 - 1e-12 && j.End <= 0.04 + stepLength + 1e-12);
    }

    /// <summary>Диаметр учитывает и жёсткость при кручении: после применения закручивание в норме.</summary>
    /// <remarks>При 120…200 Н·м жёсткость (1 °/м) требует ⌀32…35, а прочность ([τ] = 25 МПа) — ⌀29…34: без учёта жёсткости ступень без паза получала ⌀32.</remarks>
    [Theory]
    [InlineData(120.0)] [InlineData(150.0)] [InlineData(200.0)] [InlineData(400.0)] [InlineData(1200.0)]
    public void Apply_SatisfiesTwistLimit(double torque)
    {
        var s = Heavy(0.08, torque);
        s.Joints.Clear();                        // без паза: диаметр не поднимается на 10 %
        s.Loads[0].Fv = -300;                    // изгиб мал — диаметр задаёт кручение
        var p = ShaftDesigner.Propose(s);
        ShaftDesigner.Apply(s, p);
        var r = ShaftAnalysis.Run(s);
        Assert.True(r.Stiffness!.TwistOk, $"T = {torque}: {r.Stiffness.TwistRate * 180 / Math.PI:0.###} °/м");
        Assert.Contains(p.Steps, x => x.Reason.Contains("кручени"));
    }
}
