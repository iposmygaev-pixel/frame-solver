using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Sopromat.App.Editor;
using Sopromat.Core.Model;
using Sopromat.Project;

namespace Sopromat.App;

/// <summary>
/// Главное окно: лента в стиле офисных приложений — вкладки сверху, в каждой свои команды,
/// сгруппированные по назначению (подпись группы — под кнопками).
/// </summary>
public partial class MainWindow
{
    /// <summary>Действия, обновляющие нажатое состояние переключателей ленты.</summary>
    private readonly List<Action> _ribbonSync = new();

    private void BuildRibbon()
    {
        // Вкладки идут в порядке работы: геометрия → сечения → опоры → нагрузки → результаты → проверка.
        // Каждая команда — ровно в одном месте; таблицы шага открываются внизу сами.
        Ribbon.ItemsSource = new[]
        {
            Tab("Файл", null,
                Group("Проект",
                    Large("Новый", Icons.New, () => OnNew(null, new()), "Ctrl+N", "Новый проект"),
                    Large("Открыть", Icons.Open, () => OnOpen(null, new()), "Ctrl+O", "Открыть проект"),
                    Large("Сохранить", Icons.Save, () => OnSave(null, new()), "Ctrl+S", "Сохранить проект"),
                    Large("Сохранить как", Icons.SaveAs, () => OnSaveAs(null, new()), "Ctrl+Shift+S", "Сохранить проект в другой файл")),
                Group("Примеры",
                    Large("Балка", Icons.ExampleBeam, () => LoadExample("beam"), tip: "Пример: неразрезная балка с консолью"),
                    Large("Рама", Icons.ExampleFrame, () => LoadExample("frame"), tip: "Пример: однопролётная рама"),
                    Large("Ферма", Icons.ExampleTruss, () => LoadExample("truss"), tip: "Пример: ферма с параллельными поясами"),
                    Large("Вал", Icons.ExampleShaft, () => LoadExample("shaft"), tip: "Пример: ступенчатый вал на двух подшипниках (мм, Н)")),
                Group("Отчёт",
                    Large("Отчёт PDF", Icons.Report, () => _ = ExportPdf(), tip: "Отчёт: исходные данные, эпюры, результаты, прочность, устойчивость"),
                    Large("CSV", Icons.Export, () => _ = ExportCsv(), tip: "Экспорт всех результатов в CSV для Excel")),
                Group("Программа",
                    Large("Выход", Icons.Exit, Close))),

            Tab("Геометрия", WorkStep.Geometry,
                Group("Правка",
                    _undoButton = Large("Отменить", Icons.Undo, _doc.Undo, "Ctrl+Z"),
                    _redoButton = Large("Повторить", Icons.Redo, _doc.Redo, "Ctrl+Y"),
                    Large("Удалить", Icons.Delete, _doc.DeleteSelected, "Del", "Удалить выделенный объект")),
                Group("Построение",
                    ToolButton("Выбор", Icons.Select, Tool.Select, "V"),
                    ToolButton("Стержень", Icons.Bar, Tool.Bar, "B", "Стержень: точки цепочкой"),
                    ToolButton("Узел", Icons.Node, Tool.Node, "N"),
                    ToolButton("Шарнир", Icons.Hinge, Tool.Hinge, "H", "Шарнир на конце стержня"),
                    ToolButton("Удаление", Icons.Delete, Tool.Delete, "D", "Удаление щелчком по объекту")),
                Group("Редактирование",
                    Large("Массив", Icons.ArrayCopy, ArrayCommand, tip: "Копии выделенного со сдвигом (пролёты, этажи)"),
                    Large("Зеркало", Icons.Mirror, MirrorCommand, tip: "Зеркальная копия выделенного"),
                    Large("Переместить", Icons.Move, MoveCommand, tip: "Переместить выделенные узлы")),
                Group("Вид",
                    Large("Показать всё", Icons.Fit, Scheme.FitAll, "Ctrl+F"))),

            Tab("Сечения", WorkStep.Sections,
                Group("Новое сечение",
                    Large("Сортамент", Icons.Catalog, AddCatalogSection, tip: "Профиль из сортамента: двутавры, швеллеры, трубы"),
                    Large("Прямоугольник", Icons.Rectangle, () => AddShapeSection(ShapeKind.Rectangle), tip: "Прямоугольное сечение по размерам"),
                    Large("Круг", Icons.Circle, () => AddShapeSection(ShapeKind.Circle), tip: "Сплошной круг по диаметру"),
                    Large("Труба", Icons.Pipe, () => AddShapeSection(ShapeKind.Pipe), tip: "Круглая труба по диаметру и стенке"),
                    Large("Профильная", Icons.RectTube, () => AddShapeSection(ShapeKind.RectTube), tip: "Прямоугольная (профильная) труба")),
                Group("Материалы",
                    Large("Справочник", Icons.Material, AddCatalogMaterial, tip: "Материал из справочника (σт, σв)"))),

            Tab("Опоры", WorkStep.Supports,
                Group("Опора в узле",
                    SupportButton("Неподвижная", Icons.SupportPinned, SupportKind.Pinned, "Шарнирно-неподвижная опора"),
                    SupportButton("Подвижная", Icons.SupportRoller, SupportKind.Roller, "Шарнирно-подвижная опора"),
                    SupportButton("Заделка", Icons.SupportFixed, SupportKind.Fixed, "Жёсткая заделка"),
                    SupportButton("Скользящая", Icons.SupportSlider, SupportKind.Slider, "Скользящая заделка"),
                    SupportButton("Снять", Icons.SupportRemove, SupportKind.None, "Снять опору с узла"))),

            Tab("Нагрузки", WorkStep.Loads,
                Group("Загружения",
                    Large("Загружение", Icons.LoadCase, () => _doc.Edit(m => m.AddLoadCase($"Загружение {m.LoadCases.Count + 1}")), tip: "Новое загружение"),
                    Large("Сочетание", Icons.Combination, AddCombination, tip: "Новое сочетание загружений"),
                    Toggle("Собств. вес", Icons.SelfWeight, () => _doc.ActiveLoadCase?.SelfWeight == true, v =>
                    {
                        if (_doc.ActiveLoadCase is { } lc) _doc.Edit(m => m.LoadCases.First(c => c.Id == lc.Id).SelfWeight = v);
                        else ShowMessage("Собственный вес включается в загружении, а не в сочетании.", error: true);
                    }, tip: "Собственный вес стержней (ρ·g·A) в текущем загружении")),
                Group("Нагрузки в текущее загружение",
                    ToolButton("В узле", Icons.NodalLoad, Tool.NodalLoad, "F", "Сосредоточенная сила или момент в узле"),
                    ToolButton("На стержне", Icons.PointLoad, Tool.PointLoad, "P", "Сосредоточенная сила или момент на стержне"),
                    ToolButton("Распределённая", Icons.DistributedLoad, Tool.DistributedLoad, "Q", "Распределённая нагрузка на стержень"))),

            Tab("Результаты", WorkStep.Results,
                Group("Эпюры",
                    ViewButton("N", Icons.DiagramN, ResultView.N, "1", "Эпюра продольных сил N"),
                    ViewButton("Q", Icons.DiagramQ, ResultView.Q, "2", "Эпюра поперечных сил Q"),
                    ViewButton("M", Icons.DiagramM, ResultView.M, "3", "Эпюра изгибающих моментов M"),
                    ViewButton("Деформации", Icons.Deformed, ResultView.Deformed, "4", "Деформированная схема"),
                    ViewButton("Без эпюр", Icons.Scheme, ResultView.None, "0", "Схема без эпюр")),
                Group("Показ",
                    Toggle("Реакции", Icons.Reactions, () => Scheme.ShowReactions, v => Scheme.ShowReactions = v, tip: "Показывать реакции опор"),
                    Toggle("Нагрузки", Icons.Loads, () => Scheme.ShowLoads, v => Scheme.ShowLoads = v, tip: "Показывать нагрузки"),
                    Toggle("Огибающая", Icons.EnvelopeIcon, () => Scheme.ShowEnvelope, v => Scheme.ShowEnvelope = v,
                        tip: "Огибающая эпюр N, Q, M по всем загружениям и сочетаниям")),
                Group("Масштаб эпюр",
                    Large("Крупнее", Icons.ZoomIn, () => ScaleDiagrams(1.4)),
                    Large("Мельче", Icons.ZoomOut, () => ScaleDiagrams(1 / 1.4)))),

            Tab("Проверка", WorkStep.Check,
                Group("Прочность",
                    ViewButton("σ/[σ]", Icons.Strength, ResultView.Stress, "5", "Коэффициент использования σmax/[σ] на схеме"),
                    Large("Подобрать", Icons.SelectProfile, SelectProfileForSection, tip: "Подобрать наименьший профиль для сечения, выбранного в таблице «Прочность»")),
                Group("Устойчивость",
                    ViewButton("Форма", Icons.Buckling, ResultView.Buckling, "6", "Форма потери устойчивости рамы и λкр"))),

            Tab("Вид", null,
                Group("Единицы",
                    Toggle("мм, Н", Icons.UnitsMm, () => _doc.Model.Units == UnitPreset.Mechanical,
                        _ => _doc.Edit(m => m.Units = UnitPreset.Mechanical), tip: "Машиностроение: мм, Н, Н·м, Н/мм, мм², мм⁴"),
                    Toggle("м, кН", Icons.UnitsM, () => _doc.Model.Units == UnitPreset.Structural,
                        _ => _doc.Edit(m => m.Units = UnitPreset.Structural), tip: "Строительство: м, кН, кН·м, кН/м, см², см⁴")),
                Group("Подписи и сетка",
                    Toggle("Узлы", Icons.NodeIds, () => Scheme.ShowNodeIds, v => Scheme.ShowNodeIds = v, tip: "Номера узлов"),
                    Toggle("Стержни", Icons.BarIds, () => Scheme.ShowBarIds, v => Scheme.ShowBarIds = v, tip: "Номера стержней"),
                    Toggle("Сетка", Icons.Grid, () => Scheme.ShowGrid, v => Scheme.ShowGrid = v)),
                Group("Схема",
                    Large("Показать всё", Icons.Fit, Scheme.FitAll, "Ctrl+F"))),

            Tab("Справка", null,
                Group("Справка",
                    Large("Порядок работы", Icons.Help, () => OnHelpWorkflow(null, new()), "F1", "Как построить и рассчитать схему: шаг за шагом"),
                    Large("Знаки", Icons.Signs, () => OnHelpSigns(null, new()), tip: "Правила знаков и единицы"),
                    Large("Клавиши", Icons.Keyboard, () => OnHelpKeys(null, new()), tip: "Горячие клавиши"))),
        };
        Ribbon.SelectionChanged += (_, _) =>
        {
            if (!_updating && Ribbon.SelectedItem is TabItem { Tag: WorkStep step } && step != _step) ShowStep(step);
        };
    }

    private Button _undoButton = null!, _redoButton = null!;

    /// <summary>Обновить нажатое состояние переключателей (инструмент, вид, показ) и доступность отмены.</summary>
    private void SyncRibbon()
    {
        foreach (var sync in _ribbonSync) sync();
        _undoButton.IsEnabled = _doc.CanUndo;
        _redoButton.IsEnabled = _doc.CanRedo;
    }

    private void ScaleDiagrams(double factor)
    {
        Scheme.DiagramScale *= factor;
        Scheme.InvalidateVisual();
    }

    // ---------- Построители элементов ленты ----------

    /// <summary>Вкладка ленты; <paramref name="step"/> — шаг работы, который она открывает (таблицы и вид).</summary>
    private static TabItem Tab(string header, WorkStep? step, params Control[] groups)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var g in groups) panel.Children.Add(g);
        return new TabItem { Header = header, Content = panel, Tag = step };
    }

    private static Control Group(string caption, params Control[] items)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(3, 3, 3, 0) };
        foreach (var i in items) row.Children.Add(i);
        var text = new TextBlock { Text = caption, Classes = { "ribbon-caption" } };
        Grid.SetRow(text, 1);
        return new Border
        {
            Classes = { "ribbon-group" },
            Child = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), Children = { row, text } },
        };
    }

    private static object ButtonContent(string text, IconLayer[] icon) => new StackPanel
    {
        Spacing = 2,
        Children =
        {
            Center(Icons.Make(icon, 28)),
            new TextBlock { Text = text, Classes = { "ribbon-label" } },
        },
    };

    private static Control Center(Control c)
    {
        c.HorizontalAlignment = HorizontalAlignment.Center;
        return c;
    }

    /// <summary>Подсказка с клавишей; на macOS вместо Ctrl показывается ⌘.</summary>
    private static string Tip(string text, string? shortcut)
    {
        if (shortcut is null) return text;
        if (CommandModifier == KeyModifiers.Meta) shortcut = shortcut.Replace("Ctrl+", "⌘").Replace("Shift+", "⇧");
        return $"{text} ({shortcut})";
    }

    private static Button Large(string text, IconLayer[] icon, Action action, string? shortcut = null, string? tip = null)
    {
        var b = new Button { Content = ButtonContent(text, icon), Classes = { "ribbon" } };
        ToolTip.SetTip(b, Tip(tip ?? text, shortcut));
        b.Click += (_, _) => action();
        return b;
    }

    private ToggleButton Toggle(string text, IconLayer[] icon, Func<bool> get, Action<bool> set, string? shortcut = null, string? tip = null)
    {
        var b = new ToggleButton { Content = ButtonContent(text, icon), Classes = { "ribbon" } };
        ToolTip.SetTip(b, Tip(tip ?? text, shortcut));
        b.Click += (_, _) =>
        {
            set(!get());
            Scheme.InvalidateVisual();
            SyncRibbon();
        };
        _ribbonSync.Add(() => b.IsChecked = get());
        return b;
    }

    private ToggleButton ToolButton(string text, IconLayer[] icon, Tool tool, string key, string? tip = null) =>
        Toggle(text, icon, () => _settings.Tool == tool, _ => SetTool(tool), key, tip);

    private ToggleButton ViewButton(string text, IconLayer[] icon, ResultView view, string key, string? tip = null) =>
        Toggle(text, icon, () => Scheme.View == view, _ => SetView(view), key, tip);

    /// <summary>Опора выбранного типа: включает инструмент «Опора» с этим типом.</summary>
    private ToggleButton SupportButton(string text, IconLayer[] icon, SupportKind kind, string tip) =>
        Toggle(text, icon, () => _settings.Tool == Tool.Support && _settings.SupportKind == kind, _ =>
        {
            _settings.SupportKind = kind;
            SetTool(Tool.Support);
        }, "S", tip);
}
