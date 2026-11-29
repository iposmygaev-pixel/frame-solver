using System.Globalization;
using Sopromat.Core.Model;
using Sopromat.Core.Reducers;
using Sopromat.Core.Shafts;
using Xunit;

namespace Sopromat.Core.Tests;

/// <summary>Эскиз вала в DXF: структура файла, размеры, контур, шероховатость, кодировка.</summary>
public class ShaftDxfTests
{
    private const double MPa = 1e6;

    private sealed record Entity(string Type, Dictionary<int, List<string>> Codes)
    {
        public string Layer => Codes[8][0];
        public double D(int code, int k = 0) => double.Parse(Codes[code][k], CultureInfo.InvariantCulture);
        public string? Text => Codes.TryGetValue(1, out var t) ? t[0] : null;
    }

    /// <summary>Разбор пар «код — значение»; возвращает примитивы секции ENTITIES.</summary>
    private static List<Entity> Parse(string dxf)
    {
        var lines = dxf.Split('\n');
        Assert.Equal("", lines[^1]);
        Assert.True((lines.Length - 1) % 2 == 0, "нечётное число строк — пары «код — значение» нарушены");
        var pairs = new List<(int code, string value)>();
        for (int i = 0; i + 1 < lines.Length; i += 2)
            pairs.Add((int.Parse(lines[i].Trim(), CultureInfo.InvariantCulture), lines[i + 1]));
        Assert.Equal((0, "SECTION"), pairs[0]);
        Assert.Equal((0, "EOF"), pairs[^1]);
        Assert.Equal(pairs.Count(p => p == (0, "SECTION")), pairs.Count(p => p == (0, "ENDSEC")));
        int start = pairs.FindIndex(p => p == (2, "ENTITIES"));
        Assert.True(start > 0);
        var list = new List<Entity>();
        for (int i = start + 1; i < pairs.Count && pairs[i] != (0, "ENDSEC");)
        {
            var type = pairs[i].value;
            var codes = new Dictionary<int, List<string>>();
            for (i++; i < pairs.Count && pairs[i].code != 0; i++)
            {
                if (!codes.TryGetValue(pairs[i].code, out var l)) codes[pairs[i].code] = l = new();
                l.Add(pairs[i].value);
            }
            list.Add(new Entity(type, codes));
        }
        return list;
    }

    /// <summary>Вал: ⌀40×50 — ⌀50×100 (шпонка 14×5.5) — ⌀60×20 (буртик) — ⌀40×80; фаски 1.6 мм, галтели 1 мм, опоры в торцах.</summary>
    private static Shaft Sample()
    {
        var s = new Shaft
        {
            Name = "Вал тихоходный",
            Material = new Material(1, "Сталь 45", 2e11, 355 * MPa, 600 * MPa, 7850),
            Steps =
            {
                new ShaftStep(0.05, 0.04, 0.001) { ChamferLeft = 0.0016 },
                new ShaftStep(0.10, 0.05, 0.001),
                new ShaftStep(0.02, 0.06, 0.001),
                new ShaftStep(0.08, 0.04) { ChamferRight = 0.0016 },
            },
            Bearings =
            {
                new ShaftBearing { X = 0.025, Axial = true, C = 33200, C0 = 18600, Designation = "208" },
                new ShaftBearing { X = 0.23, C = 33200, C0 = 18600, Designation = "208" },
            },
            Loads =
            {
                new ShaftLoad { X = 0.1, Fv = -3000, T = 200 },
                new ShaftLoad { X = 0.25, T = -200 },
            },
            Design = new ShaftDesign { Speed = 200, Finish = SurfaceFinish.Turned },
        };
        s.Joints.Add(new ShaftJoint { Kind = JointKind.Keyway, Start = 0.07, Length = 0.06, Width = 0.014, Depth = 0.0055 });
        return s;
    }

    [Fact]
    public void File_IsWellFormedR12_WithLayersAndCodepage()
    {
        var (text, count) = ShaftDxf.Build(Sample());
        var ents = Parse(text);
        Assert.Equal(count, ents.Count);
        Assert.Contains("AC1009", text);
        Assert.Contains("ANSI_1251", text);
        foreach (var layer in new[] { "CONTOUR", "AXIS", "DIM" }) Assert.Contains(ents, e => e.Layer == layer);
        Assert.All(ents, e => Assert.Contains(e.Type, new[] { "LINE", "ARC", "TEXT" }));
        // Числа — с точкой, без разделителя тысяч.
        Assert.All(ents.Where(e => e.Type == "LINE").SelectMany(e => e.Codes[10].Concat(e.Codes[20])), v => Assert.DoesNotContain(",", v));
    }

    [Fact]
    public void Contour_SpansShaftLengthAndDiameter()
    {
        var ents = Parse(ShaftDxf.Write(Sample()));
        var lines = ents.Where(e => e.Type == "LINE" && e.Layer == "CONTOUR").ToList();
        var xs = lines.SelectMany(e => new[] { e.D(10), e.D(11) }).ToList();
        var ys = lines.SelectMany(e => new[] { e.D(20), e.D(21) }).ToList();
        Assert.Equal(0, xs.Min(), 6);
        Assert.Equal(250, xs.Max(), 6);
        Assert.Equal(30, ys.Max(), 6);
        Assert.Equal(-30, ys.Min(), 6);
        // Контур симметричен относительно оси.
        Assert.Equal(lines.Count(e => e.D(20) > 1e-6 || e.D(21) > 1e-6), lines.Count(e => e.D(20) < -1e-6 || e.D(21) < -1e-6));
        // Образующие ступеней: верхняя линия ⌀50 — от галтели 1 мм у ⌀40 до галтели у буртика.
        Assert.Contains(lines, e => Math.Abs(e.D(20) - 25) < 1e-9 && Math.Abs(e.D(21) - 25) < 1e-9 && Math.Abs(e.D(10) - 50) < 1e-9 && Math.Abs(e.D(11) - 149) < 1e-9);
        // Фаски 45° на торцах.
        Assert.Contains(lines, e => Math.Abs(e.D(10)) < 1e-9 && Math.Abs(e.D(20) - 18.4) < 1e-9 && Math.Abs(e.D(11) - 1.6) < 1e-9 && Math.Abs(e.D(21) - 20) < 1e-9);
        // Ось — от −5 до L + 5.
        var axis = ents.Single(e => e.Layer == "AXIS");
        Assert.Equal(-5, axis.D(10), 9);
        Assert.Equal(255, axis.D(11), 9);
    }

    [Fact]
    public void Fillets_AreArcsTangentToSteps()
    {
        var arcs = Parse(ShaftDxf.Write(Sample())).Where(e => e.Type == "ARC").ToList();
        var fillets = arcs.Where(a => Math.Abs(a.D(40) - 1) < 1e-9).ToList();
        // Три уступа × верх и низ.
        Assert.Equal(6, fillets.Count);
        foreach (var a in fillets)
        {
            double cy = Math.Abs(a.D(20));
            Assert.Contains(cy, new[] { 21.0, 26.0 });   // r + f: ⌀40 → 21, ⌀50 → 26 (у буртика ⌀60), ⌀40 справа → 21
        }
    }

    [Fact]
    public void EndMillKeyway_HasRoundedEnds_DiskCutterHasSquare()
    {
        var s = Sample();
        var ents = Parse(ShaftDxf.Write(s));
        var ends = ents.Where(e => e.Type == "ARC" && Math.Abs(e.D(40) - 7) < 1e-9).ToList();
        Assert.Equal(2, ends.Count);
        Assert.Equal(77, ends.Min(e => e.D(10)), 9);
        Assert.Equal(123, ends.Max(e => e.D(10)), 9);
        Assert.Contains(ents, e => e.Text == "14x5.5");

        s.Joints[0].Cutter = KeywayCutter.DiskMill;
        ents = Parse(ShaftDxf.Write(s));
        Assert.DoesNotContain(ents, e => e.Type == "ARC" && Math.Abs(e.D(40) - 7) < 1e-9);
        Assert.Contains(ents, e => e.Type == "LINE" && Math.Abs(e.D(10) - 70) < 1e-9 && Math.Abs(e.D(11) - 70) < 1e-9 && Math.Abs(e.D(20) + 7) < 1e-9);
    }

    [Fact]
    public void Dimensions_ChainOverallAndDiameters()
    {
        var texts = Parse(ShaftDxf.Write(Sample())).Where(e => e.Type == "TEXT").Select(e => e.Text!).ToList();
        foreach (var t in new[] { "50", "100", "20", "80", "250", "%%c40", "%%c50", "%%c60", "R1" }) Assert.Contains(t, texts);
        Assert.Equal(2, texts.Count(t => t == "%%c40"));
        Assert.Contains(texts, t => t.Contains("Вал тихоходный") && t.Contains("Сталь 45"));
    }

    [Fact]
    public void BearingSeats_GetFitAndRoughness()
    {
        var s = Sample();
        var r = ShaftAnalysis.Run(s);
        var texts = Parse(ShaftDxf.Write(s, r)).Where(e => e.Type == "TEXT").Select(e => e.Text!).ToList();
        string fit = r.Bearings[0].ShaftFit;
        Assert.False(string.IsNullOrEmpty(fit));
        Assert.Contains($"%%c40 {fit}", texts);
        Assert.Equal(2, texts.Count(t => t == "Ra 0.8"));          // обе посадки под подшипники
        Assert.Contains("Ra 1.6", texts);                          // ступица на шпонке
        Assert.Contains("Ra 3.2 (остальное)", texts);
        // Без результата расчёта посадки не пишутся.
        Assert.DoesNotContain(Parse(ShaftDxf.Write(s)), e => e.Text?.StartsWith("%%c40 ") == true);
    }

    [Fact]
    public void Bore_IsDrawnHidden()
    {
        var s = Sample();
        s.Steps[1] = new ShaftStep(0.10, 0.05, 0.001, bore: 0.02);
        var hidden = Parse(ShaftDxf.Write(s)).Where(e => e.Layer == "HIDDEN").ToList();
        Assert.Equal(2, hidden.Count);
        Assert.All(hidden, h => Assert.Equal(10, Math.Abs(h.D(20)), 9));
    }

    [Fact]
    public void LargeFillet_IsClippedToShoulderHeight()
    {
        var s = Sample();
        s.Steps[1] = new ShaftStep(0.10, 0.05, 0.02);   // галтель 20 мм при уступе 5 мм
        var arcs = Parse(ShaftDxf.Write(s)).Where(e => e.Type == "ARC").Select(e => e.D(40)).ToList();
        Assert.True(arcs.Max() <= 7 + 1e-9, "галтель не должна выходить за высоту уступа");
    }

    [Fact]
    public void Splines_Grooves_SmoothShaft_DoNotFail()
    {
        var s = new Shaft
        {
            Material = new Material(1, "Сталь 40Х", 2.1e11, 640 * MPa, 900 * MPa, 7850),
            Steps = { new ShaftStep(0.2, 0.03) },
            Design = new ShaftDesign { Finish = SurfaceFinish.Ground },
        };
        s.Joints.Add(new ShaftJoint { Kind = JointKind.StraightSpline, Start = 0.01, Length = 0.05, Width = 0.006, Depth = 0.002 });
        s.Joints.Add(new ShaftJoint { Kind = JointKind.RingGroove, Start = 0.1, Length = 0.002, Width = 0.002, Depth = 0.001 });
        var ents = Parse(ShaftDxf.Write(s));
        Assert.Contains(ents, e => e.Text == "шлицы прямобочные");
        Assert.Contains(ents, e => e.Type == "LINE" && Math.Abs(Math.Abs(e.D(20)) - 14) < 1e-9 && Math.Abs(e.D(10) - 100) < 1e-9 && Math.Abs(e.D(11) - 102) < 1e-9);
        Assert.Contains(ents, e => e.Text == "Ra 0.8 (остальное)");
        Assert.Throws<ArgumentException>(() => ShaftDxf.Write(new Shaft()));
    }

    [Fact]
    public void Groove_InterruptsGeneratrix()
    {
        var s = new Shaft { Material = new Material(1, "Сталь 45", 2e11, 355 * MPa, 600 * MPa, 7850), Steps = { new ShaftStep(0.1, 0.03) } };
        s.Joints.Add(new ShaftJoint { Kind = JointKind.RingGroove, Start = 0.04, Width = 0.002, Depth = 0.001 });
        var top = Parse(ShaftDxf.Write(s)).Where(e => e.Type == "LINE" && e.Layer == "CONTOUR" && Math.Abs(e.D(20) - 15) < 1e-9 && Math.Abs(e.D(21) - 15) < 1e-9).ToList();
        Assert.Equal(2, top.Count);
        Assert.Contains(top, e => Math.Abs(e.D(10)) < 1e-9 && Math.Abs(e.D(11) - 40) < 1e-9);
        Assert.Contains(top, e => Math.Abs(e.D(10) - 42) < 1e-9 && Math.Abs(e.D(11) - 100) < 1e-9);
    }

    [Fact]
    public void BearingOnStepBoundary_MarkedOnce_AndOversizedChamferClamped()
    {
        var s = Sample();
        s.Bearings[0].X = 0.05;                 // ровно на стыке ⌀40 и ⌀50 — относится к ⌀50
        s.Steps[0].ChamferLeft = 0.05;          // фаска больше радиуса
        var ents = Parse(ShaftDxf.Write(s, ShaftAnalysis.Run(s)));
        Assert.Equal(2, ents.Count(e => e.Text == "Ra 0.8"));
        Assert.Contains(ents, e => e.Text?.StartsWith("%%c50 ") == true);
        Assert.Single(ents, e => e.Text?.StartsWith("%%c40 ") == true);   // только правая ⌀40
        var c = ents.Where(e => e.Layer == "CONTOUR" && e.Type == "LINE").ToList();
        Assert.All(c, e => Assert.True(e.D(10) >= -1e-9 && Math.Abs(e.D(20)) <= 30 + 1e-9));
        Assert.Contains(c, e => Math.Abs(e.D(10)) < 1e-9 && Math.Abs(e.D(20) - 10) < 1e-9 && Math.Abs(e.D(11) - 10) < 1e-9 && Math.Abs(e.D(21) - 20) < 1e-9);
    }

    [Fact]
    public void Save_WritesCyrillicInWindows1251()
    {
        string path = Path.Combine(Path.GetTempPath(), $"shaft_{Guid.NewGuid():N}.dxf");
        try
        {
            ShaftDxf.Save(Sample(), path);
            var bytes = File.ReadAllBytes(path);
            string back = ShaftDxf.FileEncoding.GetString(bytes);
            Assert.Contains("Вал тихоходный", back);
            Assert.Equal(ShaftDxf.Write(Sample()), back);
            // В UTF-8 «В» = D0 92; в 1251 — один байт C2.
            Assert.Contains((byte)0xC2, bytes);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(StageKind.Cylindrical)]
    [InlineData(StageKind.Bevel)]
    [InlineData(StageKind.Worm)]
    public void ReducerShafts_AllExport(StageKind kind)
    {
        var r = ReducerAnalysis.Example(kind);
        var res = ReducerAnalysis.Run(r);
        for (int i = 0; i < r.Shafts.Count; i++)
        {
            var ents = Parse(ShaftDxf.Write(r.Shafts[i], res.Shafts[i]));
            double len = r.Shafts[i].Length * 1e3;
            Assert.Equal(len, ents.Where(e => e.Layer == "CONTOUR" && e.Type == "LINE").Max(e => Math.Max(e.D(10), e.D(11))), 6);
            Assert.Contains(ents, e => e.Text?.Contains("Ra 0.8") == true);
        }
    }
}
