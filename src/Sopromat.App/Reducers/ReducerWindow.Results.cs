using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Sopromat.App.Outline;
using Sopromat.App.Shafts;
using Sopromat.Core.Machine;
using Sopromat.Core.Reducers;
using Sopromat.Core.Shafts;
using Sopromat.Project;
using static Sopromat.App.Editor.Units;
using static Sopromat.App.RibbonKit;

namespace Sopromat.App.Reducers;

/// <summary>«Подробности» результатов редуктора: передачи, проверки валов, крутильные колебания, смазка и тепловой режим.</summary>
public sealed partial class ReducerWindow
{
    /// <summary>Результаты ступени любого вида.</summary>
    private static void StageSummary(DetailsGrid d, StageResult g)
    {
        d.Category("Результаты");
        switch (g.Kind)
        {
            case StageKind.Bevel when g.Bevel is { } b:
                d.Info("de2 / me / z1 / z2", $"{b.De2:0.#} мм / {b.Me:0.###} / {b.Z1} / {b.Z2}");
                d.Info("δ1 / δ2, °", $"{b.Delta1:0.##} / {b.Delta2:0.##}");
                d.Info("Re / b, мм", $"{b.Re:0.#} / {b.B:0}");
                d.Info("Ft / Fr1 / Fa1, Н", $"{b.Ft:0} / {b.Fr1:0} / {b.Fa1:0}");
                d.Info("σH / [σH], МПа", $"{b.SigmaH:0} / {b.AllowH:0}", !b.ContactOk);
                d.Info("σF1, σF2 / [σF], МПа", $"{b.SigmaF1:0}, {b.SigmaF2:0} / {b.AllowF1:0}, {b.AllowF2:0}", !b.BendingOk);
                break;
            case StageKind.Worm when g.Worm is { } w:
                d.Info("aw / m / q / z1 / z2", $"{w.Aw:0.#} мм / {w.Module} / {w.Q} / {w.Z1} / {w.Z2}");
                d.Info("γ / vs", $"{w.Gamma:0.##}° / {w.Vs:0.00} м/с");
                d.Info("КПД η", w.Efficiency.ToString("0.###", Culture));
                d.Info("Ft2 = Fa1 / Ft1 = Fa2 / Fr, Н", $"{w.Ft2:0} / {w.Ft1:0} / {w.Fr:0}");
                d.Info("σH / [σH], МПа", $"{w.SigmaH:0} / {w.AllowH:0}", !w.ContactOk);
                d.Info("σF / [σF], МПа", $"{w.SigmaF:0} / {w.AllowF:0}", !w.BendingOk);
                d.Info("Потери, Вт", w.HeatLoss.ToString("0", Culture));
                break;
            case StageKind.Cylindrical when g.Cylindrical is { } c:
                d.Info("aw / m / z1 / z2", $"{c.Aw:0.##} мм / {c.Module} / {c.Z1} / {c.Z2}");
                if (c.Beta > 0) d.Info("β", $"{c.Beta:0.###}°");
                d.Info("d1 / d2, мм", $"{c.D1:0.##} / {c.D2:0.##}");
                d.Info("b1 / b2, мм", $"{c.B1:0} / {c.B2:0}");
                d.Info("Ft / Fr / Fa, Н", $"{c.Ft:0} / {c.Fr:0} / {c.Fa:0}");
                d.Info("v / степень точности", $"{c.V:0.00} м/с / {c.Accuracy}");
                d.Info("σH / [σH], МПа", $"{c.SigmaH:0} / {c.AllowH:0}", !c.ContactOk);
                d.Info("σF1 / [σF1], МПа", $"{c.SigmaF1:0} / {c.AllowF1:0}", c.SigmaF1 > c.AllowF1);
                d.Info("σF2 / [σF2], МПа", $"{c.SigmaF2:0} / {c.AllowF2:0}", c.SigmaF2 > c.AllowF2);
                break;
        }
        foreach (var n in g.Notes) d.Note(n);
    }

    private string GearResultDetails(DetailsGrid d, int k)
    {
        if (_doc.Result?.Gears.ElementAtOrDefault(k) is { } g)
        {
            var kin = _doc.Result.Kinematics;
            d.Category("Нагрузка");
            d.Info("T1 / n1", $"{kin[k].T:0.#} Н·м / {kin[k].N:0.#} об/мин");
            d.Info("Вид / КПД ступени", $"{g.KindName} / {g.Efficiency:0.###}");
            StageSummary(d, g);
        }
        else d.Note(_doc.Error ?? "Расчёт не выполнен.", error: true);
        return $"Передача {k + 1}";
    }

    private string LubricationDetails(DetailsGrid d)
    {
        const string title = "Смазка и тепловой режим";
        if (_doc.Result?.Lubrication is not { } l) { d.Note(_doc.Error ?? "Расчёт не выполнен.", error: true); return title; }
        d.Category("Требования ступеней");
        foreach (var s in l.Stages)
            d.Info($"Ступень {s.Stage} ({Drive.KindName(s.Kind)})", $"{(s.Kind == StageKind.Worm ? "vs" : "v")} = {s.Speed:0.##} м/с, σH = {s.SigmaH:0} МПа → ν40 ≥ {s.Viscosity:0} мм²/с",
                s.Kind != StageKind.Worm && s.Speed > 12.5);
        d.Category("Масло и ванна");
        d.Info("Масло", $"{l.Oil} (ν40 ≈ {l.OilGradeViscosity:0} мм²/с)");
        d.Info("Объём ванны, л", $"{l.Volume.min:0.#} … {l.Volume.max:0.#}");
        d.Info("Погружение колеса, мм", $"{l.Immersion.min:0} … {l.Immersion.max:0}");
        if (l.Thermal is { } t)
        {
            d.Category("Тепловой режим (червячная)");
            d.Info("Потери, Вт", t.Loss.ToString("0", Culture));
            d.Info("Площадь корпуса, м²", t.Area.ToString("0.###", Culture));
            d.Info("Температура масла, °C", $"{t.Temperature:0} (≤ {t.Allowable:0})", !t.Ok);
            d.Info("С вентилятором, °C", t.TemperatureWithFan.ToString("0", Culture), !t.FanEnough);
        }
        foreach (var n in l.Notes) d.Note(n, error: !l.Ok);
        d.Note("Вязкость — по таблицам П. Ф. Дунаева (σH и окружная скорость; червячные — скорость скольжения). Ванна 0.4…0.8 л/кВт на ступень.");
        return title;
    }

    private string TorsionDetails(DetailsGrid d)
    {
        var res = _doc.Result;
        if (res?.Torsion is not { } t) { d.Note(res?.TorsionError ?? _doc.Error ?? "Расчёт не выполнен.", error: true); return "Крутильные колебания"; }
        d.Category("Модель (приведена к входному валу)");
        foreach (var m in t.Masses) d.Info(m.Name, $"J = {m.J:0.#####} кг·м²");
        foreach (var k in t.Springs) d.Info(k.Name, $"k = {k.K:0.###e0} Н·м/рад");
        d.Category("Собственные частоты");
        foreach (var m in t.Modes)
            d.Info($"f{m.Number}, Гц", $"{m.Frequency:0.#}" + (m.Nearest is { } e ? $" (ближайшее: {e.Name.ToLowerInvariant()} {e.Frequency:0.#} Гц, {100 * e.Margin:0} %)" : ""),
                m.Nearest is { } e2 && e2.Margin < t.RequiredMargin);
        d.Category("Возбуждение");
        foreach (var e in t.Excitations) d.Info(e.Name, $"{e.Frequency:0.##} Гц");
        if (t.Ok) d.Note($"Резонансов нет: собственные частоты отстроены от возбуждающих не менее чем на {100 * t.RequiredMargin:0} %.");
        foreach (var x in t.Resonances) d.Note(x, error: true);
        foreach (var x in t.Warnings) d.Note("⚠ " + x + " Частота вращения возбуждает слабо — предупреждение.");
        d.Note("Сдвинуть частоты: жёсткость муфт (упругая — ниже), моменты инерции, диаметры валов.");
        return "Крутильные колебания";
    }

    private void ShaftChecks(DetailsGrid d, int i)
    {
        var res = _doc.Result;
        d.Category("Проверки");
        if (res?.Shafts.ElementAtOrDefault(i) is not { } r) { d.Note(res?.ShaftErrors.ElementAtOrDefault(i) ?? _doc.Error ?? "Расчёт не выполнен.", error: true); return; }
        d.Info("Статика σэкв max / [σ], МПа", $"{r.Sections.Max(c => c.SigmaEq) / 1e6:0.0} / {r.AllowableStress / 1e6:0}", !r.StaticOk);
        d.Info("Выносливость S min / [S]", r.Critical is null ? "—" : $"{r.Critical.S:0.00} / {r.RequiredFatigueSafety:0.0#}", !r.FatigueOk);
        foreach (var b in r.Bearings)
            d.Info($"Подшипник {b.Name}", double.IsNaN(b.Lh) ? "—" : $"Lh = {b.Lh:0} ч (≥ {b.RequiredLh:0})", !(b.LifeOk && b.SlopeOk));
        foreach (var j in r.Joints) d.Info(j.Name, j.Ok ? "OK" : "не проходит", !j.Ok);
        if (r.Stiffness is { } st)
            d.Info("Жёсткость", st.DeflectionOk && st.TwistOk && st.CriticalOk ? "OK" : "не обеспечена", !(st.DeflectionOk && st.TwistOk && st.CriticalOk));
    }

    private string ShaftResultDetails(DetailsGrid d, int i)
    {
        ShaftChecks(d, i);
        if (_doc.Result?.Shafts.ElementAtOrDefault(i) is { } r) foreach (var w in r.Warnings) d.Note("⚠ " + w);
        return $"Вал {i + 1}: проверки";
    }
}
