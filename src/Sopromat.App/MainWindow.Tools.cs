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

/// <summary>Главное окно: текущий инструмент и вид, параметры инструмента (строка под лентой).</summary>
public partial class MainWindow
{
    // ================= Инструменты и параметры =================

    /// <summary>Сменить вид схемы; вид результатов или проверки переводит к соответствующему шагу.</summary>
    private void SetView(ResultView v, bool switchStep = true)
    {
        if (switchStep && StepOfView(v) is { } step && step != _step && v != ResultView.None)
        {
            _stepView[step] = v;
            ShowStep(step);
            return;
        }
        Scheme.View = v;
        SyncRibbon();
        Scheme.InvalidateVisual();
    }

    /// <summary>Сменить инструмент; инструмент другого шага (например, «Опора») переводит к этому шагу.</summary>
    private void SetTool(Tool tool, bool switchStep = true)
    {
        if (switchStep && StepOfTool(tool) is { } step && step != _step)
        {
            _settings.Tool = tool;
            ShowStep(step);
            _settings.Tool = tool;
        }
        _settings.Tool = tool;
        // Таблица того вида нагрузки, который сейчас добавляется.
        if (tool is Tool.Temperature or Tool.Settlement) _loadsInner.SelectedIndex = 1;
        else if (tool is Tool.NodalLoad or Tool.PointLoad or Tool.DistributedLoad) _loadsInner.SelectedIndex = 0;
        SyncRibbon();
        Scheme.CancelOperation();
        HintText.Text = ToolSettings.Hint(tool);
        HintText.Foreground = Palette.TextDim;
        BuildParams();
    }

    /// <summary>Поля параметров для текущего инструмента.</summary>
    private static string ToolName(Tool tool) => tool switch
    {
        Tool.Bar => "Стержень", Tool.Node => "Узел", Tool.Support => "Опора", Tool.Hinge => "Шарнир",
        Tool.NodalLoad => "Сила в узле", Tool.PointLoad => "Сила на стержне",
        Tool.DistributedLoad => "Распределённая нагрузка", Tool.Delete => "Удаление",
        Tool.Temperature => "Температура", Tool.Settlement => "Смещение опоры", _ => "Выбор",
    };

    /// <summary>Что делать на шаге, пока не выбран инструмент (строка параметров не пустует).</summary>
    private static string? StepTip(WorkStep step) => step switch
    {
        WorkStep.Geometry => "Стержни — «Стержень» (B), точные координаты — в таблице «Узлы». Выделение: щелчок или рамка.",
        WorkStep.Sections => "Сечение стержня: выделите стержни на схеме и выберите сечение в «Свойствах». Двойной щелчок по сечению в дереве — его параметры.",
        WorkStep.Supports => "Выберите тип опоры на ленте и щёлкните по узлу. Наклон и пружины — двойной щелчок по опоре (на схеме или в дереве).",
        WorkStep.Loads => "Выберите вид нагрузки на ленте: щелчок ставит её со значениями с ленты. Изменить — двойной щелчок по нагрузке на схеме или в дереве.",
        WorkStep.Check => "σ/[σ] — по огибающей всех загружений; форма потери устойчивости — для загружения из списка.",
        _ => null,
    };

    private void BuildParams()
    {
        var p = ParamsPanel.Children;
        p.Clear();
        var s = _settings;
        if (s.Tool != Tool.Select)
            p.Add(new TextBlock
            {
                Text = ToolName(s.Tool) + ":", FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 6, 0),
            });
        if (s.Tool == Tool.Select && StepTip(_step) is { } tip)
            p.Add(new TextBlock { Text = tip, Classes = { "label" }, Foreground = Palette.TextDim });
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
                kindBox.SelectionChanged += (_, _) => { s.SupportKind = (SupportKind)Math.Max(0, kindBox.SelectedIndex); SyncRibbon(); };
                p.Add(kindBox);
                AddNumber("Угол, °", s.SupportAngle, v => s.SupportAngle = v);
                AddNote("Угол поворачивает опору (наклонная поверхность; для заделки — сторона стены: 90/−90).");
                break;
            case Tool.NodalLoad:
            case Tool.PointLoad:
                AddNumber($"Fx, {F.Label}", F.From(s.Fx), v => s.Fx = F.To(v));
                AddNumber($"Fy, {F.Label}", F.From(s.Fy), v => s.Fy = F.To(v));
                AddNumber($"M, {Mo.Label}", Mo.From(s.Mz), v => s.Mz = Mo.To(v));
                AddNote("Глобальные оси: X вправо, Y вверх, M > 0 против часовой стрелки.");
                break;
            case Tool.Temperature:
                AddNumber("ΔT, °C", s.DeltaT, v => s.DeltaT = v);
                AddNumber("ΔTy, °C", s.Gradient, v => s.Gradient = v);
                AddNote("ΔT — нагрев оси; ΔTy = T(+y) − T(−y) в местных осях (у стержня слева направо +y — верх).");
                break;
            case Tool.Settlement:
                AddNumber("Δx, мм", s.SettleDx / mm, v => s.SettleDx = v * mm);
                AddNumber("Δy, мм", s.SettleDy / mm, v => s.SettleDy = v * mm);
                AddNumber("φ, мрад", s.SettleRz * 1e3, v => s.SettleRz = v / 1e3);
                AddNote("Только по закреплённым направлениям опоры; осадка вниз — Δy < 0.");
                break;
            case Tool.DistributedLoad:
                AddNumber($"q1, {Q.Label}", Q.From(s.Q1), v => s.Q1 = Q.To(v));
                AddNumber($"q2, {Q.Label}", Q.From(s.Q2), v => s.Q2 = Q.To(v));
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

        // Шаг сетки нужен, только где щелчки привязываются к сетке: построение и нагрузки на стержнях.
        if (_step == WorkStep.Geometry || _step == WorkStep.Loads && s.Tool is Tool.Select or Tool.PointLoad)
        {
            if (p.Count > 0) p.Add(new Border { Width = 1, Background = Palette.Separator, Margin = new Thickness(10, 2) });
            AddLabel($"Шаг сетки, {L.Label}");
            var steps = Current.GridSteps.Select(x => x.ToString(Culture)).ToList();
            double shown = L.From(s.GridStep);   // сравнение с допуском: перевод единиц даёт 50.000000000000007 и т. п.
            int nearest = Array.FindIndex(Current.GridSteps, x => Math.Abs(x - shown) <= 1e-9 * Math.Max(1, x));
            var stepBox = new ComboBox { ItemsSource = steps, Width = 80, SelectedIndex = nearest };
            stepBox.SelectionChanged += (_, _) =>
            {
                if (TryParse(stepBox.SelectedItem as string, out double v)) { s.GridStep = L.To(v); Scheme.InvalidateVisual(); }
            };
            p.Add(stepBox);
        }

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
        ParamsPanel.Children.Add(new TextBlock { Text = $"Точка, {L.Label} (x y или @dx dy), Enter:", Classes = { "label" } });
        var box = new TextBox { Width = 140, Watermark = Current.Preset == Sopromat.Core.Model.UnitPreset.Mechanical ? "200 0" : "6 0" };
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            var text = (box.Text ?? "").Trim();
            bool relative = text.StartsWith('@');
            var parts = text.TrimStart('@').Split(new[] { ' ', ';', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2 || !TryParse(parts[0], out double x) || !TryParse(parts[1], out double y))
            {
                ShowMessage($"Введите координаты в виде «x y» или «@dx dy» ({L.Label}).", error: true);
                return;
            }
            x = L.To(x); y = L.To(y);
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
