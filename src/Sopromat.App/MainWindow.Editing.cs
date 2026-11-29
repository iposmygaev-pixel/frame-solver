using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Sopromat.App.Editor;
using Sopromat.Core.Editing;
using Sopromat.Core.Model;
using Sopromat.Core.Results;
using static Sopromat.App.Editor.Units;

namespace Sopromat.App;

/// <summary>Главное окно: групповые операции над выделенным (массив, зеркало, перемещение, назначение свойств стержням).</summary>
public partial class MainWindow
{
    // ================= Групповые операции =================

    private bool RequireSelection()
    {
        if (_doc.SelectionCount > 0) return true;
        ShowMessage("Сначала выделите узлы и стержни: щелчок, рамка (слева направо — внутри, справа налево — касание), Shift — добавить.", error: true);
        return false;
    }

    private (double minX, double minY, double maxX, double maxY) SelectionBounds()
    {
        var ids = _doc.Model.NodesOf(_doc.SelectedNodes, _doc.SelectedBars);
        var nodes = _doc.Model.Nodes.Where(n => ids.Contains(n.Id)).ToList();
        return (nodes.Min(n => n.X), nodes.Min(n => n.Y), nodes.Max(n => n.X), nodes.Max(n => n.Y));
    }

    private static string N(double v) => v.ToString("0.###", Culture);

    private static Dialogs.FormCheck[] CopyChecks() =>
        new[] { new Dialogs.FormCheck("Копировать нагрузки (все загружения)", true), new Dialogs.FormCheck("Копировать опоры", true) };

    private const int MaxArrayCopies = 500;

    private async void ArrayCommand()
    {
        if (!RequireSelection()) return;
        var (minX, minY, maxX, maxY) = SelectionBounds();
        double width = maxX - minX;
        var r = await Dialogs.Form(this, "Массив", "Копии выделенных узлов и стержней со сдвигом. Совпадающие узлы сливаются — соседние пролёты получают общие стойки.",
            new[] { new Dialogs.FormField($"Сдвиг по X, {L.Label}", N(L.From(width > 0 ? width : L.To(Current.DefaultGridStep * 10)))), new Dialogs.FormField($"Сдвиг по Y, {L.Label}", "0"), new Dialogs.FormField("Число копий", "1") },
            checks: CopyChecks());
        if (r is null) return;
        if (!TryParse(r.Values[0], out double dx) || !TryParse(r.Values[1], out double dy) ||
            !int.TryParse(r.Values[2], out int count) || count is < 1 or > MaxArrayCopies)
        {
            ShowMessage($"Неверные параметры массива (число копий — от 1 до {MaxArrayCopies}).", error: true);
            return;
        }
        dx = L.To(dx); dy = L.To(dy);
        CopyResult? created = null;
        var nodes = _doc.SelectedNodes.ToList(); var bars = _doc.SelectedBars.ToList();
        _doc.Edit(m => created = m.Array(nodes, bars, dx, dy, count, new CopyOptions(r.Checks[0], r.Checks[1])));
        if (created is not null)
        {
            _doc.SelectGroup(created.Nodes, created.Bars);
            ShowMessage($"Создано: узлов {created.Nodes.Count}, стержней {created.Bars.Count}.");
        }
    }

    private async void MirrorCommand()
    {
        if (!RequireSelection()) return;
        var (_, _, maxX, _) = SelectionBounds();
        var r = await Dialogs.Form(this, "Зеркало", "Зеркальная копия выделенного. Нагрузки и наклонные опоры отражаются вместе с геометрией.",
            new[] { new Dialogs.FormField($"Положение оси, {L.Label}", N(L.From(maxX))) },
            new[] { new Dialogs.FormChoice("Ось", new[] { "Вертикальная (x = …)", "Горизонтальная (y = …)" }, 0) },
            CopyChecks());
        if (r is null) return;
        if (!TryParse(r.Values[0], out double c)) { ShowMessage("Неверное положение оси.", error: true); return; }
        c = L.To(c);
        var axis = r.Choices[0] == 1 ? MirrorAxis.Horizontal : MirrorAxis.Vertical;
        CopyResult? created = null;
        var nodes = _doc.SelectedNodes.ToList(); var bars = _doc.SelectedBars.ToList();
        _doc.Edit(m => created = m.Mirror(nodes, bars, axis, c, new CopyOptions(r.Checks[0], r.Checks[1])));
        if (created is not null)
        {
            _doc.SelectGroup(created.Nodes, created.Bars);
            ShowMessage($"Создано: узлов {created.Nodes.Count}, стержней {created.Bars.Count}.");
        }
    }

    private async void MoveCommand()
    {
        if (!RequireSelection()) return;
        var r = await Dialogs.Form(this, "Переместить", "Перемещает выделенные узлы (и концы выделенных стержней).",
            new[] { new Dialogs.FormField($"Сдвиг по X, {L.Label}", "0"), new Dialogs.FormField($"Сдвиг по Y, {L.Label}", "0") });
        if (r is null) return;
        if (!TryParse(r.Values[0], out double dx) || !TryParse(r.Values[1], out double dy)) { ShowMessage("Неверный сдвиг.", error: true); return; }
        dx = L.To(dx); dy = L.To(dy);
        bool moved = false;
        var nodes = _doc.SelectedNodes.ToList(); var bars = _doc.SelectedBars.ToList();
        _doc.Edit(m => moved = m.Move(nodes, bars, dx, dy));
        if (!moved) ShowMessage("Перемещение отменено: узел попал бы в существующий узел.", error: true);
    }

    /// <summary>Назначить сечение, материал, μ или шарниры всем выделенным стержням.</summary>
    private void ForSelectedBars(Action<Bar> change)
    {
        var ids = _doc.SelectedBars.ToHashSet();
        if (ids.Count == 0) { ShowMessage("Среди выделенного нет стержней.", error: true); return; }
        _doc.Edit(m => { foreach (var b in m.Bars.Where(b => ids.Contains(b.Id))) change(b); });
    }
}
