using Avalonia.Controls;
using Sopromat.Core.Machine;
using static Sopromat.App.Editor.Units;

namespace Sopromat.App.Machine;

/// <summary>Модуль «Детали машин»: цилиндрическая зубчатая передача (ГОСТ 21354, упрощённо).</summary>
public sealed partial class MachineWindow
{
    internal GearResult? GearResult { get; private set; }

    private static readonly string[] Treatments =
        { "улучшение (HB 180…350)", "объёмная закалка (HRC 38…50)", "закалка ТВЧ (HRC 40…56)", "цементация (HRC 56…63)" };

    private Control GearsPage()
    {
        var p = new StackPanel { Spacing = 2 };
        p.Children.Add(Caption("Нагрузка"));
        var t1 = Field(p, "Момент на шестерне T1", "120", "Н·м");
        var n1 = Field(p, "Частота вращения шестерни n1", "960", "об/мин");
        var u = Field(p, "Передаточное число u", "4", "1…8 (до 12)");
        var life = Field(p, "Ресурс Lh", "15000", "ч");
        var ka = Field(p, "Коэффициент внешней нагрузки KA", "1", "электродвигатель 1, ДВС 1.25…1.5, удары 1.75");
        p.Children.Add(Caption("Материалы"));
        var tr1 = Choice(p, "Шестерня: термообработка", Treatments);
        var h1 = Field(p, "Шестерня: твёрдость", "280", "HB (улучшение) или HRC");
        var tr2 = Choice(p, "Колесо: термообработка", Treatments);
        var h2 = Field(p, "Колесо: твёрдость", "250", "HB или HRC; у шестерни на 20…50 HB выше");
        p.Children.Add(Caption("Геометрия"));
        var beta = Field(p, "Угол наклона зуба β", "0", "° (0 — прямозубая, косозубая 8…18)");
        var psi = Field(p, "Коэффициент ширины ψba = b/aw", "0.315", "0.25…0.4; ГОСТ: 0.2, 0.25, 0.315, 0.4");
        var place = Choice(p, "Расположение колёс", new[] { "симметрично между опорами", "несимметрично", "консольно" });
        var mode = Choice(p, "Расчёт", new[] { "проектировочный (подобрать aw, m, z)", "проверочный (задать m, z, b)" });
        var m = Field(p, "Проверка: модуль m", "2.5", "мм");
        var z1 = Field(p, "Проверка: z1", "20");
        var z2 = Field(p, "Проверка: z2", "80");
        var b = Field(p, "Проверка: ширина колеса b2", "40", "мм");
        var x1 = Field(p, "Проверка: смещение x1", "0", "шестерня; против подрезания при z1 < 17");
        var x2 = Field(p, "Проверка: смещение x2", "0", "колесо; x1 + x2 ≠ 0 меняет aw");

        var results = new StackPanel();
        List<ReportBlock> report = new();
        p.Children.Add(Btn("Отчёт PDF…", () => _ = SaveReport("Расчёт зубчатой передачи", "Цилиндрическая эвольвентная передача внешнего зацепления (ГОСТ 21354-87, смещение — ГОСТ 16532-70).", report)));

        _recalcs.Add(() =>
        {
            if (_selectedTab != 3) return;
            try
            {
                bool check = mode.SelectedIndex == 1;
                int Int(TextBox box) => int.TryParse(box.Text, out int z) && z > 0 ? z : throw new FormatException($"неверное число зубьев «{box.Text}»");
                var input = new GearInput
                {
                    T1 = V(t1), N1 = V(n1), U = V(u), Life = V(life), KA = V(ka), Beta = V(beta), PsiBa = V(psi),
                    Pinion = new GearMaterial((GearTreatment)Math.Max(0, tr1.SelectedIndex), V(h1)),
                    Wheel = new GearMaterial((GearTreatment)Math.Max(0, tr2.SelectedIndex), V(h2)),
                    Placement = (GearPlacement)Math.Max(0, place.SelectedIndex),
                    Module = check ? V(m) : 0, Z1 = check ? Int(z1) : 0, Z2 = check ? Int(z2) : 0, Width = check ? V(b) : 0,
                    X1 = check ? V(x1) : 0, X2 = check ? V(x2) : 0,
                };
                var r = GearResult = Gears.Run(input);
                string type = r.Beta > 0 ? $"косозубая, β = {r.Beta:0.00}°" : "прямозубая";
                var lines = new List<string>
                {
                    (r.Ok ? "✓ " : "✗ ") + (r.Designed ? "Подобрано" : "Передача") + $": aw = {F(r.Aw, "0.##")} мм, m = {r.Module} мм, z1 = {r.Z1}, z2 = {r.Z2}, {type}" +
                        (r.Ok ? "" : " — не проходит"),
                    $"Делительные диаметры d1 = {r.D1:0.##}, d2 = {r.D2:0.##} мм; вершин da1 = {r.Da1:0.##}, da2 = {r.Da2:0.##}; впадин df1 = {r.Df1:0.##}, df2 = {r.Df2:0.##} мм",
                    $"Ширина: колесо b2 = {r.B2:0} мм, шестерня b1 = {r.B1:0} мм; фактическое u = {r.U:0.###}",
                    $"Смещения x1 = {r.X1:0.###}, x2 = {r.X2:0.###}; угол зацепления αtw = {r.AlphaTw:0.###}°",
                    $"Перекрытие εα = {r.EpsAlpha:0.00}" + (r.Beta > 0 ? $", εβ = {r.EpsBeta:0.00}" : "") + $"; окружная скорость v = {r.V:0.00} м/с → степень точности {r.Accuracy}",
                    $"Силы в зацеплении (на валы): Ft = {r.Ft:0} Н, Fr = {r.Fr:0} Н" + (r.Fa > 0 ? $", Fa = {r.Fa:0} Н" : ""),
                    $"Коэффициенты: KHv = {r.KHv:0.00}, KHβ = {r.KHbeta:0.00}, KHα = {r.KHalpha:0.00}; KFv = {r.KFv:0.00}, KFβ = {r.KFbeta:0.00}",
                    (r.ContactOk ? "✓ " : "✗ ") + $"Контакт: σH = {r.SigmaH:0} МПа при [σH] = {r.AllowH:0} МПа ({100 * r.SigmaH / r.AllowH:0} %)",
                    (r.SigmaF1 <= r.AllowF1 ? "✓ " : "✗ ") + $"Изгиб шестерни: σF1 = {r.SigmaF1:0} МПа ≤ [σF1] = {r.AllowF1:0} МПа (YFS1 = {r.YFS1:0.00})",
                    (r.SigmaF2 <= r.AllowF2 ? "✓ " : "✗ ") + $"Изгиб колеса: σF2 = {r.SigmaF2:0} МПа ≤ [σF2] = {r.AllowF2:0} МПа (YFS2 = {r.YFS2:0.00})",
                };
                lines.AddRange(r.Notes);
                lines.Add("Силы Ft, Fr, Fa передайте на вал в модуле «Вал» → «Передача» → «Цилиндрическое колесо» (d = d1 или d2).");
                Show(results, lines);
                report = new List<ReportBlock>
                {
                    new("Исходные данные", new[]
                    {
                        $"T1 = {input.T1} Н·м, n1 = {input.N1} об/мин, u = {input.U}, Lh = {input.Life} ч, KA = {input.KA}.",
                        $"Шестерня: {Treatments[(int)input.Pinion.Treatment]}, {input.Pinion.Hardness}; колесо: {Treatments[(int)input.Wheel.Treatment]}, {input.Wheel.Hardness}.",
                        $"β = {input.Beta}°, ψba = {input.PsiBa}, расположение — {place.SelectedItem}.",
                    }),
                    new("Результаты", lines.Skip(1).Take(9).ToList()),
                    new("Вывод", new[] { lines[0].TrimStart('✓', '✗', ' ') }.Concat(r.Notes).ToList(), Bad: !r.Ok),
                };
                Status(r.Ok ? "Передача проходит по контактной и изгибной прочности." : "Передача не проходит — см. пояснения.", !r.Ok);
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException)
            {
                Show(results, new[] { "✗ " + ex.Message });
                Status("Проверьте исходные данные: " + ex.Message, true);
            }
        });
        return Page(p, null, results);
    }
}
