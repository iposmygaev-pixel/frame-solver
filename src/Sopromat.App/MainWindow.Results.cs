using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Sopromat.App.Editor;
using Sopromat.App.Tables;
using Sopromat.Core.Catalogs;
using Sopromat.Core.Design;
using Sopromat.Core.Editing;
using Sopromat.Core.Model;
using Sopromat.Core.Results;
using Sopromat.Project;
using static Sopromat.App.Editor.Units;

namespace Sopromat.App;

/// <summary>Главное окно: таблицы результатов — усилия, реакции, перемещения, прочность, устойчивость.</summary>
public partial class MainWindow
{

    private void RefreshResults()
    {
        var r = _doc.ActiveResult;
        if (r is null)
        {
            _reactions.Clear(); _displacements.Clear(); _forces.Clear();
            return;
        }
        // Одно число знаков на колонку одной величины: значения в колонке выровнены по точности.
        var sums = _doc.SummaryFor(r);
        static double Max(IEnumerable<double> v) => v.Select(Math.Abs).DefaultIfEmpty(0).Max();
        int dF = Decimals(F.From(Max(sums.SelectMany(b => new[] { b.Start.N, b.End.N, b.Start.Q, b.End.Q })
            .Concat(r.Reactions.SelectMany(x => new[] { x.Rx, x.Ry })))));
        int dM = Decimals(Mo.From(Max(sums.SelectMany(b => new[] { b.Start.M, b.End.M, b.M.Max, b.M.Min }).Concat(r.Reactions.Select(x => x.Mz)))));
        int dU = Decimals(Max(r.Displacements.Values.SelectMany(d => new[] { d.Ux, d.Uy }).Concat(sums.Select(b => b.MaxDeflection))) / mm);
        int dR = Decimals(Max(r.Displacements.Values.Select(d => d.Rz)) * 1e3);
        string Fo(double v) => Fixed(F.From(v), dF);
        string Mm(double v) => Fixed(Mo.From(v), dM);
        static string X(double v) => Current.FormatLength(v);

        GridFactory.Replace(_reactions, r.Reactions.Select(x => new ReactionRow(x.NodeId, Fo(x.Rx), Fo(x.Ry), Mm(x.Mz))));
        GridFactory.Replace(_displacements, r.Displacements.Values.Select(d =>
            new DisplacementRow(d.NodeId, Fixed(d.Ux / mm, dU), Fixed(d.Uy / mm, dU), Fixed(d.Rz * 1e3, dR))));
        // Сводки (экстремумы M и прогиба) считаются один раз — для больших моделей заранее, в фоне.
        GridFactory.Replace(_forces, sums.Select(b =>
        {
            var s = b.Start; var e = b.End; var mx = b.M;
            return new ForceRow(b.BarId, X(b.Length), Fo(s.N), Fo(e.N), Fo(s.Q), Fo(e.Q), Mm(s.M), Mm(e.M),
                Mm(mx.Max), X(mx.XMax), Mm(mx.Min), X(mx.XMin), Fixed(b.MaxDeflection / mm, dU));
        }));
    }

    private Control StabilityPanel()
    {
        var grid = GridFactory.Grid(_buckling).Text("Ст.", nameof(BucklingRow.Bar), true, 48)
            .ColoredText("Статус", nameof(BucklingRow.Status), nameof(BucklingRow.StatusBrush), 120)
            .Text("μ", nameof(BucklingRow.Mu), width: 50)
            .Text("μ по раме", nameof(BucklingRow.MuFrame), true, 76)
            .Text("L, {L}", nameof(BucklingRow.Length), true, 56)
            .Text("N сжатия, {F}", nameof(BucklingRow.N), true, 96)
            .Text("λ", nameof(BucklingRow.Lambda), true, 60)
            .Text("Область", nameof(BucklingRow.Range), true, 90)
            .Text("σкр, МПа", nameof(BucklingRow.SigmaCr), true, 80)
            .Text("Nкр, {F}", nameof(BucklingRow.Ncr), true, 80)
            .Text("nу", nameof(BucklingRow.Safety), true, 60)
            .Text("Загружение", nameof(BucklingRow.Case), true, 150);
        _stabilitySummary = new TextBlock { Margin = new Thickness(2, 4), TextWrapping = TextWrapping.Wrap };
        _stabilityFactorBox = new TextBox { Width = 60 };
        _stabilityFactorBox.LostFocus += (_, _) => ApplyStabilityFactor();
        _stabilityFactorBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { ApplyStabilityFactor(); e.Handled = true; } };
        var header = new StackPanel
        {
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children =
                    {
                        new TextBlock { Text = "Требуемый запас [nу] =", Classes = { "label" }, Margin = new Thickness(2, 0, 4, 0) },
                        _stabilityFactorBox,
                        new TextBlock
                        {
                            Text = "λ = μL/i по Imin; σкр: Эйлер при λ ≥ λпред = π√(E/σпц), линейно до σт при меньших λ; nу = σкр·A/|N|. μ можно править в таблице.",
                            Classes = { "label" }, Foreground = Palette.TextDim,
                        },
                    },
                },
                _stabilitySummary,
            },
        };
        DockPanel.SetDock(header, Dock.Top);
        return new DockPanel { Children = { header, grid } };
    }

    private void ApplyStabilityFactor()
    {
        if (TryParse(_stabilityFactorBox.Text, out double n) && n > 0) _doc.Edit(m => m.Design.StabilitySafetyFactor = n);
        else _stabilityFactorBox.Text = _doc.Model.Design.StabilitySafetyFactor.ToString("0.###", Culture);
    }

    private void RefreshStability()
    {
        var m = _doc.Model;
        if (!_stabilityFactorBox.IsFocused) _stabilityFactorBox.Text = m.Design.StabilitySafetyFactor.ToString("0.###", Culture);
        GridFactory.Sync(_buckling, m.Bars.Select(b => new BucklingRow(_doc, b.Id)).ToList());

        double required = m.Design.StabilitySafetyFactor;
        string frame;
        if (_doc.IsCalculating || _doc.IsStabilityCalculating) frame = "Рама: идёт расчёт устойчивости…";
        else if (_doc.StabilityError is { } err) frame = err;
        else if (_doc.Stability.Count == 0) frame = "Рама: нет результата (расчёт не выполнен).";
        else frame = "Рама, λкр: " + string.Join("; ", _doc.Stability.Select(s =>
            $"{s.Name} — {(s.CriticalFactor is { } l ? l.ToString("F2", Culture) + (l < required ? " (< [nу])" : "") : "нет сжатия")}"));
        int bad = _doc.Buckling.Count(b => b.Status == BucklingStatus.Insufficient);
        int compressed = _doc.Buckling.Count(b => b.Status != BucklingStatus.NotCompressed);
        bool frameBad = _doc.Stability.Any(s => s.CriticalFactor < required);
        _stabilitySummary.Text = frame + ".  Стержни: " +
            (compressed == 0 ? "сжатых нет." : bad == 0 ? $"сжатых {compressed}, устойчивость обеспечена." : $"не проходят {bad} из {compressed}.");
        _stabilitySummary.Foreground = bad > 0 || frameBad ? Palette.Error : Palette.Ok;
    }

    private void RefreshStrength()
    {
        var m = _doc.Model;
        if (!_safetyBox.IsFocused) _safetyBox.Text = m.Design.SafetyFactor.ToString("0.###", Culture);
        var list = _doc.Strength;
        if (list.Count == 0)
        {
            _strength.Clear();
            _strengthSummary.Text = "Проверка не выполнена: " + (_doc.Error ?? "нет результатов расчёта.");
            return;
        }
        GridFactory.Replace(_strength, list.Select(b =>
        {
            var sec = m.Sections.First(s => s.Id == b.SectionId);
            var mat = m.Materials.First(x => x.Id == b.MaterialId);
            string status = b.Status switch
            {
                StrengthStatus.Ok => "OK",
                StrengthStatus.Exceeded => "ПРЕВЫШЕНИЕ",
                _ => sec.W <= 0 ? "нет W сечения" : "нет σт",
            };
            bool data = b.Status != StrengthStatus.NoData;
            return new StrengthRow(b.BarId, sec.Name, mat.Name,
                (b.SigmaMax / MPa).ToString("F1", Culture),
                data ? (b.Allowable / MPa).ToString("F1", Culture) : "—",
                data ? b.Utilization.ToString("F2", Culture) : "—",
                data ? (b.SigmaMax > 0 ? b.ActualSafety(mat.YieldStrength).ToString("F2", Culture) : "∞") : "—",
                Current.FormatLength(b.X), b.CaseName, status, b.Status);
        }));
        var checkedBars = list.Where(b => b.Status != StrengthStatus.NoData).ToList();
        int bad = list.Count(b => b.Status == StrengthStatus.Exceeded), noData = list.Count(b => b.Status == StrengthStatus.NoData);
        string worst = checkedBars.Count == 0 ? "" :
            checkedBars.MaxBy(b => b.Utilization) is { } w ? $"Наибольший K = {w.Utilization:F2} (стержень {w.BarId}, «{w.CaseName}»). " : "";
        _strengthSummary.Text = worst + (bad == 0 ? "Прочность всех проверенных стержней обеспечена." : $"Не проходят: {bad} стерж.") +
                                (noData > 0 ? $" Без проверки (нет W или σт): {noData}." : "");
        _strengthSummary.Foreground = bad > 0 ? Palette.Error : Palette.Ok;
    }

}
