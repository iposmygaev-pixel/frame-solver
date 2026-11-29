using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Sopromat.App.Tables;
using Sopromat.Core.Catalogs;
using Sopromat.Core.Shafts;
using Sopromat.Project;
using static Sopromat.App.Editor.Units;
using static Sopromat.App.RibbonKit;

namespace Sopromat.App.Shafts;

/// <summary>Модуль «Вал»: силы от передач (помощники) и проектировочный расчёт диаметров.</summary>
public sealed partial class ShaftWindow
{
    private enum Drive { Spur, Bevel, Worm, Belt, Chain, Coupling }

    /// <summary>Кнопка «Передача» с меню: цилиндрическое и коническое колесо, червячная передача, шкив, звёздочка, полумуфта.</summary>
    private Button DriveButton()
    {
        var b = new Button { Content = ButtonContent("Передача", Icons.Gear), Classes = { "ribbon" } };
        ToolTip.SetTip(b, "Силы на вал от детали передачи по моменту и размерам — без ручного пересчёта");
        var items = new (string text, Drive kind)[]
        {
            ("Цилиндрическое колесо (прямозубое, косозубое)", Drive.Spur), ("Коническое колесо", Drive.Bevel),
            ("Червячная передача (червяк или колесо)", Drive.Worm), ("Шкив ремённой передачи", Drive.Belt),
            ("Звёздочка цепной передачи", Drive.Chain), ("Полумуфта (консольная сила)", Drive.Coupling),
        };
        b.Flyout = new MenuFlyout
        {
            ItemsSource = items.Select(i =>
            {
                var mi = new MenuItem { Header = i.text };
                mi.Click += (_, _) => _ = AddDrive(i.kind);
                return mi;
            }).ToList(),
        };
        return b;
    }

    private static readonly string[] TorqueChoice = { "подводится к валу (ведомая деталь)", "снимается с вала (ведущая деталь)" };
    private static readonly string[] MeshChoice = { "сверху — радиальная сила вниз", "снизу — радиальная сила вверх" };
    private static readonly string[] AxialChoice = { "вправо (+x)", "влево (−x)" };

    private async Task AddDrive(Drive kind)
    {
        string x0 = (_doc.Shaft.Length / 2 / mm).ToString("0", Culture);
        var (title, note, fields, choices) = kind switch
        {
            Drive.Spur => ("Цилиндрическое колесо",
                "Ft = 2T/d, Fr = Ft·tg α / cos β, Fa = Ft·tg β; момент Fa·d/2 — в плоскости Fr. Окружная сила — в горизонтальной плоскости.",
                new[] { F("Положение x, мм", x0), F("Крутящий момент T, Н·м", "300"), F("Делительный диаметр d, мм", "200"),
                        F("Угол наклона зуба β, °", "0"), F("Угол зацепления α, °", "20"), F("Модуль m, мм", "2.5"), F("Масса, кг", "0") },
                new[] { C("Момент", TorqueChoice), C("Зацепление", MeshChoice), C("Осевая сила", AxialChoice) }),
            Drive.Bevel => ("Коническое колесо",
                "Ft = 2T/dm, Fr = Ft·tg α·cos δ, Fa = Ft·tg α·sin δ (к большему торцу колеса); момент Fa·dm/2.",
                new[] { F("Положение x, мм", x0), F("Крутящий момент T, Н·м", "200"), F("Средний делительный диаметр dm, мм", "150"),
                        F("Угол делительного конуса δ, °", "30"), F("Угол зацепления α, °", "20"), F("Модуль, мм", "3"), F("Масса, кг", "0") },
                new[] { C("Момент", TorqueChoice), C("Зацепление", MeshChoice), C("Осевая сила", AxialChoice) }),
            Drive.Worm => ("Червячная передача",
                "Червяк: Ft1 = 2T/d1, Fa1 = Ft2 = 2T·u·η/d2. Колесо: Ft2 = 2T/d2, Fa2 = Ft1 = 2T/(u·η·d1). Радиальная Fr = Ft2·tg α.",
                new[] { F("Положение x, мм", x0), F("Крутящий момент T на этом валу, Н·м", "40"), F("Делительный диаметр червяка d1, мм", "50"),
                        F("Делительный диаметр колеса d2, мм", "250"), F("Передаточное число u", "20"), F("КПД η", "0.8"), F("Масса, кг", "0") },
                new[] { C("Вал", new[] { "вал червяка", "вал червячного колеса" }), C("Момент", TorqueChoice), C("Зацепление", MeshChoice), C("Осевая сила", AxialChoice) }),
            Drive.Belt => ("Шкив ремённой передачи",
                "Сила на вал F = k·2T/d: клиновые ремни k ≈ 2.5, плоские 2…3, зубчатые 1.1…1.3. Угол θ — направление силы от вертикали вниз к горизонтали.",
                new[] { F("Положение x, мм", x0), F("Крутящий момент T, Н·м", "100"), F("Диаметр шкива d, мм", "160"), F("Коэффициент k", "2.5"),
                        F("Направление силы θ, °", "0"), F("Масса шкива, кг", "0") },
                new[] { C("Момент", TorqueChoice) }),
            Drive.Chain => ("Звёздочка цепной передачи",
                "Сила на вал Fв = kв·2T/d: горизонтальная передача kв = 1.15, вертикальная 1.05. Угол θ — направление от вертикали вниз.",
                new[] { F("Положение x, мм", x0), F("Крутящий момент T, Н·м", "200"), F("Делительный диаметр звёздочки d, мм", "180"),
                        F("Коэффициент kв", "1.15"), F("Направление силы θ, °", "0"), F("Масса, кг", "0") },
                new[] { C("Момент", TorqueChoice) }),
            _ => ("Полумуфта",
                "Консольная сила от несоосности по ГОСТ 16162: 125·√T (тихоходный вал), 50·√T (быстроходный). Направление неизвестно — задайте наиболее неблагоприятное.",
                new[] { F("Положение x, мм", "0"), F("Крутящий момент T, Н·м", "450"), F("Направление силы θ, °", "0"), F("Масса, кг", "0") },
                new[] { C("Вал", new[] { "тихоходный (125·√T)", "быстроходный (50·√T)" }), C("Момент", TorqueChoice) }),
        };
        var r = await Dialogs.Form(this, title, note, fields, choices);
        if (r is null) return;
        var v = new double[r.Values.Length];
        for (int i = 0; i < v.Length; i++)
            if (!TryParse(r.Values[i], out v[i])) { ShowMessage("Неверное число: «" + fields[i].Label + "».", error: true); return; }
        if (!(v[1] > 0)) { ShowMessage("Крутящий момент должен быть положительным.", error: true); return; }
        double x = v[0] * mm, t = v[1];
        int Choice(string label) => r.Choices[Array.FindIndex(choices, c => c.Label == label)];
        double sign = Choice("Момент") == 0 ? 1 : -1;
        var load = new ShaftLoad { X = x, T = sign * t };
        string summary;
        if (kind is Drive.Spur or Drive.Bevel or Drive.Worm)
        {
            DriveForces f;
            if (kind == Drive.Spur) { f = ShaftGearing.Spur(t, v[2] * mm, v[3], v[4]); load.Module = v[5] * mm; load.Mass = Math.Max(v[6], 0); load.Note = $"колесо d = {v[2]:0}"; }
            else if (kind == Drive.Bevel) { f = ShaftGearing.Bevel(t, v[2] * mm, v[3], v[4]); load.Module = v[5] * mm; load.Mass = Math.Max(v[6], 0); load.Note = $"коническое dm = {v[2]:0}"; }
            else
            {
                bool worm = Choice("Вал") == 0;
                if (!(v[2] > 0 && v[3] > 0 && v[4] > 0 && v[5] > 0)) { ShowMessage("Диаметры, u и η должны быть положительными.", error: true); return; }
                f = ShaftGearing.Worm(t, worm, v[2] * mm, v[3] * mm, v[4], v[5]);
                load.Mass = Math.Max(v[6], 0);
                load.Note = worm ? $"червяк d1 = {v[2]:0}" : $"червячное колесо d2 = {v[3]:0}";
            }
            int up = Choice("Зацепление") == 0 ? -1 : 1, ax = Choice("Осевая сила") == 0 ? 1 : -1;
            load.Fh = f.Ft; load.Fv = up * f.Fr; load.Fa = ax * f.Fa;
            // Момент от осевой силы — в плоскости радиальной силы; знак — по положению зацепления и направлению Fa.
            load.Mv = -up * ax * f.Moment;
            summary = $"Ft = {f.Ft:0} Н, Fr = {f.Fr:0} Н, Fa = {f.Fa:0} Н, Fa·d/2 = {f.Moment:0.#} Н·м";
        }
        else
        {
            double force, theta;
            if (kind == Drive.Belt) { force = ShaftGearing.Belt(t, v[2] * mm, v[3]); theta = v[4]; load.Mass = Math.Max(v[5], 0); load.Note = $"шкив d = {v[2]:0}"; }
            else if (kind == Drive.Chain) { force = ShaftGearing.Chain(t, v[2] * mm, v[3]); theta = v[4]; load.Mass = Math.Max(v[5], 0); load.Note = $"звёздочка d = {v[2]:0}"; }
            else { force = ShaftGearing.Coupling(t, Choice("Вал") == 0); theta = v[2]; load.Mass = Math.Max(v[3], 0); load.Note = "полумуфта"; }
            (load.Fv, load.Fh) = ShaftGearing.Direction(force, theta);
            summary = $"сила на вал {force:0} Н под углом {theta:0}°";
        }
        _doc.Edit(s => s.Loads.Add(load));
        Tables.SelectedIndex = TabLoads;
        _loadsGrid.SelectedItem = _loads.LastOrDefault();
        ShowMessage($"{title}: {summary}, T = {sign * t:0} Н·м. Сумма крутящих моментов на валу должна быть равна нулю.");

        static Dialogs.FormField F(string label, string value) => new(label, value);
        static Dialogs.FormChoice C(string label, string[] options) => new(label, options, 0);
    }

    /// <summary>Проектировочный расчёт: предложить диаметры ступеней, подшипники и шпонки — и применить по согласию.</summary>
    private async Task DesignDiameters()
    {
        if (_doc.Result is null) { ShowMessage("Сначала нужен выполненный расчёт: " + _doc.Error, error: true); return; }
        var q = await Dialogs.Form(this, "Подбор диаметров",
            "Раскладка ступеней (длины, опоры, детали) и нагрузки сохраняются; диаметры подбираются по Mэкв = √(M² + 0.75·T²) и по кручению " +
            "с пониженным [τ]. Затем — ряд Ra40 ГОСТ 6636, подшипники кратно 5 мм, заплечики 2…3.5 мм, подшипники и шпонки по каталогу.",
            new[] { new Dialogs.FormField("[τ] для кручения, МПа (20…30; меньше — диаметры больше)", "25") });
        if (q is null) return;
        if (!TryParse(q.Values[0], out double tau) || tau <= 0) { ShowMessage("Неверное [τ].", error: true); return; }
        ShaftProposal p;
        try { p = ShaftDesigner.Propose(_doc.Shaft, tau * 1e6); }
        catch (Sopromat.Core.Analysis.ModelValidationException ex) { ShowMessage(string.Join(" ", ex.Errors), error: true); return; }

        var lines = new List<string> { $"[σ]и = σ−1/(2·[S]) = {p.AllowBending / 1e6:0} МПа, [τ] = {p.AllowTorsion / 1e6:0} МПа", "" };
        foreach (var st in p.Steps)
            lines.Add($"Ступень {st.Index + 1}: ⌀{st.Current / mm:0.#} → ⌀{st.Proposed / mm:0.#}   (по прочности ≥ {st.Required / mm:0.#}; {st.Reason})");
        lines.Add("");
        foreach (var b in p.Bearings)
            lines.Add($"Опора {(char)('A' + b.Index)}: " + (b.Size is { } sz
                ? $"{sz.Designation} (d{sz.D:0}×D{sz.OuterD:0}, C = {sz.C / 1e3:0.#} кН)" + (double.IsNaN(b.Life) ? "" : $", Lh ≈ {b.Life:0} ч") + $" — {b.Reason}"
                : b.Reason));
        lines.Add("");
        lines.Add("Шпонки пересчитываются по ГОСТ 23360 для новых диаметров. После применения вал проверяется полностью; отменить — Ctrl+Z.");
        int k = await Dialogs.Ask(this, "Подбор диаметров — предложение", string.Join("\n", lines), "Применить", "Отмена");
        if (k != 0) return;
        _doc.Edit(s => ShaftDesigner.Apply(s, p));
        Tables.SelectedIndex = TabSteps;
        ShowMessage("Диаметры, подшипники и шпонки обновлены по проектировочному расчёту — проверьте итоги слева.");
    }
}
