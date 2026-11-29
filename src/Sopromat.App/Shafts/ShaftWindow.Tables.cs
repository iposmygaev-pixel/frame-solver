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

/// <summary>Модуль «Вал»: таблицы результатов проверок, обновление окна, режимы нагружения.</summary>
public sealed partial class ShaftWindow
{
    // ================= Таблицы =================

    private void BuildTables()
    {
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
            if (ChecksGrid.SelectedItem is not null && _outline.SelectedKey != KeyChecks) _outline.Select(KeyChecks);
            RefreshDetails();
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
            .Text("Lh (Lnah), ч", "Lh", true, 80).Text("[Lh], ч", "RequiredLh", true, 60).Text("s0", "S0", true, 44).Text("Посадки", "Fits", true, 80)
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

        Tables.ItemsSource = new[]
        {
            TableTab("Проверка сечений", ChecksGrid, "Статика: Kп·σэкв ≤ [σ] = σт/n, σэкв = √(σ² + 4τ²) (nт — с учётом Kп). Выносливость: S = Sσ·Sτ/√(Sσ² + Sτ²) ≥ [S]. Строка — сечение на чертеже и в «Подробностях»."),
            TableTab("Шпонки и посадки", jointsCheckGrid,
                "Шпонка: σсм = 2T/(d·lp·(h − t1)) ≤ [σ]см, τср = 2T/(d·b·lp) ≤ [τ]ср. Шлицы: σсм = 2T/(ψ·z·h·l·dср), износ. Посадка: давление и натяг (Ляме)."),
            TableTab("Подшипники", bearingsCheckGrid,
                "P = (X·Fr + Y·Fa)·Kб, L10 = (C/P)^p (p = 3 — шарики, 10/3 — ролики), Lh = 10⁶·L10/(60·n), Lnah = a1·a23·Lh (ГОСТ 18855). Статика: s0 = C0/P0 при Kп. Посадки — ГОСТ 3325. Угол поворота ≤ [θ]."),
            TableTab("Жёсткость", stiffnessGrid,
                "Прогиб в пролёте ≤ [f]/l·l, под колесом ≤ 0.01·m; закручивание φ0 ≤ [φ0]; рабочая частота вне 0.7…1.3 критической (Рэлей, с податливостью опор)."),
        };
        Tables.SelectedIndex = 0;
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
            RefreshResults();
            SyncOutline();
            Sync();
        }
        finally { _updating = false; }
        RefreshDetails();
        UpdateHighlight();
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
                double.IsNaN(b.LhAdjusted) ? "—" : F(b.LhAdjusted, "0"), F(b.RequiredLh, "0"), double.IsInfinity(b.S0) ? "—" : F(b.S0, "0.0"),
                $"{b.ShaftFit}/{b.HousingFit}", F(b.Slope * 1e3, "0.00"), F(b.AllowableSlope * 1e3, "0.0"),
                !b.AxialOk ? "осевая сила!" : !b.StaticOk ? "статика!" : !b.LifeOk ? "ресурс!" : !b.SlopeOk ? "перекос!" : "OK", b.Note, bad));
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
}
