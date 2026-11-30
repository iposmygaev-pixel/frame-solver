using Sopromat.Core.Analysis;
using Sopromat.Core.Reducers;
using Xunit;

namespace Sopromat.Core.Tests;

/// <summary>Кинематический расчёт привода: подбор двигателя АИР, разбивка u, применение к редуктору.</summary>
public class DriveTests
{
    /// <summary>
    /// Pвых = 3 кВт, nвых = 60 об/мин, двухступенчатый цилиндрический: η = 0.97²·0.98² = 0.9036, Pтр = 3.32 кВт →
    /// АИР100L4 (4 кВт, 1410 об/мин), u = 23.5, uт = 0.88·√23.5 = 4.27, uб = 5.51 — оба в пределах 2.5…5.6.
    /// </summary>
    [Fact]
    public void TwoStage_TextbookCase()
    {
        var d = Drive.Select(3000, 60, new[] { StageKind.Cylindrical, StageKind.Cylindrical });
        Assert.Equal(0.97 * 0.97 * 0.98 * 0.98, d.Efficiency, 9);
        Assert.Equal(3000 / d.Efficiency, d.RequiredPower, 6);
        Assert.Equal("АИР100L4", d.Chosen.Motor.Designation);
        Assert.Equal(1410 / 60.0, d.Chosen.U, 9);
        Assert.Equal(0.88 * Math.Sqrt(d.Chosen.U), d.Chosen.StageRatios[1], 9);
        Assert.Equal(d.Chosen.U, d.Chosen.StageRatios[0] * d.Chosen.StageRatios[1], 9);
        Assert.True(d.Chosen.Recommended);
        Assert.Equal(4, d.Options.Count);                          // все четыре частоты
    }

    /// <summary>Одноступенчатый при большом u: 1500 об/мин не укладывается в 2.5…5.6 — берётся 1000 или 750.</summary>
    [Fact]
    public void SingleStage_PicksSlowerMotor_WhenRatioTooBig()
    {
        var d = Drive.Select(2000, 200, new[] { StageKind.Cylindrical });
        Assert.True(d.Chosen.Recommended);
        Assert.True(d.Chosen.Motor.SyncSpeed <= 1000, d.Chosen.Motor.Designation);
        Assert.InRange(d.Chosen.U, 2.5, 5.6);
    }

    [Fact]
    public void Worm_EfficiencyDependsOnRatio()
    {
        Assert.True(Drive.StageEfficiency(StageKind.Worm, 40) < Drive.StageEfficiency(StageKind.Worm, 20));
        Assert.True(Drive.StageEfficiency(StageKind.Worm, 20) < Drive.StageEfficiency(StageKind.Worm, 10));
        Assert.Equal(0.97, Drive.StageEfficiency(StageKind.Cylindrical, 4), 9);
    }

    [Fact]
    public void BadInput_IsRejected()
    {
        Assert.Throws<ArgumentException>(() => Drive.Select(0, 60, new[] { StageKind.Cylindrical }));
        Assert.Throws<ArgumentException>(() => Drive.Select(1000, double.NaN, new[] { StageKind.Cylindrical }));
        Assert.Throws<ArgumentException>(() => Drive.Select(1000, 60, Array.Empty<StageKind>()));
        Assert.Throws<ArgumentException>(() => Drive.Select(80e3, 60, new[] { StageKind.Cylindrical, StageKind.Cylindrical }));   // больше каталога
        Assert.Throws<ArgumentException>(() => Drive.Select(1000, 1400, new[] { StageKind.Worm }));                              // u ≈ 1 — червячная не может
    }

    [Fact]
    public void Catalog_IsConsistent()
    {
        foreach (var g in Drive.Motors.GroupBy(m => m.SyncSpeed))
        {
            var list = g.OrderBy(m => m.Power).ToList();
            Assert.All(list, m => Assert.True(m.Speed < m.SyncSpeed && m.Speed > 0.88 * m.SyncSpeed, m.Designation));
            for (int k = 1; k < list.Count; k++)
            {
                Assert.True(list[k].ShaftD >= list[k - 1].ShaftD, list[k].Designation);
                Assert.True(list[k].J >= list[k - 1].J, list[k].Designation);
            }
        }
        Assert.Equal(Drive.Motors.Count, Drive.Motors.Select(m => m.Designation).Distinct().Count());
    }

    public static IEnumerable<object[]> Grid() =>
        from p in new[] { 0.75, 3.0, 11.0 }
        from n in new[] { 25.0, 60.0, 150.0, 400.0 }
        from layout in new[] { "Ц", "ЦЦ", "КЦ", "Ч", "ЧЦ", "ЦЦЦ" }
        select new object[] { p, n, layout };

    private static StageKind[] Kinds(string layout) => layout.Select(c => c switch { 'К' => StageKind.Bevel, 'Ч' => StageKind.Worm, _ => StageKind.Cylindrical }).ToArray();

    /// <summary>
    /// По сетке «мощность × частота × схема»: либо понятный отказ, либо двигатель не слабее требуемого, произведение u
    /// ступеней — общее u, и получившийся редуктор рассчитывается, а частота выходного вала — в пределах 8 % заданной.
    /// </summary>
    [Theory, MemberData(nameof(Grid))]
    public void Grid_SelectedDriveBuildsWorkingReducer(double kw, double nOut, string layout)
    {
        var kinds = Kinds(layout);
        DriveResult d;
        try { d = Drive.Select(kw * 1e3, nOut, kinds); }
        catch (ArgumentException ex) { Assert.False(string.IsNullOrWhiteSpace(ex.Message)); return; }
        Assert.True(d.Chosen.Motor.Power >= d.RequiredPower * (1 - 1e-9));
        Assert.Equal(d.Chosen.U, d.Chosen.StageRatios.Aggregate(1.0, (a, b) => a * b), 6);
        Assert.True(d.Chosen.Feasible);
        Assert.InRange(d.Efficiency, 0.5, 0.95);

        var r = new Reducer { Name = layout };
        foreach (var k in kinds) r.Stages.Add(new ReducerStage { Kind = k, Beta = k == StageKind.Cylindrical ? 10 : 0 });
        try { ReducerAnalysis.ApplyDrive(r, kw * 1e3, nOut); }
        catch (ArgumentException ex) { Assert.Contains("слишком", ex.Message); return; }   // момент вне рядов передач — понятный отказ
        Assert.Equal(d.Chosen.Motor.Designation, r.Motor);
        Assert.Equal(d.Chosen.Motor.Speed, r.N1, 9);
        Assert.Equal(d.Chosen.Motor.J, r.MotorInertia, 9);
        Assert.Equal(kinds.Length + 1, r.Shafts.Count);
        ReducerResult res;
        try { res = ReducerAnalysis.Run(r); }
        catch (Exception ex) when (ex is ArgumentException or ModelValidationException) { Assert.Contains("слишком", ex.Message); return; }
        double nActual = res.Kinematics[^1].N;
        Assert.True(Math.Abs(nActual - nOut) / nOut < 0.08, $"{layout}, {kw} кВт, {nOut} об/мин: выход {nActual:0.#} об/мин");
        // Мощность на выходе — заданная (момент входного вала уточнён по фактическому КПД ступеней).
        double pOut = res.Kinematics[^1].T * res.Kinematics[^1].N * Math.PI / 30;
        Assert.True(Math.Abs(pOut - kw * 1e3) / (kw * 1e3) < 0.02, $"{layout}: Pвых = {pOut:0} Вт");
    }

    [Fact]
    public void ApplyDrive_SurvivesSaveAndLoad()
    {
        var r = ReducerAnalysis.Example(2);
        ReducerAnalysis.ApplyDrive(r, 4000, 50);
        var back = Sopromat.Project.ReducerFile.Deserialize(Sopromat.Project.ReducerFile.Serialize(r));
        Assert.Equal(r.Motor, back.Motor);
        Assert.Equal(4000, back.OutputPower);
        Assert.Equal(50, back.OutputSpeed);
        var clone = r.Clone();
        Assert.Equal(r.Motor, clone.Motor);
        Assert.Equal(r.OutputSpeed, clone.OutputSpeed);
    }

    /// <summary>Сетка выше не проходит «вхолостую»: большая часть вариантов доходит до рассчитанного редуктора.</summary>
    [Fact]
    public void Grid_MostCasesProduceReducers()
    {
        int built = 0, total = 0;
        foreach (var row in Grid())
        {
            total++;
            var kinds = Kinds((string)row[2]);
            var r = new Reducer();
            foreach (var k in kinds) r.Stages.Add(new ReducerStage { Kind = k, Beta = k == StageKind.Cylindrical ? 10 : 0 });
            try { ReducerAnalysis.ApplyDrive(r, (double)row[0] * 1e3, (double)row[1]); ReducerAnalysis.Run(r); built++; }
            catch (Exception ex) when (ex is ArgumentException or ModelValidationException) { }
        }
        Assert.True(built >= total * 0.6, $"построено {built} из {total}");
    }
}
