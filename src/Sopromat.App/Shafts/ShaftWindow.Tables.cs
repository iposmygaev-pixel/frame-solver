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

/// <summary>Модуль «Вал»: таблицы ввода и результатов, итоги слева, выбор элементов по чертежу.</summary>
public sealed partial class ShaftWindow
{
    // ================= Таблицы =================

    private void BuildTables()
    {
        StepsGrid = GridFactory.Grid(_steps).Text("№", nameof(StepRow.No), true, 36).Text("от x, мм", nameof(StepRow.Start), true, 60)
            .Text("Длина, мм", nameof(StepRow.Length), width: 70).Text("⌀, мм", nameof(StepRow.Diameter), width: 60)
            .Text("⌀ отв., мм", nameof(StepRow.Bore), width: 70)
            .Text("Галтель r → след., мм", nameof(StepRow.Fillet), width: 140)
            .Text("Фаска слева, мм", nameof(StepRow.ChamferLeft), width: 100).Text("Фаска справа, мм", nameof(StepRow.ChamferRight), width: 100);
        _jointsGrid = GridFactory.Grid(_joints).Text("№", nameof(JointRow.No), true, 36)
            .Combo("Вид", nameof(JointRow.Kind), () => JointRow.Kinds, 160)
            .Text("от x, мм", nameof(JointRow.Start), width: 60).Text("Длина, мм", nameof(JointRow.Length), width: 70)
            .Text("Ширина b, мм", nameof(JointRow.Width), width: 80).Text("Глубина t, мм", nameof(JointRow.Depth), width: 80)
            .Combo("Паз выполнен", nameof(JointRow.Cutter), () => JointRow.Cutters, 120)
            .Text("h шпонки, мм", nameof(JointRow.KeyHeight), width: 80).Text("z шлицев", nameof(JointRow.Teeth), width: 60)
            .Text("⌀ ступицы, мм", nameof(JointRow.HubDiameter), width: 90)
            .Text("Примечание", nameof(JointRow.Note), width: 160);
        _bearingsGrid = GridFactory.Grid(_bearings).Text("Опора", nameof(BearingRow.Name), true, 50)
            .Text("x, мм", nameof(BearingRow.X), width: 70).Check("Осевая (фикс.)", nameof(BearingRow.Axial), 100)
            .Combo("Подшипник (каталог)", nameof(BearingRow.Designation), BearingRow.Catalog, 120)
            .Combo("Тип", nameof(BearingRow.Kind), () => BearingRow.Kinds, 220)
            .Text("C, кН", nameof(BearingRow.C), width: 60).Text("C0, кН", nameof(BearingRow.C0), width: 60)
            .Text("e", nameof(BearingRow.E), width: 50).Text("Y", nameof(BearingRow.Y), width: 50)
            .Text("Примечание", nameof(BearingRow.Note), width: 160);
        _loadsGrid = GridFactory.Grid(_loads).Text("№", nameof(LoadRow.No), true, 36).Text("x, мм", nameof(LoadRow.X), width: 60)
            .Text("Fв, Н", nameof(LoadRow.Fv), width: 70).Text("Fг, Н", nameof(LoadRow.Fh), width: 70).Text("Fa, Н", nameof(LoadRow.Fa), width: 70)
            .Text("Mв, Н·м", nameof(LoadRow.Mv), width: 70).Text("Mг, Н·м", nameof(LoadRow.Mh), width: 70)
            .Text("T, Н·м", nameof(LoadRow.T), width: 70).Text("Масса, кг", nameof(LoadRow.Mass), width: 70)
            .Text("Модуль m, мм", nameof(LoadRow.Module), width: 80).Text("Примечание", nameof(LoadRow.Note), width: 160);
        ChecksGrid = GridFactory.Grid(Checks, readOnly: true).Text("x, мм", "X", true, 54).Text("Сечение", "Name", true, 200)
            .Text("⌀, мм", "D", true, 50).Text("M, Н·м", "M", true, 60).Text("T, Н·м", "T", true, 60)
            .Text("σэкв, МПа", "SigmaEq", true, 70).Text("nт", "StaticSafety", true, 44)
            .Text("Kσ", "KSigma", true, 44).Text("Kτ", "KTau", true, 44).Text("KσD", "KSigmaD", true, 48).Text("KτD", "KTauD", true, 48)
            .Text("Sσ", "SSigma", true, 48).Text("Sτ", "STau", true, 48).Text("S", "S", true, 48).Text("Итог", "Status", true, 110);
        ChecksGrid.LoadingRow += (_, e) => e.Row.Background = (e.Row.DataContext as SectionCheckRow)?.Bad == true ? Palette.RowExceeded : Brushes.Transparent;
        ChecksGrid.SelectionChanged += (_, _) =>
        {
            if (_updating) return;
            View.SelectedX = (ChecksGrid.SelectedItem as SectionCheckRow)?.XValue;
            View.InvalidateVisual();
            RefreshSummary();
        };
        var jointsCheckGrid = GridFactory.Grid(_jointChecks, readOnly: true).Text("Соединение", "Name", true, 220).Text("T, Н·м", "T", true, 60)
            .Text("lp, мм", "Length", true, 50).Text("σсм, МПа", "Crush", true, 70).Text("[σ]см", "AllowCrush", true, 54)
            .Text("τср, МПа", "Shear", true, 70).Text("[τ]ср", "AllowShear", true, 54)
            .Text("p треб., МПа", "Pressure", true, 80).Text("Натяг ≥, мкм", "Interference", true, 80)
            .Text("Посадка (натяг, мкм)", "Fit", true, 130)
            .Text("Итог", "Status", true, 70).Text("Пояснение", "Detail", true, 400);
        var bearingsCheckGrid = GridFactory.Grid(_bearingChecks, readOnly: true).Text("Опора", "Name", true, 70).Text("x, мм", "X", true, 54)
            .Text("Rв, Н", "Rv", true, 60).Text("Rг, Н", "Rh", true, 60).Text("Fr, Н", "Fr", true, 60)
            .Text("S, Н", "S", true, 54).Text("Fa, Н", "Fa", true, 54)
            .Text("X / Y", "XY", true, 70).Text("P, Н", "P", true, 60).Text("C, кН", "C", true, 54)
            .Text("Lh, ч", "Lh", true, 70).Text("[Lh], ч", "RequiredLh", true, 60)
            .Text("θ, мрад", "Slope", true, 60).Text("[θ], мрад", "AllowSlope", true, 66).Text("Итог", "Status", true, 70)
            .Text("Примечание", "Note", true, 200);
        var stiffnessGrid = GridFactory.Grid(_stiffness, readOnly: true).Text("Проверка", "Name", true, 300)
            .Text("Значение", "Value", true, 120).Text("Допускаемое", "Allowable", true, 120).Text("Итог", "Status", true, 80);
        foreach (var g in new[] { jointsCheckGrid, bearingsCheckGrid, stiffnessGrid })
            g.LoadingRow += (_, e) => e.Row.Background = e.Row.DataContext switch
            {
                JointCheckRow { Bad: true } or BearingCheckRow { Bad: true } or StiffnessRow { Bad: true } => Palette.RowExceeded,
                _ => Brushes.Transparent,
            };

        _material = new StackPanel { Spacing = 4, Margin = new Thickness(6) };
        Tables.ItemsSource = new[]
        {
            TableTab("Ступени", StepsGrid, "Ступени слева направо. Галтель — радиус перехода к следующей ступени; фаски — на торцах."),
            TableTab("Соединения", _jointsGrid, "Шпонки, шлицы, посадки, канавки: снижают выносливость (концентрация напряжений), пазы — и момент сопротивления."),
            TableTab("Опоры", _bearingsGrid, "Подшипники. Осевую силу воспринимает одна опора — отметьте её."),
            TableTab("Нагрузки", _loadsGrid, "Fв — в вертикальной плоскости (вниз — минус), Fг — в горизонтальной, Fa — осевая. T: подводимый — плюс, снимаемый — минус; сумма T = 0."),
            new TabItem { Header = "Материал и запасы", Content = new ScrollViewer { Content = _material } },
            TableTab("Проверка сечений", ChecksGrid, "Статика: Kп·σэкв ≤ [σ] = σт/n, σэкв = √(σ² + 4τ²) (nт — с учётом Kп). Выносливость: S = Sσ·Sτ/√(Sσ² + Sτ²) ≥ [S]. Щелчок по строке — сечение на схеме и подробности слева."),
            TableTab("Шпонки и посадки", jointsCheckGrid,
                "Шпонка: σсм = 2T/(d·lp·(h − t1)) ≤ [σ]см, τср = 2T/(d·b·lp) ≤ [τ]ср. Шлицы: σсм = 2T/(0.75·z·h·l·dср). Посадка: требуемые давление и натяг (Ляме)."),
            TableTab("Подшипники", bearingsCheckGrid,
                "Реакции и ресурс: P = (X·Fr + Y·Fa)·Kб, L10 = (C/P)^p (p = 3 — шарики, 10/3 — ролики), Lh = 10⁶·L10/(60·n). Угол поворота ≤ [θ]."),
            TableTab("Жёсткость", stiffnessGrid,
                "Прогиб в пролёте ≤ [f]/l·l, под колесом ≤ 0.01·m; закручивание φ0 ≤ [φ0]; рабочая частота вне 0.7…1.3 критической (метод Рэлея, опоры жёсткие)."),
        };
        Tables.SelectedIndex = 0;
        foreach (var g in new[] { StepsGrid, _jointsGrid, _bearingsGrid, _loadsGrid }) g.SelectionChanged += (_, _) => UpdateHighlight();
        Tables.SelectionChanged += (_, _) => UpdateHighlight();
    }

    private static TabItem TableTab(string header, DataGrid grid, string note)
    {
        var text = new TextBlock { Text = note, Foreground = Palette.TextDim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 2, 2, 4) };
        DockPanel.SetDock(text, Dock.Top);
        return new TabItem { Header = header, Content = new DockPanel { Children = { text, grid } } };
    }

    // ================= Обновление =================

    private void Refresh()
    {
        _updating = true;
        try
        {
            Title = $"{_doc.Title} — модуль «Вал» — Sopromat";
            var s = _doc.Shaft;
            ShaftRow.Sync(_steps, s.Steps.Count, i => new StepRow(_doc, i));
            ShaftRow.Sync(_joints, s.Joints.Count, i => new JointRow(_doc, i));
            ShaftRow.Sync(_bearings, s.Bearings.Count, i => new BearingRow(_doc, i));
            ShaftRow.Sync(_loads, s.Loads.Count, i => new LoadRow(_doc, i));
            RefreshResults();
            RefreshMaterial();
            Sync();
        }
        finally { _updating = false; }
        RefreshSummary();
        var r = _doc.Result;
        _status.Text = _doc.Error is { } e ? "⚠ " + e
            : r is null ? "" : $"Расчёт выполнен: сечений {r.Sections.Count}, соединений {r.Joints.Count}, опор {r.Bearings.Count}. " +
                               (r.AllOk ? "Все проверки пройдены." : "Не пройдено: " + string.Join(", ", Failed(r)) + ".");
        _status.Foreground = _doc.Error is not null || r is { AllOk: false } ? Palette.Error : Palette.Ok;
        View.InvalidateVisual();
    }

    private static string F(double v, string fmt) => double.IsFinite(v) ? v.ToString(fmt, Culture) : "∞";

    /// <summary>Какие группы проверок не пройдены — для строки состояния и итогов.</summary>
    private static IEnumerable<string> Failed(ShaftResult r)
    {
        if (!r.StaticOk) yield return "статическая прочность";
        if (!r.FatigueOk) yield return "выносливость";
        if (!r.JointsOk) yield return "шпонки и посадки";
        if (!r.BearingsOk) yield return "подшипники";
        if (r.Stiffness is { } s && !(s.DeflectionOk && s.TwistOk)) yield return "жёсткость";
        if (r.Stiffness is { CriticalOk: false }) yield return "резонанс";
    }

    private void RefreshResults()
    {
        var r = _doc.Result;
        double? selected = (ChecksGrid.SelectedItem as SectionCheckRow)?.XValue;
        Checks.Clear(); _bearingChecks.Clear(); _jointChecks.Clear(); _stiffness.Clear();
        if (r is null) return;
        foreach (var c in r.Sections)
        {
            bool sBad = c.S < r.RequiredFatigueSafety, tBad = c.SigmaEq > r.AllowableStress;
            string status = tBad ? "текучесть!" : sBad ? "выносливость!" : "OK";
            Checks.Add(new SectionCheckRow(c.X, (c.X / mm).ToString("0.#", Culture), c.Name, (c.D / mm).ToString("0.#", Culture),
                F(c.M, "0.0"), F(c.T, "0.0"), F(c.SigmaEq / 1e6, "0.0"), F(c.StaticSafety, "0.0"),
                F(c.KSigma, "0.00") + (c.KIncludesSize ? "*" : ""), F(c.KTau, "0.00") + (c.KIncludesSize ? "*" : ""),
                F(c.KSigmaD, "0.00"), F(c.KTauD, "0.00"), F(c.SSigma, "0.0"), F(c.STau, "0.0"), F(c.S, "0.00"), status, sBad || tBad));
        }
        foreach (var j in r.Joints)
        {
            bool fit = j.Kind == JointKind.PressFit;
            _jointChecks.Add(new JointCheckRow(j.Name, F(j.Torque, "0"), (j.WorkingLength / mm).ToString("0.#", Culture),
                fit ? "—" : F(j.Crush / 1e6, "0.0"), fit ? "—" : F(j.AllowableCrush / 1e6, "0"),
                j.Kind == JointKind.Keyway ? F(j.Shear / 1e6, "0.0") : "—", j.Kind == JointKind.Keyway ? F(j.AllowableShear / 1e6, "0") : "—",
                fit ? F(j.Pressure / 1e6, "0.0") : "—", fit ? F(j.MeasuredInterference * 1e6, "0") : "—",
                fit ? j.Fit is { } ft ? $"{ft.Name} ({ft.Min * 1e6:0}…{ft.Max * 1e6:0})" : "нет" : "—",
                j.Ok ? "OK" : "не проходит", j.Detail, !j.Ok));
        }
        foreach (var b in r.Bearings)
        {
            var re = r.Reactions[b.Index];
            bool bad = !b.LifeOk || !b.SlopeOk;
            _bearingChecks.Add(new BearingCheckRow(b.Name, (re.X / mm).ToString("0.#", Culture), F(re.Rv, "0"), F(re.Rh, "0"), F(b.Fr, "0"),
                b.Induced > 0 ? F(b.Induced, "0") : "—", F(b.Fa, "0"),
                $"{b.X:0.##} / {b.Y:0.##}", F(b.P, "0"), b.C > 0 ? F(b.C / 1e3, "0.#") : "—",
                double.IsNaN(b.Lh) ? "—" : F(b.Lh, "0"), F(b.RequiredLh, "0"), F(b.Slope * 1e3, "0.00"), F(b.AllowableSlope * 1e3, "0.0"),
                !b.AxialOk ? "осевая сила!" : !b.LifeOk ? "ресурс!" : !b.SlopeOk ? "перекос!" : "OK", b.Note, bad));
        }
        if (r.Stiffness is { } st)
        {
            foreach (var d in st.Deflections)
                _stiffness.Add(new StiffnessRow($"Прогиб: {d.Name}", $"{d.F / mm:0.0000} мм", $"{d.Allowable / mm:0.0000} мм", d.Ok ? "OK" : "не проходит", !d.Ok));
            const double deg = 180 / Math.PI;
            _stiffness.Add(new StiffnessRow("Относительный угол закручивания φ0", $"{st.TwistRate * deg:0.000} °/м", $"{st.AllowableTwist * deg:0.##} °/м",
                st.TwistOk ? "OK" : "не проходит", !st.TwistOk));
            _stiffness.Add(new StiffnessRow("Полный угол закручивания вала", $"{st.TotalTwist * deg:0.000}°", "—", "", false));
            _stiffness.Add(new StiffnessRow("Критическая частота вращения nкр (Рэлей)",
                st.CriticalSpeed is { } nc ? $"{nc:0} об/мин" : "— (нет плотности)",
                st.Speed > 0 ? $"n = {st.Speed:0} вне {(st.CriticalSpeed is { } c ? $"{0.7 * c:0}…{1.3 * c:0}" : "—")}" : "n не задана",
                st.CriticalOk ? (st.Speed > 0 ? "OK" : "") : "резонанс!", !st.CriticalOk));
        }
        if (selected is { } sx) ChecksGrid.SelectedItem = Checks.FirstOrDefault(c => Math.Abs(c.XValue - sx) < 1e-7);
    }

    /// <summary>
    /// Щелчок по чертежу: на вкладке ввода выбирается элемент под курсором (ступень, соединение, опора, нагрузка),
    /// на вкладках результатов — ближайшее расчётное сечение.
    /// </summary>
    internal void SelectAtForTest(double x) => SelectAt(x);

    private void SelectAt(double x)
    {
        var s = _doc.Shaft;
        void Pick<T>(DataGrid grid, IList<T> rows, int index) where T : class
        {
            if (index < 0 || index >= rows.Count) return;
            grid.SelectedItem = rows[index];
            grid.ScrollIntoView(rows[index], null);
        }
        static int Nearest<T>(IList<T> items, Func<T, double> distance) =>
            items.Count == 0 ? -1 : items.Select((it, i) => (d: distance(it), i)).MinBy(t => t.d).i;

        switch (Tables.SelectedIndex)
        {
            case TabSteps or TabMaterial:
                Tables.SelectedIndex = TabSteps;
                Pick(StepsGrid, _steps, s.StepAt(Math.Min(x, s.Length - 1e-12)));
                break;
            case TabJoints:
                Pick(_jointsGrid, _joints, Nearest(s.Joints, j => x < j.Start ? j.Start - x : x > j.End ? x - j.End : 0));
                break;
            case TabBearings:
                Pick(_bearingsGrid, _bearings, Nearest(s.Bearings, b => Math.Abs(b.X - x)));
                break;
            case TabLoads:
                Pick(_loadsGrid, _loads, Nearest(s.Loads, l => Math.Abs(l.X - x)));
                break;
            default:
                if (Checks.Count == 0) return;
                var row = Checks.MinBy(c => Math.Abs(c.XValue - x))!;
                Tables.SelectedIndex = TabChecks;
                ChecksGrid.SelectedItem = row;
                ChecksGrid.ScrollIntoView(row, null);
                break;
        }
    }

    /// <summary>Подсветка на чертеже элемента, выбранного в таблице текущей вкладки.</summary>
    private void UpdateHighlight()
    {
        var s = _doc.Shaft;
        View.Highlight = Tables.SelectedIndex switch
        {
            TabSteps when StepsGrid.SelectedItem is StepRow r && r.Index < s.Steps.Count =>
                (s.StepStart(r.Index), s.StepStart(r.Index) + s.Steps[r.Index].Length),
            TabJoints when _jointsGrid.SelectedItem is JointRow j && j.Index < s.Joints.Count => (s.Joints[j.Index].Start, s.Joints[j.Index].End),
            TabBearings when _bearingsGrid.SelectedItem is BearingRow b && b.Index < s.Bearings.Count => (s.Bearings[b.Index].X, s.Bearings[b.Index].X),
            TabLoads when _loadsGrid.SelectedItem is LoadRow l && l.Index < s.Loads.Count => (s.Loads[l.Index].X, s.Loads[l.Index].X),
            _ => null,
        };
        View.InvalidateVisual();
    }

    // ---- Итоги слева ----

    private void RefreshSummary()
    {
        var p = new StackPanel { Spacing = 3, Margin = new Thickness(8, 6) };
        _summary.Content = p;
        var s = _doc.Shaft; var r = _doc.Result;
        void Head(string t) => p.Children.Add(new TextBlock { Text = t, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 2) });
        void Line(string t, IBrush? brush = null) => p.Children.Add(new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Foreground = brush ?? Palette.Text });

        if (r is not null)
        {
            var failed = Failed(r).ToList();
            p.Children.Add(new Border
            {
                Background = failed.Count == 0 ? new SolidColorBrush(Color.FromArgb(50, 110, 190, 110)) : new SolidColorBrush(Color.FromArgb(60, 200, 80, 80)),
                Padding = new Thickness(6, 4), Margin = new Thickness(0, 0, 0, 4),
                Child = new TextBlock
                {
                    Text = failed.Count == 0 ? "✓ Все проверки пройдены" : "✗ Не пройдено: " + string.Join(", ", failed),
                    FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap,
                    Foreground = failed.Count == 0 ? Palette.Ok : Palette.Error,
                },
            });
        }
        Head(s.Name);
        if (r is not null && (r.LoadFactor != 1 || r.PeakFactor != 1 || s.Design.Modes.Count > 0))
            Line($"Нагрузки × {r.LoadFactor:0.##} (наибольший режим), статика × Kп = {r.PeakFactor:0.##}" +
                 (s.Design.Modes.Count > 0 ? $"; режимов {s.Design.Modes.Count}" : ""), Palette.TextDim);
        Line($"L = {s.Length / mm:0.#} мм, ступеней {s.Steps.Count}, ⌀{s.Steps.Min(x => x.Diameter) / mm:0.#}…{s.Steps.Max(x => x.Diameter) / mm:0.#}");
        Line($"{s.Material.Name}: σт = {s.Material.YieldStrength / 1e6:0} МПа, σв = {s.Material.UltimateStrength / 1e6:0} МПа", Palette.TextDim);
        if (r is null)
        {
            Head("Расчёт не выполнен");
            Line(_doc.Error ?? "", Palette.Error);
            return;
        }
        Head("Статическая прочность");
        var worstStatic = r.Sections.MaxBy(c => c.SigmaEq);
        Line(worstStatic is null ? "—" : $"σэкв max = {worstStatic.SigmaEq / 1e6:0.0} МПа ({worstStatic.Name}), [σ] = {r.AllowableStress / 1e6:0} МПа",
            r.StaticOk ? Palette.Ok : Palette.Error);
        Head("Выносливость");
        var crit = r.Critical;
        Line(crit is null ? "—" : $"S min = {crit.S:0.00} при [S] = {r.RequiredFatigueSafety:0.0#}\n{crit.Name}, x = {crit.X / mm:0.#} мм",
            r.FatigueOk ? Palette.Ok : Palette.Error);
        Line($"σ−1 = {r.SigmaMinus1 / 1e6:0} МПа, τ−1 = {r.TauMinus1 / 1e6:0} МПа", Palette.TextDim);
        if (r.Joints.Count > 0)
        {
            Head("Шпонки и посадки");
            foreach (var j in r.Joints)
                Line(j.Kind == JointKind.PressFit
                        ? $"{j.Name}: натяг ≥ {j.MeasuredInterference * 1e6:0} мкм (p = {j.Pressure / 1e6:0.0} МПа)"
                        : $"{j.Name}: σсм = {j.Crush / 1e6:0} МПа ≤ {j.AllowableCrush / 1e6:0}",
                    j.Ok ? Palette.Ok : Palette.Error);
        }
        Head("Подшипники");
        foreach (var b in r.Bearings)
            Line($"{b.Name}: Fr = {b.Fr:0} Н" + (b.Fa > 0.5 ? $", Fa = {b.Fa:0} Н" : "") +
                 (double.IsNaN(b.Lh) ? "" : $", Lh = {b.Lh:0} ч") + $", θ = {b.Slope * 1e3:0.00} мрад",
                b.LifeOk && b.SlopeOk ? Palette.Ok : Palette.Error);
        if (r.Stiffness is { } st)
        {
            Head("Жёсткость и колебания");
            var fmax = r.MaxDeflection;
            Line($"Прогиб max {fmax.W / mm:0.0000} мм (x = {fmax.X / mm:0} мм)", st.DeflectionOk ? Palette.Ok : Palette.Error);
            Line($"φ0 = {st.TwistRate * 180 / Math.PI:0.00} °/м ≤ {st.AllowableTwist * 180 / Math.PI:0.##}", st.TwistOk ? Palette.Ok : Palette.Error);
            if (st.CriticalSpeed is { } nc)
                Line($"nкр = {nc:0} об/мин" + (st.Speed > 0 ? $", n = {st.Speed:0}" : ""), st.CriticalOk ? Palette.Ok : Palette.Error);
        }
        foreach (var w in r.Warnings) Line("⚠ " + w, new SolidColorBrush(Palette.StressHigh));

        // Подробности выбранного сечения.
        if (ChecksGrid.SelectedItem is SectionCheckRow row && r.Sections.FirstOrDefault(c => Math.Abs(c.X - row.XValue) < 1e-7 && c.Name == row.Name) is { } c)
        {
            Head("Сечение: " + c.Name);
            Line($"x = {c.X / mm:0.#} мм, ⌀{c.D / mm:0.#} мм, W = {c.W / 1e-9:0} мм³, Wp = {c.Wp / 1e-9:0} мм³");
            static double Z(double v) => Math.Abs(v) < 0.05 ? 0 : v;   // без «−0»
            Line($"M = {Z(c.M):0.0} Н·м, T = {Z(c.T):0.0} Н·м, N = {Z(c.N):0} Н");
            Line($"σи = {c.SigmaBend / 1e6:0.0} МПа, τ = {c.Tau / 1e6:0.0} МПа, σэкв = {c.SigmaEq / 1e6:0.0} МПа, nт = {F(c.StaticSafety, "0.0")}");
            Line(c.Basis, Palette.TextDim);
            if (c.AlphaSigma is { } a) Line($"Теоретический ασ = {a:0.00}; эффективный Kσ = {c.KSigma:0.00}, Kτ = {c.KTau:0.00}");
            Line(c.KIncludesSize
                ? $"Kσ/Kd = {c.KSigma:0.00}, Kτ/Kd = {c.KTau:0.00} (масштаб учтён)"
                : $"Масштабный фактор Kd = {c.Kd:0.00}");
            Line($"Шероховатость KFσ = {c.KFSigma:0.00}, KFτ = {c.KFTau:0.00}; упрочнение Kv = {s.Design.Hardening:0.0#}");
            Line($"KσD = {c.KSigmaD:0.00}, KτD = {c.KTauD:0.00}");
            Line($"Sσ = {F(c.SSigma, "0.00")}, Sτ = {F(c.STau, "0.00")}, S = {F(c.S, "0.00")}", c.S < r.RequiredFatigueSafety ? Palette.Error : Palette.Ok);
            if (c.Kind == ShaftSectionKind.Fillet)
                Line("Чтобы снизить концентрацию: увеличьте радиус галтели, уменьшите перепад диаметров или сделайте поднутрение.", Palette.TextDim);
        }
    }

    // ---- Материал и параметры ----

    private static string FormatModes(List<LoadMode> modes) =>
        string.Join("; ", modes.Select(m => $"{m.Share.ToString("0.###", Culture)}×{m.Factor.ToString("0.###", Culture)}"));

    /// <summary>«30×1; 50×0.7; 20×0.3» → режимы; пусто — без режимов; ошибка — null.</summary>
    internal static List<LoadMode>? ParseModes(string? text)
    {
        var list = new List<LoadMode>();
        foreach (var part in (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var p = part.Replace('*', '×').Replace('x', '×').Replace('х', '×').Split('×', StringSplitOptions.TrimEntries);
            if (p.Length != 2 || !TryParse(p[0], out double t) || !TryParse(p[1], out double k) || t < 0 || k <= 0) return null;
            list.Add(new LoadMode(t, k));
        }
        return list.Count > 0 && list.Sum(m => m.Share) <= 0 ? null : list;
    }

    private void RefreshMaterial()
    {
        // Не перестраиваем панель, пока в ней идёт ввод.
        if (_material.Children.Count > 0 && (FocusManager?.GetFocusedElement() as Visual)?.GetVisualAncestors().Contains(_material) == true) return;
        _material.Children.Clear();
        var s = _doc.Shaft; var m = s.Material; var d = s.Design;
        void Field(string label, string value, string note, Action<double> set)
        {
            var box = new TextBox { Text = value, Width = 90 };
            void Commit() { if (TryParse(box.Text, out double v) && v >= 0) set(v); else box.Text = value; }
            box.LostFocus += (_, _) => { if (box.Text != value) Commit(); };
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Commit(); e.Handled = true; } };
            _material.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8,
                Children =
                {
                    new TextBlock { Text = label, Width = 230, VerticalAlignment = VerticalAlignment.Center },
                    box,
                    new TextBlock { Text = note, Foreground = Palette.TextDim, VerticalAlignment = VerticalAlignment.Center },
                },
            });
        }
        void Section(string title) => _material.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 2) });
        _material.Children.Add(new TextBlock { Text = m.Name, FontWeight = FontWeight.SemiBold });
        Field("E, МПа", (m.E / 1e6).ToString("0", Culture), "", v => _doc.Edit(x => x.Material.E = v * 1e6));
        Field("σт, МПа", (m.YieldStrength / 1e6).ToString("0", Culture), "предел текучести", v => _doc.Edit(x => x.Material.YieldStrength = v * 1e6));
        Field("σв, МПа", (m.UltimateStrength / 1e6).ToString("0", Culture), "временное сопротивление", v => _doc.Edit(x => x.Material.UltimateStrength = v * 1e6));
        Field("σ−1, МПа", d.SigmaMinus1 > 0 ? (d.SigmaMinus1 / 1e6).ToString("0", Culture) : "0", "0 — принять 0.43·σв", v => _doc.Edit(x => x.Design.SigmaMinus1 = v * 1e6));
        Field("τ−1, МПа", d.TauMinus1 > 0 ? (d.TauMinus1 / 1e6).ToString("0", Culture) : "0", "0 — принять 0.58·σ−1", v => _doc.Edit(x => x.Design.TauMinus1 = v * 1e6));
        Field("Запас по текучести n", d.StaticSafety.ToString("0.##", Culture), "[σ] = σт / n", v => { if (v > 0) _doc.Edit(x => x.Design.StaticSafety = v); });
        Field("Требуемый запас выносливости [S]", d.FatigueSafety.ToString("0.##", Culture), "обычно 1.5…2.5", v => { if (v > 0) _doc.Edit(x => x.Design.FatigueSafety = v); });
        Field("Упрочнение Kv", d.Hardening.ToString("0.##", Culture), "1 — нет; ТВЧ, накатка роликами — 1.3…2.5", v => { if (v > 0) _doc.Edit(x => x.Design.Hardening = v); });
        Section("Режимы нагружения");
        var modes = new TextBox { Text = FormatModes(d.Modes), Width = 260, Watermark = "30×1; 50×0.7; 20×0.3" };
        void CommitModes()
        {
            if (ParseModes(modes.Text) is { } list) _doc.Edit(x => x.Design.Modes = list);
            else { ShowMessage("Режимы: «доля×коэффициент» через «;», например 30×1; 50×0.7; 20×0.3 (пусто — один режим).", error: true); modes.Text = FormatModes(d.Modes); }
        }
        modes.LostFocus += (_, _) => { if (modes.Text != FormatModes(d.Modes)) CommitModes(); };
        modes.KeyDown += (_, e) => { if (e.Key == Key.Enter) { CommitModes(); e.Handled = true; } };
        _material.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children =
            {
                new TextBlock { Text = "Режимы: доля времени × коэффициент", Width = 230, VerticalAlignment = VerticalAlignment.Center },
                modes,
                new TextBlock { Text = "вал — на наибольший режим, подшипники — на эквивалентную нагрузку", Foreground = Palette.TextDim, VerticalAlignment = VerticalAlignment.Center },
            },
        });
        Field("Перегрузка Kп (пуск, удар)", d.PeakFactor.ToString("0.##", Culture), "к наибольшему режиму, для статической прочности; асинхронный пуск — 2…2.5",
            v => { if (v >= 1) _doc.Edit(x => x.Design.PeakFactor = v); });

        Section("Работа вала и подшипники");
        var arrangement = new ComboBox { ItemsSource = new[] { "враспор", "врастяжку" }, SelectedIndex = (int)d.Arrangement, Width = 140 };
        arrangement.SelectionChanged += (_, _) => { if (!_updating && arrangement.SelectedIndex >= 0) _doc.Edit(x => x.Design.Arrangement = (BearingArrangement)arrangement.SelectedIndex); };
        _material.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children =
            {
                new TextBlock { Text = "Установка радиально-упорных", Width = 230, VerticalAlignment = VerticalAlignment.Center }, arrangement,
                new TextBlock { Text = "враспор — торцы колец наружу (короткие валы), врастяжку — внутрь", Foreground = Palette.TextDim, VerticalAlignment = VerticalAlignment.Center },
            },
        });
        Field("Частота вращения n, об/мин", d.Speed.ToString("0.#", Culture), "для ресурса подшипников и резонанса", v => _doc.Edit(x => x.Design.Speed = v));
        Field("Требуемый ресурс [Lh], ч", d.RequiredLife.ToString("0", Culture), "редукторы общего назначения — 10 000…25 000", v => { if (v > 0) _doc.Edit(x => x.Design.RequiredLife = v); });
        Field("Коэффициент нагрузки Kб", d.BearingLoadFactor.ToString("0.##", Culture), "спокойная 1.0…1.2, умеренные толчки 1.3…1.8", v => { if (v > 0) _doc.Edit(x => x.Design.BearingLoadFactor = v); });
        Section("Соединения");
        Field("[σ]см, МПа", (d.AllowableCrush / 1e6).ToString("0", Culture), "стальная ступица 100…150, чугунная 60…80", v => { if (v > 0) _doc.Edit(x => x.Design.AllowableCrush = v * 1e6); });
        Field("[τ]ср шпонки, МПа", (d.AllowableKeyShear / 1e6).ToString("0", Culture), "шпонки из стали 45 — 60…90", v => { if (v > 0) _doc.Edit(x => x.Design.AllowableKeyShear = v * 1e6); });
        Field("Трение в посадке f", d.FitFriction.ToString("0.###", Culture), "сборка прессованием 0.08, нагревом 0.14", v => { if (v > 0) _doc.Edit(x => x.Design.FitFriction = v); });
        Field("Запас сцепления посадки K", d.FitSafety.ToString("0.##", Culture), "1.5…3", v => { if (v > 0) _doc.Edit(x => x.Design.FitSafety = v); });
        Section("Жёсткость");
        Field("[f] / l между опорами", d.DeflectionRatio.ToString("0.#####", Culture), "0.0002…0.0003", v => { if (v > 0) _doc.Edit(x => x.Design.DeflectionRatio = v); });
        Field("[φ0], °/м", (d.AllowableTwist * 180 / Math.PI).ToString("0.##", Culture), "0.5…1 °/м", v => { if (v > 0) _doc.Edit(x => x.Design.AllowableTwist = v * Math.PI / 180); });
        var finishes = new[] { "полирование Ra 0.4", "шлифование Ra 0.8", "чистовое точение Ra 1.6", "точение Ra 3.2", "черновое точение Ra 6.3" };
        var finish = new ComboBox { ItemsSource = finishes, SelectedIndex = (int)d.Finish, Width = 200 };
        finish.SelectionChanged += (_, _) => { if (!_updating && finish.SelectedIndex >= 0) _doc.Edit(x => x.Design.Finish = (SurfaceFinish)finish.SelectedIndex); };
        _material.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { new TextBlock { Text = "Шероховатость поверхности", Width = 230, VerticalAlignment = VerticalAlignment.Center }, finish },
        });
    }

}
