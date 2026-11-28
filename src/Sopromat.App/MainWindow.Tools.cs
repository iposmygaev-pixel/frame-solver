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

/// <summary>Главное окно: панель инструментов, выбор вида, параметры текущего инструмента.</summary>
public partial class MainWindow
{
    // ================= Панели инструментов =================

    private void BuildToolButtons()
    {
        (Tool tool, string text, string key)[] tools =
        {
            (Tool.Select, "Выбор", "V"),
            (Tool.Bar, "Стержень", "B"),
            (Tool.Node, "Узел", "N"),
            (Tool.Support, "Опора", "S"),
            (Tool.Hinge, "Шарнир", "H"),
            (Tool.NodalLoad, "Сила в узле", "F"),
            (Tool.PointLoad, "Сила на стержне", "P"),
            (Tool.DistributedLoad, "Распр. нагрузка", "Q"),
            (Tool.Delete, "Удалить", "D"),
        };
        foreach (var (tool, text, key) in tools)
        {
            var b = new ToggleButton { Content = text, Classes = { "tool" } };
            ToolTip.SetTip(b, $"{text} [{key}]");
            b.Click += (_, _) => SetTool(tool);
            _toolButtons[tool] = b;
            ToolPanel.Children.Add(b);
        }
    }

    private void BuildViewButtons()
    {
        (ResultView v, string text)[] views =
        {
            (ResultView.None, "Схема"), (ResultView.N, "N"), (ResultView.Q, "Q"), (ResultView.M, "M"), (ResultView.Deformed, "Деформ."),
            (ResultView.Stress, "σ/[σ]"),
        };
        int k = 0;
        foreach (var (v, text) in views)
        {
            var b = new ToggleButton { Content = text, Classes = { "tool" }, MinWidth = 34, HorizontalContentAlignment = HorizontalAlignment.Center };
            ToolTip.SetTip(b, $"{text} [{k++}]");
            b.Click += (_, _) => SetView(v);
            _viewButtons[v] = b;
            ViewPanel.Children.Add(b);
        }
        SetView(ResultView.M);
    }

    private void SetView(ResultView v)
    {
        Scheme.View = v;
        foreach (var (key, b) in _viewButtons) b.IsChecked = key == v;
        Scheme.InvalidateVisual();
    }

    private void SetTool(Tool tool)
    {
        _settings.Tool = tool;
        foreach (var (key, b) in _toolButtons) b.IsChecked = key == tool;
        Scheme.CancelOperation();
        HintText.Text = ToolSettings.Hint(tool);
        HintText.Foreground = Palette.TextDim;
        BuildParams();
    }

    /// <summary>Поля параметров для текущего инструмента.</summary>
    private void BuildParams()
    {
        var p = ParamsPanel.Children;
        p.Clear();
        var s = _settings;
        switch (s.Tool)
        {
            case Tool.Bar:
                AddLabel("Сечение");
                p.Add(ComboFor(_doc.Model.Sections.Select(x => $"{x.Id}: {x.Name}"), $"{s.SectionId}:", v => s.SectionId = v, 220));
                AddLabel("Материал");
                p.Add(ComboFor(_doc.Model.Materials.Select(x => $"{x.Id}: {x.Name}"), $"{s.MaterialId}:", v => s.MaterialId = v, 150));
                var truss = new CheckBox { Content = "Ферменный (шарниры по концам)", IsChecked = s.Truss, Margin = new Thickness(10, 0) };
                truss.IsCheckedChanged += (_, _) => s.Truss = truss.IsChecked == true;
                p.Add(truss);
                AddCoordinateInput();
                break;
            case Tool.Node:
                AddCoordinateInput();
                break;
            case Tool.Support:
                AddLabel("Тип");
                var kinds = new[] { "Шарнирно-неподвижная", "Шарнирно-подвижная", "Заделка", "Скользящая заделка", "Нет (снять опору)" };
                var kindBox = new ComboBox { ItemsSource = kinds, SelectedIndex = (int)s.SupportKind, Width = 210 };
                kindBox.SelectionChanged += (_, _) => s.SupportKind = (SupportKind)Math.Max(0, kindBox.SelectedIndex);
                p.Add(kindBox);
                AddNumber("Угол, °", s.SupportAngle, v => s.SupportAngle = v);
                AddNote("Угол поворачивает опору (наклонная поверхность; для заделки — сторона стены: 90/−90).");
                break;
            case Tool.NodalLoad:
            case Tool.PointLoad:
                AddNumber("Fx, кН", s.Fx, v => s.Fx = v);
                AddNumber("Fy, кН", s.Fy, v => s.Fy = v);
                AddNumber("M, кН·м", s.Mz, v => s.Mz = v);
                AddNote("Глобальные оси: X вправо, Y вверх, M > 0 против часовой стрелки.");
                break;
            case Tool.DistributedLoad:
                AddNumber("q1, кН/м", s.Q1, v => s.Q1 = v);
                AddNumber("q2, кН/м", s.Q2, v => s.Q2 = v);
                AddLabel("Направление");
                var dirBox = new ComboBox { ItemsSource = DistributedLoadRow.Directions, Width = 100 };
                dirBox.SelectedIndex = s.Direction switch { LoadDirection.GlobalY => 0, LoadDirection.GlobalX => 1, LoadDirection.LocalY => 2, _ => 3 };
                dirBox.SelectionChanged += (_, _) => s.Direction = dirBox.SelectedIndex switch
                {
                    0 => LoadDirection.GlobalY, 1 => LoadDirection.GlobalX, 2 => LoadDirection.LocalY, _ => LoadDirection.LocalX,
                };
                p.Add(dirBox);
                var proj = new CheckBox { Content = "на проекцию", IsChecked = s.Projected, Margin = new Thickness(10, 0) };
                proj.IsCheckedChanged += (_, _) => s.Projected = proj.IsChecked == true;
                p.Add(proj);
                break;
        }

        if (p.Count > 0) p.Add(new Border { Width = 1, Background = Palette.Separator, Margin = new Thickness(10, 2) });
        AddLabel("Шаг сетки, м");
        var steps = new[] { "0.05", "0.1", "0.25", "0.5", "1", "2" };
        var stepBox = new ComboBox { ItemsSource = steps, Width = 80, SelectedItem = s.GridStep.ToString(Culture) };
        stepBox.SelectionChanged += (_, _) =>
        {
            if (TryParse(stepBox.SelectedItem as string, out double v)) { s.GridStep = v; Scheme.InvalidateVisual(); }
        };
        p.Add(stepBox);

        void AddLabel(string text) => p.Add(new TextBlock { Text = text, Classes = { "label" } });
        void AddNote(string text) => p.Add(new TextBlock { Text = text, Classes = { "label" }, Foreground = Palette.TextDim });
        void AddNumber(string label, double value, Action<double> set)
        {
            AddLabel(label);
            var box = new TextBox { Text = value.ToString("0.###", Culture), Width = 70 };
            box.TextChanged += (_, _) => { if (TryParse(box.Text, out double v)) set(v); };
            p.Add(box);
        }
    }

    private ComboBox ComboFor(IEnumerable<string> items, string selectedPrefix, Action<int> set, double width)
    {
        var list = items.ToList();
        var box = new ComboBox { ItemsSource = list, Width = width };
        box.SelectedItem = list.FirstOrDefault(i => i.StartsWith(selectedPrefix)) ?? list.FirstOrDefault();
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedItem is string item && int.TryParse(item.Split(':')[0], out int id)) set(id);
        };
        if (box.SelectedItem is string first && int.TryParse(first.Split(':')[0], out int fid)) set(fid);
        return box;
    }

    /// <summary>Поле ввода координат: «x y» — абсолютные, «@dx dy» — от последней точки.</summary>
    private void AddCoordinateInput()
    {
        ParamsPanel.Children.Add(new TextBlock { Text = "Точка (x y или @dx dy), Enter:", Classes = { "label" } });
        var box = new TextBox { Width = 140, Watermark = "6 0" };
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            var text = (box.Text ?? "").Trim();
            bool relative = text.StartsWith('@');
            var parts = text.TrimStart('@').Split(new[] { ' ', ';', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2 || !TryParse(parts[0], out double x) || !TryParse(parts[1], out double y))
            {
                ShowMessage("Введите координаты в виде «x y» или «@dx dy» (м).", error: true);
                return;
            }
            if (relative)
            {
                if (Scheme.LastPoint is not { } last) { ShowMessage("Нет предыдущей точки для относительного ввода.", error: true); return; }
                x += last.x; y += last.y;
            }
            Scheme.SubmitPoint(x, y);
            box.Text = "";
        };
        ParamsPanel.Children.Add(box);
    }
}
