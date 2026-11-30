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

/// <summary>«Подробности» модуля «Редуктор»: свойства и результаты выбранного узла дерева.</summary>
public sealed partial class ReducerWindow
{
    private void Num(DetailsGrid d, string label, double value, Func<double, string?> check, Action<Reducer, double> apply, string? emptyMeans = null, string? tip = null, double scale = 1)
        => d.Number(label, value, scale, check, x => _doc.Edit(r => apply(r, x)), DetailsError, tip: tip, emptyMeans: emptyMeans);

    private void DetailsError(string text) { ShowMessage(text, error: true); RefreshDetails(); }

    /// <summary>Привод: мощность и частота на выходе → двигатель АИР, u ступеней, T1, n1, J ротора.</summary>
    private void DriveDetails(DetailsGrid d, Reducer r)
    {
        d.Category("Привод (подбор двигателя)");
        Num(d, "Мощность на выходе, кВт", r.OutputPower, Positive, (x, v) => x.OutputPower = v, scale: 1e3, emptyMeans: "не задана");
        Num(d, "Частота выходного вала, об/мин", r.OutputSpeed, Positive, (x, v) => x.OutputSpeed = v, emptyMeans: "не задана");
        if (r.Motor.Length > 0 && Drive.Motors.FirstOrDefault(m => m.Designation == r.Motor) is { } motor)
        {
            d.Info("Двигатель", $"{motor.Designation}: {motor.Power / 1e3:0.##} кВт, {motor.Speed:0} об/мин, Tном = {motor.Torque:0.#} Н·м, вал ⌀{motor.ShaftD:0}");
            try
            {
                var dr = Drive.Select(r.OutputPower, r.OutputSpeed, r.Stages.Select(s => s.Kind).ToList());
                d.Info("Pтр / η привода", $"{dr.RequiredPower / 1e3:0.##} кВт / {dr.Efficiency:0.###}");
                foreach (var o in dr.Options)
                    d.Info($"  {o.Motor.SyncSpeed} об/мин", $"{o.Motor.Designation}, u = {o.U:0.##} ({string.Join(" × ", o.StageRatios.Select(x => x.ToString("0.##", Culture)))})" +
                        (o.Recommended ? "" : o.Feasible ? " — вне рекомендуемых" : " — невозможно"), !o.Feasible);
                foreach (var n in dr.Notes) d.Note(n);
            }
            catch (ArgumentException ex) { d.Note(ex.Message, error: true); }
        }
        d.Actions(("Подобрать двигатель и u ступеней", PickDrive));
        d.Note("Двигатель — наименьший АИР с P ≥ Pвых/η; частота — при которой u ступеней в рекомендуемых пределах (цилиндрическая 2.5…5.6, " +
               "коническая 2…4, червячная 10…50). Геометрия передач и валы подбираются заново.");
    }

    private static readonly string[] CouplingKinds = { "упругая втулочно-пальцевая (МУВП)", "зубчатая" };

    private void PickCouplings()
    {
        List<string> notes = new();
        _doc.Edit(x => notes = ReducerAnalysis.SelectCouplings(x));
        var r = _doc.Reducer;
        ShowMessage(notes.Count > 0 ? string.Join(" ", notes) : $"Муфты: вход — {r.InputCouplingName}, выход — {r.OutputCouplingName}.", notes.Any(n => n.Contains("Нет муфты")));
    }

    private void PickDrive()
    {
        var r = _doc.Reducer;
        if (!(r.OutputPower > 0) || !(r.OutputSpeed > 0)) { ShowMessage("Задайте мощность и частоту вращения на выходе.", error: true); return; }
        string? error = null;
        _doc.Edit(x =>
        {
            try { ReducerAnalysis.ApplyDrive(x, x.OutputPower, x.OutputSpeed); }
            catch (ArgumentException ex) { error = ex.Message; throw; }
        });
        if (error is null) ShowMessage($"Двигатель {_doc.Reducer.Motor}, n1 = {_doc.Reducer.N1:0} об/мин, T1 = {_doc.Reducer.T1:0.#} Н·м.");
    }

    private static string? Positive(double v) => v > 0 ? null : "должно быть положительным.";

    private string BuildDetails(DetailsGrid d, string key)
    {
        var r = _doc.Reducer; var res = _doc.Result;
        int i;
        if ((i = Index(key, StagePrefix)) >= 0 && i < r.Stages.Count) return StageDetails(d, i);
        if ((i = Index(key, ShaftPrefix)) >= 0 && i < r.Shafts.Count) return ShaftDetails(d, i);
        if ((i = Index(key, GearResultPrefix)) >= 0) return GearResultDetails(d, i);
        if ((i = Index(key, ShaftResultPrefix)) >= 0) return ShaftResultDetails(d, i);
        if (key == KeyTorsion) return TorsionDetails(d);
        if (key == KeyLubrication) return LubricationDetails(d);
        switch (key)
        {
            case KeyRoot:
                d.Category("Определение");
                d.Field("Название", r.Name, t => { if (!string.IsNullOrWhiteSpace(t)) _doc.Edit(x => x.Name = t.Trim()); });
                d.Info("Ступени", string.Join(" + ", r.Stages.Select(x => x.Kind switch { StageKind.Bevel => "коническая", StageKind.Worm => "червячная", _ => "цилиндрическая" })));
                if (res is not null)
                {
                    d.Category("Итог");
                    d.Info("Передаточное число", res.TotalRatio.ToString("0.###", Culture));
                    d.Info("КПД", res.Efficiency.ToString("0.###", Culture));
                    d.Info("Выход: T, Н·м / n, об/мин", $"{res.Kinematics[^1].T:0.#} / {res.Kinematics[^1].N:0.#}");
                    d.Info("Проверки", res.AllOk ? "все пройдены" : "есть непройденные", !res.AllOk);
                }
                else d.Note(_doc.Error ?? "", error: true);
                d.Actions(("Пояснительная записка…", () => _ = ExportNote()), ("Пересоздать валы", RecreateShafts));
                return $"Редуктор «{r.Name}»";
            case KeyInput:
                DriveDetails(d, r);
                d.Category("Вход");
                // Ручной ввод момента или частоты отменяет подобранный двигатель.
                Num(d, "Момент T1, Н·м", r.T1, Positive, (x, v) => { x.T1 = v; x.Motor = ""; });
                Num(d, "Частота n1, об/мин", r.N1, Positive, (x, v) => { x.N1 = v; x.Motor = ""; });
                d.Category("Работа");
                Num(d, "Ресурс Lh, ч", r.Life, Positive, (x, v) => x.Life = v);
                Num(d, "Коэффициент KA", r.KA, v => v >= 1 ? null : "не меньше 1.", (x, v) => x.KA = v, tip: "Внешняя динамическая нагрузка: электродвигатель 1, ДВС 1.25…1.5");
                Num(d, "КПД ступени", r.StageEfficiency, v => v > 0.5 && v <= 1 ? null : "от 0.5 до 1.", (x, v) => x.StageEfficiency = v, tip: "Зацепление и пара подшипников: 0.96…0.98");
                d.Category("Концы валов");
                d.YesNo("Вход — муфта", r.InputCoupling, v => _doc.Edit(x => x.InputCoupling = v));
                if (r.InputCoupling)
                {
                    d.Choice("Вход: вид муфты", CouplingKinds, (int)r.InputCouplingKind, i => _doc.Edit(x => { x.InputCouplingKind = (CouplingKind)i; ReducerAnalysis.SelectCouplings(x); }));
                    d.Info("Вход: муфта", r.InputCouplingName.Length > 0 ? r.InputCouplingName : "не подобрана");
                }
                Num(d, "Вход: положение, мм", r.InputX, v => v >= 0 ? null : "не отрицательно.", (x, v) => x.InputX = v, scale: mm);
                d.YesNo("Выход — муфта", r.OutputCoupling, v => _doc.Edit(x => x.OutputCoupling = v));
                if (r.OutputCoupling)
                {
                    d.Choice("Выход: вид муфты", CouplingKinds, (int)r.OutputCouplingKind, i => _doc.Edit(x => { x.OutputCouplingKind = (CouplingKind)i; ReducerAnalysis.SelectCouplings(x); }));
                    d.Info("Выход: муфта", r.OutputCouplingName.Length > 0 ? r.OutputCouplingName : "не подобрана");
                }
                Num(d, "Выход: положение, мм", r.OutputX, v => v >= 0 ? null : "не отрицательно.", (x, v) => x.OutputX = v, scale: mm);
                if (r.InputCoupling || r.OutputCoupling) d.Actions(("Подобрать муфты", PickCouplings));
                d.Note($"Муфта — наименьшая с Tном ≥ {Couplings.ServiceFactor}·T, отверстиями под оба вала и допустимой частотой; её крутильная жёсткость — в расчёт колебаний. " +
                       "Консольная сила от несоосности (ГОСТ 16162): 50·√T на быстроходном, 125·√T на тихоходном валу. Шкив или звёздочку задайте нагрузкой в модуле «Вал».");
                d.Category("Крутильные колебания");
                Num(d, "J двигателя, кг·м²", r.MotorInertia, Positive, (x, v) => x.MotorInertia = v, tip: "Ротор асинхронного двигателя 4 кВт — около 0.01…0.02");
                Num(d, "J приводимой машины, кг·м²", r.LoadInertia, Positive, (x, v) => x.LoadInertia = v, tip: "Приведено к выходному валу редуктора");
                Num(d, "Жёсткость входной муфты, Н·м/рад", r.InputCouplingStiffness, v => v >= 0 ? null : "не отрицательна.", (x, v) => { x.InputCouplingStiffness = v; x.InputCouplingName = ""; },
                    emptyMeans: "жёсткая", tip: "Упругая втулочно-пальцевая — 10³…10⁴");
                Num(d, "Жёсткость выходной муфты, Н·м/рад", r.OutputCouplingStiffness, v => v >= 0 ? null : "не отрицательна.", (x, v) => { x.OutputCouplingStiffness = v; x.OutputCouplingName = ""; }, emptyMeans: "жёсткая");
                return "Кинематика и нагрузка";
            case KeySolution or KeyKinematics:
                d.Category("Кинематика");
                if (res is null) { d.Note(_doc.Error ?? "Расчёт не выполнен.", error: true); return "Кинематика"; }
                foreach (var k in res.Kinematics)
                    d.Info($"Вал {k.Index + 1}", $"T = {k.T:0.#} Н·м, n = {k.N:0.#} об/мин, P = {k.Power / 1e3:0.##} кВт");
                d.Info("u общее / КПД", $"{res.TotalRatio:0.###} / {res.Efficiency:0.###}");
                d.Category("Проверки");
                d.Info("Передачи", res.GearsOk ? "OK" : "не проходят", !res.GearsOk);
                d.Info("Валы", res.ShaftsOk ? "OK" : "не проходят", !res.ShaftsOk);
                d.Info("Крутильные колебания", res.TorsionOk ? "резонансов нет" : "резонанс", !res.TorsionOk);
                return key == KeySolution ? "Решение" : "Кинематика";
        }
        return "—";
    }

    private static readonly string[] Treatments = { "улучшение", "объёмная закалка", "закалка ТВЧ", "цементация" };

    private static readonly string[] StageKinds = { "цилиндрическая", "коническая прямозубая", "червячная" };
    private static readonly string[] WormMaterials = { "оловянная бронза БрО10Ф1", "безоловянная бронза БрА9Ж3Л", "чугун СЧ15" };

    private string StageDetails(DetailsGrid d, int k)
    {
        var st = _doc.Reducer.Stages[k];
        ReducerStage S(Reducer r) => r.Stages[k];
        d.Category("Определение");
        d.Choice("Вид передачи", StageKinds, (int)st.Kind, i => _doc.Edit(r =>
        {
            var kind = (StageKind)i;
            S(r).Kind = kind; S(r).Module = 0; S(r).Z1 = S(r).Z2 = 0; S(r).Width = 0; S(r).X1 = S(r).X2 = 0;
            S(r).U = kind switch { StageKind.Worm => Math.Max(S(r).U, 16), StageKind.Bevel => Math.Min(S(r).U, 3.15), _ => Math.Min(S(r).U, 5) };
            if (kind == StageKind.Bevel && k == 0) S(r).Placement = GearPlacement.Cantilever;
            ReducerAnalysis.CreateShafts(r);   // компоновка валов зависит от вида передачи
        }));
        var (uMin, uMax) = st.Kind switch { StageKind.Worm => (8.0, 80.0), StageKind.Bevel => (1.0, 6.3), _ => (1.0, 8.0) };
        Num(d, "Передаточное число u", st.U, v => v >= uMin && v <= uMax ? null : $"от {uMin} до {uMax}.", (r, v) => S(r).U = v);
        if (st.Kind == StageKind.Cylindrical)
        {
            Num(d, "Угол наклона β, °", st.Beta, v => v >= 0 && v <= 25 ? null : "от 0 до 25.", (r, v) => S(r).Beta = v, tip: "0 — прямозубая; косозубая 8…18°");
            Num(d, "ψba = b/aw", st.PsiBa, v => v >= 0.1 && v <= 0.8 ? null : "от 0.1 до 0.8.", (r, v) => S(r).PsiBa = v);
        }
        if (st.Kind == StageKind.Bevel) Num(d, "Kbe = b/Re", st.Kbe, v => v >= 0.2 && v <= 0.35 ? null : "от 0.2 до 0.35.", (r, v) => S(r).Kbe = v);
        if (st.Kind != StageKind.Worm)
            d.Choice("Расположение колёс", new[] { "симметрично", "несимметрично", "консольно" }, (int)st.Placement, i => _doc.Edit(r => S(r).Placement = (GearPlacement)i));
        d.Choice(st.Kind == StageKind.Worm ? "Осевая сила на червяке" : "Осевая сила на шестерне", new[] { "вправо (+x)", "влево (−x)" }, st.AxialSign >= 0 ? 0 : 1,
            i => _doc.Edit(r => S(r).AxialSign = i == 0 ? 1 : -1));
        d.Category("Материалы");
        if (st.Kind == StageKind.Worm)
        {
            d.Info("Червяк", "сталь, закалка HRC ≥ 45, шлифование");
            d.Choice("Венец колеса", WormMaterials, (int)st.WormMaterial, i => _doc.Edit(r => S(r).WormMaterial = (WormWheelMaterial)i));
            d.Choice("q", WormGears.Qs.Select(x => x.ToString(Culture)).ToArray(), Math.Max(0, Array.IndexOf(WormGears.Qs, st.Q)), i => _doc.Edit(r => S(r).Q = WormGears.Qs[i]));
        }
        else
        {
            d.Choice("Шестерня: обработка", Treatments, (int)st.Pinion.Treatment, i => _doc.Edit(r => S(r).Pinion = S(r).Pinion with { Treatment = (GearTreatment)i, Hardness = i == 0 ? 280 : 50 }));
            Num(d, "Шестерня: твёрдость", st.Pinion.Hardness, Positive, (r, v) => S(r).Pinion = S(r).Pinion with { Hardness = v }, tip: "HB для улучшения, HRC для закалки");
            d.Choice("Колесо: обработка", Treatments, (int)st.Wheel.Treatment, i => _doc.Edit(r => S(r).Wheel = S(r).Wheel with { Treatment = (GearTreatment)i, Hardness = i == 0 ? 250 : 48 }));
            Num(d, "Колесо: твёрдость", st.Wheel.Hardness, Positive, (r, v) => S(r).Wheel = S(r).Wheel with { Hardness = v });
        }
        d.Category("Геометрия (пусто — подобрать)");
        Num(d, st.Kind == StageKind.Bevel ? "Внешний модуль me, мм" : "Модуль m, мм", st.Module, v => v >= 0 ? null : "не отрицателен.", (r, v) => S(r).Module = v, emptyMeans: "подобрать");
        Num(d, st.Kind == StageKind.Worm ? "z1 (заходность)" : "z1", st.Z1, v => v >= 0 ? null : "не отрицательно.", (r, v) => S(r).Z1 = (int)Math.Round(v), emptyMeans: "подобрать");
        Num(d, "z2", st.Z2, v => v >= 0 ? null : "не отрицательно.", (r, v) => S(r).Z2 = (int)Math.Round(v), emptyMeans: "подобрать");
        if (st.Kind == StageKind.Cylindrical)
        {
            Num(d, "Ширина колеса b2, мм", st.Width, v => v >= 0 ? null : "не отрицательна.", (r, v) => S(r).Width = v, emptyMeans: "ψba·aw");
            Num(d, "Смещение x1", st.X1, _ => null, (r, v) => S(r).X1 = v);
            Num(d, "Смещение x2", st.X2, _ => null, (r, v) => S(r).X2 = v);
        }
        if (st.Kind == StageKind.Worm)
            Num(d, "Смещение колеса x", st.X2, v => Math.Abs(v) <= 1 ? null : "от −1 до 1.", (r, v) => S(r).X2 = v, tip: "aw = 0.5·m·(q + z2 + 2x); при подборе — до стандартного aw по ГОСТ 2144");
        d.Category("Размещение на валах");
        Num(d, $"{(st.Kind == StageKind.Worm ? "Червяк" : "Шестерня")} на валу {k + 1}, x, мм", st.PinionX, v => v >= 0 ? null : "не отрицательно.", (r, v) => S(r).PinionX = v, scale: mm);
        Num(d, $"Колесо на валу {k + 2}, x, мм", st.WheelX, v => v >= 0 ? null : "не отрицательно.", (r, v) => S(r).WheelX = v, scale: mm);
        if (_doc.Result?.Gears.ElementAtOrDefault(k) is { } g) StageSummary(d, g);
        d.Actions(("Подобрать геометрию заново", () => _doc.Edit(r => { S(r).Module = 0; S(r).Z1 = S(r).Z2 = 0; S(r).Width = 0; S(r).X1 = S(r).X2 = 0; })),
            ("Зафиксировать подобранную", () =>
            {
                if (_doc.Result?.Gears.ElementAtOrDefault(k) is not { } gg) return;
                _doc.Edit(r =>
                {
                    S(r).Module = gg.Module; S(r).Z1 = gg.Z1; S(r).Z2 = gg.Z2;
                    if (gg.Kind == StageKind.Cylindrical) { S(r).Width = gg.B2; S(r).X1 = gg.X1; S(r).X2 = gg.X2; S(r).Beta = gg.Beta; }
                    if (gg.Kind == StageKind.Worm) S(r).X2 = gg.X2;   // смещение даёт стандартное aw — без него aw изменится
                });
            }));
        return $"Ступень {k + 1}";
    }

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
        d.Note("Сдвинуть частоты: жёсткость муфт (упругая — ниже), моменты инерции, диаметры валов.");
        return "Крутильные колебания";
    }

    private string ShaftDetails(DetailsGrid d, int i)
    {
        var s = _doc.Reducer.Shafts[i];
        d.Category("Определение");
        d.Field("Название", s.Name, t => { if (!string.IsNullOrWhiteSpace(t)) _doc.Edit(r => r.Shafts[i].Name = t.Trim()); });
        d.Info("Длина, мм", (s.Length / mm).ToString("0.#", Culture));
        d.Info("Ступени ⌀, мм", string.Join(" / ", s.Steps.Select(x => (x.Diameter / mm).ToString("0.#", Culture))));
        d.Info("Материал", $"{s.Material.Name}, σв = {s.Material.UltimateStrength / 1e6:0} МПа");
        d.Info("Подшипники", string.Join(", ", s.Bearings.Select(b => b.Designation.Length > 0 ? b.Designation : "?")));
        d.Info("Соединения", s.Joints.Count.ToString());
        if (_doc.Result?.LoadedShafts.ElementAtOrDefault(i) is { } ls)
        {
            d.Category("Нагрузки от передач (авто)");
            foreach (var l in ls.Loads.Where(l => l.Note.StartsWith(ReducerAnalysis.AutoTag)))
                d.Info(l.Note[ReducerAnalysis.AutoTag.Length..].Trim() + $", x = {l.X / mm:0.#}",
                    $"T {l.T:0.#}" + (l.Fh != 0 ? $", Fг {l.Fh:0}" : "") + (l.Fv != 0 ? $", Fв {l.Fv:0}" : "") + (l.Fa != 0 ? $", Fa {l.Fa:0}" : ""));
        }
        ShaftChecks(d, i);
        d.Actions(("Открыть в модуле «Вал»…", () => OpenShaft(i)), ("Подобрать диаметры", () => DesignShaft(i)), ("Эскиз DXF…", () => _ = ExportDxf(i)));
        d.Note("Двойной щелчок по валу в дереве — модуль «Вал»: ступени, галтели, соединения, подшипники. Изменения возвращаются в редуктор.");
        return $"Вал {i + 1}";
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
