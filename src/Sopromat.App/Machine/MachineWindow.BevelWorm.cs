using Avalonia.Controls;
using Sopromat.Core.Machine;
using static Sopromat.App.Editor.Units;

namespace Sopromat.App.Machine;

/// <summary>Модуль «Детали машин»: коническая прямозубая и червячная передачи.</summary>
public sealed partial class MachineWindow
{
    internal BevelResult? BevelResult { get; private set; }
    internal WormResult? WormResult { get; private set; }

    private Control BevelPage()
    {
        var p = new StackPanel { Spacing = 2 };
        p.Children.Add(Caption("Нагрузка"));
        var t1 = Field(p, "Момент на шестерне T1", "50", "Н·м");
        var n1 = Field(p, "Частота вращения шестерни n1", "960", "об/мин");
        var u = Field(p, "Передаточное число u", "3.15", "1…6.3 (ГОСТ 12289: 1, 1.25 … 6.3)");
        var life = Field(p, "Ресурс Lh", "15000", "ч");
        var ka = Field(p, "Коэффициент внешней нагрузки KA", "1");
        p.Children.Add(Caption("Материалы"));
        var tr1 = Choice(p, "Шестерня: термообработка", Treatments);
        var h1 = Field(p, "Шестерня: твёрдость", "280", "HB или HRC");
        var tr2 = Choice(p, "Колесо: термообработка", Treatments);
        var h2 = Field(p, "Колесо: твёрдость", "250", "HB или HRC");
        p.Children.Add(Caption("Геометрия"));
        var kbe = Field(p, "Коэффициент ширины Kbe = b/Re", "0.285", "0.25…0.3");
        var place = Choice(p, "Шестерня на валу", new[] { "между опорами", "несимметрично", "консольно (обычно)" }, 2);
        var mode = Choice(p, "Расчёт", new[] { "проектировочный (подобрать de2)", "проверочный (задать me, z)" });
        var me = Field(p, "Проверка: внешний модуль me", "4", "мм");
        var z1 = Field(p, "Проверка: z1", "20");
        var z2 = Field(p, "Проверка: z2", "63");
        var results = new StackPanel();
        List<ReportBlock> report = new();
        p.Children.Add(Btn("Отчёт PDF…", () => _ = SaveReport("Расчёт конической передачи", "Коническая прямозубая передача, Σ = 90° (ГОСТ 19624-74, расчёт по эквивалентной цилиндрической).", report)));

        _recalcs.Add(() =>
        {
            if (_selectedTab != 4) return;
            try
            {
                bool check = mode.SelectedIndex == 1;
                int Int(TextBox box) => int.TryParse(box.Text, out int z) && z > 0 ? z : throw new FormatException($"неверное число зубьев «{box.Text}»");
                var r = BevelResult = BevelGears.Run(new BevelInput
                {
                    T1 = V(t1), N1 = V(n1), U = V(u), Life = V(life), KA = V(ka), Kbe = V(kbe),
                    Pinion = new GearMaterial((GearTreatment)Math.Max(0, tr1.SelectedIndex), V(h1)),
                    Wheel = new GearMaterial((GearTreatment)Math.Max(0, tr2.SelectedIndex), V(h2)),
                    Placement = (GearPlacement)Math.Max(0, place.SelectedIndex),
                    Module = check ? V(me) : 0, Z1 = check ? Int(z1) : 0, Z2 = check ? Int(z2) : 0,
                });
                var lines = new List<string>
                {
                    (r.Ok ? "✓ " : "✗ ") + (r.Designed ? "Подобрано" : "Передача") + $": de2 = {r.De2:0.#} мм, me = {r.Me:0.###} мм, z1 = {r.Z1}, z2 = {r.Z2}" + (r.Ok ? "" : " — не проходит"),
                    $"Углы делительных конусов δ1 = {r.Delta1:0.##}°, δ2 = {r.Delta2:0.##}°; Re = {r.Re:0.#} мм, b = {r.B:0} мм; u = {r.U:0.###}",
                    $"Средний модуль mm = {r.Mm:0.###} мм, dm1 = {r.Dm1:0.#} мм, de1 = {r.De1:0.#} мм; v = {r.V:0.00} м/с",
                    $"Силы: Ft = {r.Ft:0} Н; на шестерне Fr1 = {r.Fr1:0} Н, Fa1 = {r.Fa1:0} Н (на колесе Fr2 = Fa1, Fa2 = Fr1)",
                    (r.ContactOk ? "✓ " : "✗ ") + $"Контакт: σH = {r.SigmaH:0} МПа при [σH] = {r.AllowH:0} МПа; KH = {r.KH:0.00}",
                    (r.BendingOk ? "✓ " : "✗ ") + $"Изгиб: σF1 = {r.SigmaF1:0} ≤ {r.AllowF1:0}, σF2 = {r.SigmaF2:0} ≤ {r.AllowF2:0} МПа",
                };
                lines.AddRange(r.Notes);
                Show(results, lines);
                report = new List<ReportBlock>
                {
                    new("Исходные данные", new[] { $"T1 = {t1.Text} Н·м, n1 = {n1.Text} об/мин, u = {u.Text}, Lh = {life.Text} ч, Kbe = {kbe.Text}." }),
                    new("Результаты", lines.Skip(1).Take(5).ToList()),
                    new("Вывод", lines.Take(1).Select(l => l.TrimStart('✓', '✗', ' ')).Concat(r.Notes).ToList(), Bad: !r.Ok),
                };
                Status(r.Ok ? "Коническая передача проходит." : "Коническая передача не проходит.", !r.Ok);
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException)
            {
                Show(results, new[] { "✗ " + ex.Message });
                Status("Проверьте исходные данные: " + ex.Message, true);
            }
        });
        return Page(p, null, results);
    }

    private Control WormPage()
    {
        var p = new StackPanel { Spacing = 2 };
        p.Children.Add(Caption("Нагрузка"));
        var t1 = Field(p, "Момент на червяке T1", "20", "Н·м");
        var n1 = Field(p, "Частота вращения червяка n1", "1450", "об/мин");
        var u = Field(p, "Передаточное число u", "20", "8…80");
        var life = Field(p, "Ресурс Lh", "15000", "ч");
        p.Children.Add(Caption("Материал и геометрия"));
        var mat = Choice(p, "Венец колеса", new[] { "оловянная бронза БрО10Ф1", "безоловянная бронза БрА9Ж3Л", "чугун СЧ15" });
        var q = Choice(p, "Коэффициент диаметра червяка q", WormGears.Qs.Select(x => x.ToString(Culture)).ToArray(), 1);
        var mode = Choice(p, "Расчёт", new[] { "проектировочный (подобрать aw, m)", "проверочный (задать m, z1, z2)" });
        var m = Field(p, "Проверка: модуль m", "5", "мм");
        var z1 = Field(p, "Проверка: заходность z1", "2", "1, 2, 4");
        var z2 = Field(p, "Проверка: z2", "40");
        var xw = Field(p, "Проверка: смещение колеса x", "0", "−1…1");
        var results = new StackPanel();
        List<ReportBlock> report = new();
        p.Children.Add(Btn("Отчёт PDF…", () => _ = SaveReport("Расчёт червячной передачи", "Червячная передача с архимедовым червяком (ГОСТ 19672-74, 2144-93).", report)));

        _recalcs.Add(() =>
        {
            if (_selectedTab != 5) return;
            try
            {
                bool check = mode.SelectedIndex == 1;
                int Int(TextBox box) => int.TryParse(box.Text, out int z) && z > 0 ? z : throw new FormatException($"неверное целое «{box.Text}»");
                var r = WormResult = WormGears.Run(new WormInput
                {
                    T1 = V(t1), N1 = V(n1), U = V(u), Life = V(life), Material = (WormWheelMaterial)Math.Max(0, mat.SelectedIndex),
                    Q = WormGears.Qs[Math.Max(0, q.SelectedIndex)],
                    Module = check ? V(m) : 0, Z1 = check ? Int(z1) : 0, Z2 = check ? Int(z2) : 0, X = check ? V(xw) : 0,
                });
                var lines = new List<string>
                {
                    (r.Ok ? "✓ " : "✗ ") + (r.Designed ? "Подобрано" : "Передача") + $": aw = {r.Aw:0.#} мм, m = {r.Module} мм, q = {r.Q}, z1 = {r.Z1}, z2 = {r.Z2}" + (r.Ok ? "" : " — не проходит"),
                    $"Червяк d1 = {r.D1:0.#} мм, da1 = {r.Da1:0.#} мм, γ = {r.Gamma:0.##}°; колесо d2 = {r.D2:0.#} мм, da2 = {r.Da2:0.#} мм, b2 = {r.B2:0} мм, x = {r.X:0.###}",
                    $"Скорость скольжения vs = {r.Vs:0.00} м/с; КПД η = {r.Efficiency:0.00}; момент на колесе T2 = {r.T2:0} Н·м; потери {r.HeatLoss:0} Вт",
                    $"Силы: Ft2 = Fa1 = {r.Ft2:0} Н, Ft1 = Fa2 = {r.Ft1:0} Н, Fr = {r.Fr:0} Н; K = {r.K:0.00}",
                    (r.ContactOk ? "✓ " : "✗ ") + $"Контакт: σH = {r.SigmaH:0} МПа при [σH] = {r.AllowH:0} МПа",
                    (r.BendingOk ? "✓ " : "✗ ") + $"Изгиб зубьев колеса: σF = {r.SigmaF:0} МПа ≤ [σF] = {r.AllowF:0} МПа",
                };
                lines.AddRange(r.Notes);
                Show(results, lines);
                report = new List<ReportBlock>
                {
                    new("Исходные данные", new[] { $"T1 = {t1.Text} Н·м, n1 = {n1.Text} об/мин, u = {u.Text}, Lh = {life.Text} ч, венец — {mat.SelectedItem}, q = {r.Q}." }),
                    new("Результаты", lines.Skip(1).Take(5).ToList()),
                    new("Вывод", lines.Take(1).Select(l => l.TrimStart('✓', '✗', ' ')).Concat(r.Notes).ToList(), Bad: !r.Ok),
                };
                Status(r.Ok ? "Червячная передача проходит." : "Червячная передача не проходит.", !r.Ok);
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
