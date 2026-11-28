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
        Ribbon.ItemsSource = new[]
        {
            Tab("Файл",
                Group("Проект",
                    Large("Новый", Icons.New, () => OnNew(null, new()), "Ctrl+N"),
                    Large("Открыть", Icons.Open, () => OnOpen(null, new()), "Ctrl+O"),
                    Large("Сохранить", Icons.Save, () => OnSave(null, new()), "Ctrl+S"),
                    Large("Сохранить как", Icons.SaveAs, () => OnSaveAs(null, new()), "Ctrl+Shift+S")),
                Group("Примеры",
                    Large("Неразрезная балка", Icons.ExampleBeam, () => LoadExample("beam")),
                    Large("Рама", Icons.ExampleFrame, () => LoadExample("frame")),
                    Large("Ферма", Icons.ExampleTruss, () => LoadExample("truss"))),
                Group("Экспорт",
                    Large("Результаты в CSV", Icons.Export, () => _ = ExportCsv())),
                Group("Программа",
                    Large("Выход", Icons.Exit, Close))),

            Tab("Главная",
                Group("Правка",
                    Large("Отменить", Icons.Undo, _doc.Undo, "Ctrl+Z"),
                    Large("Повторить", Icons.Redo, _doc.Redo, "Ctrl+Y"),
                    Large("Удалить выделенное", Icons.Delete, _doc.DeleteSelected, "Del")),
                Group("Построение",
                    ToolButton("Выбор", Icons.Select, Tool.Select, "V"),
                    ToolButton("Стержень", Icons.Bar, Tool.Bar, "B"),
                    ToolButton("Узел", Icons.Node, Tool.Node, "N"),
                    ToolButton("Шарнир", Icons.Hinge, Tool.Hinge, "H"),
                    ToolButton("Удаление", Icons.Delete, Tool.Delete, "D")),
                Group("Опоры",
                    SupportButton("Шарнирно-неподвижная", Icons.SupportPinned, SupportKind.Pinned),
                    SupportButton("Шарнирно-подвижная", Icons.SupportRoller, SupportKind.Roller),
                    SupportButton("Заделка", Icons.SupportFixed, SupportKind.Fixed),
                    SupportButton("Скользящая заделка", Icons.SupportSlider, SupportKind.Slider),
                    SupportButton("Снять опору", Icons.Delete, SupportKind.None)),
                Group("Вид",
                    Large("Показать всё", Icons.Fit, Scheme.FitAll, "Ctrl+F"))),

            Tab("Нагрузки",
                Group("Загружения",
                    Large("Новое загружение", Icons.LoadCase, () => _doc.Edit(m => m.AddLoadCase($"Загружение {m.LoadCases.Count + 1}"))),
                    Large("Новое сочетание", Icons.Combination, AddCombination),
                    Large("Таблица загружений", Icons.Table, () => ShowPanel(PanelKey.Cases))),
                Group("Нагрузки",
                    ToolButton("Сила в узле", Icons.NodalLoad, Tool.NodalLoad, "F"),
                    ToolButton("Сила на стержне", Icons.PointLoad, Tool.PointLoad, "P"),
                    ToolButton("Распределённая", Icons.DistributedLoad, Tool.DistributedLoad, "Q"),
                    Large("Таблица нагрузок", Icons.Table, () => ShowPanel(PanelKey.Loads)))),

            Tab("Сечения",
                Group("Сечения",
                    Large("Сортамент", Icons.Catalog, AddCatalogSection),
                    Large("Прямо­угольник", Icons.Rectangle, () => AddShapeSection(ShapeKind.Rectangle)),
                    Large("Круг", Icons.Circle, () => AddShapeSection(ShapeKind.Circle)),
                    Large("Труба круглая", Icons.Pipe, () => AddShapeSection(ShapeKind.Pipe)),
                    Large("Труба прямоуг.", Icons.RectTube, () => AddShapeSection(ShapeKind.RectTube)),
                    Large("Таблица сечений", Icons.Table, () => ShowPanel(PanelKey.Sections))),
                Group("Материалы",
                    Large("Справочник", Icons.Material, AddCatalogMaterial),
                    Large("Таблица материалов", Icons.Table, () => ShowPanel(PanelKey.Materials))),
                Group("Подбор",
                    Large("Подобрать профиль", Icons.SelectProfile, SelectProfileForSection))),

            Tab("Результаты",
                Group("Эпюры",
                    ViewButton("Схема", Icons.Scheme, ResultView.None, "0"),
                    ViewButton("N", Icons.DiagramN, ResultView.N, "1"),
                    ViewButton("Q", Icons.DiagramQ, ResultView.Q, "2"),
                    ViewButton("M", Icons.DiagramM, ResultView.M, "3"),
                    ViewButton("Деформи­рованная", Icons.Deformed, ResultView.Deformed, "4")),
                Group("Показ",
                    Toggle("Реакции", Icons.Reactions, () => Scheme.ShowReactions, v => Scheme.ShowReactions = v),
                    Toggle("Нагрузки", Icons.Loads, () => Scheme.ShowLoads, v => Scheme.ShowLoads = v)),
                Group("Масштаб эпюр",
                    Large("Крупнее", Icons.ZoomIn, () => ScaleDiagrams(1.4)),
                    Large("Мельче", Icons.ZoomOut, () => ScaleDiagrams(1 / 1.4))),
                Group("Таблицы",
                    Large("Реакции", Icons.Table, () => ShowPanel(PanelKey.Reactions)),
                    Large("Перемещения", Icons.Displacements, () => ShowPanel(PanelKey.Displacements)),
                    Large("Усилия", Icons.Table, () => ShowPanel(PanelKey.Forces))),
                Group("Экспорт",
                    Large("В CSV", Icons.Export, () => _ = ExportCsv()))),

            Tab("Прочность",
                Group("Проверка",
                    ViewButton("σ/[σ] на схеме", Icons.Strength, ResultView.Stress, "5"),
                    Large("Таблица проверки", Icons.Table, () => ShowPanel(PanelKey.Strength))),
                Group("Подбор",
                    Large("Подобрать профиль", Icons.SelectProfile, SelectProfileForSection)),
                Group("Материалы",
                    Large("Справочник", Icons.Material, AddCatalogMaterial))),

            Tab("Вид",
                Group("Схема",
                    Large("Показать всё", Icons.Fit, Scheme.FitAll, "Ctrl+F")),
                Group("Подписи и сетка",
                    Toggle("Номера узлов", Icons.NodeIds, () => Scheme.ShowNodeIds, v => Scheme.ShowNodeIds = v),
                    Toggle("Номера стержней", Icons.BarIds, () => Scheme.ShowBarIds, v => Scheme.ShowBarIds = v),
                    Toggle("Сетка", Icons.Grid, () => Scheme.ShowGrid, v => Scheme.ShowGrid = v))),

            Tab("Справка",
                Group("Справка",
                    Large("Правила знаков", Icons.Signs, () => OnHelpSigns(null, new())),
                    Large("Клавиши", Icons.Keyboard, () => OnHelpKeys(null, new())))),
        };
        Ribbon.SelectedIndex = 1;   // «Главная»
    }

    /// <summary>Обновить нажатое состояние переключателей (инструмент, вид, показ).</summary>
    private void SyncRibbon()
    {
        foreach (var sync in _ribbonSync) sync();
    }

    private void ScaleDiagrams(double factor)
    {
        Scheme.DiagramScale *= factor;
        Scheme.InvalidateVisual();
    }

    // ---------- Построители элементов ленты ----------

    private static TabItem Tab(string header, params Control[] groups)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var g in groups) panel.Children.Add(g);
        return new TabItem { Header = header, Content = panel };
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

    private static object ButtonContent(string text, string icon) => new StackPanel
    {
        Spacing = 2,
        Children =
        {
            new PathIcon { Data = StreamGeometry.Parse(icon), Width = 24, Height = 24, HorizontalAlignment = HorizontalAlignment.Center },
            new TextBlock { Text = text, Classes = { "ribbon-label" } },
        },
    };

    /// <summary>Подсказка с клавишей; на macOS вместо Ctrl показывается ⌘.</summary>
    private static string Tip(string text, string? shortcut)
    {
        if (shortcut is null) return text;
        if (CommandModifier == KeyModifiers.Meta) shortcut = shortcut.Replace("Ctrl+", "⌘").Replace("Shift+", "⇧");
        return $"{text} ({shortcut})";
    }

    private static Button Large(string text, string icon, Action action, string? shortcut = null)
    {
        var b = new Button { Content = ButtonContent(text, icon), Classes = { "ribbon" } };
        ToolTip.SetTip(b, Tip(text.Replace("­", ""), shortcut));
        b.Click += (_, _) => action();
        return b;
    }

    private ToggleButton Toggle(string text, string icon, Func<bool> get, Action<bool> set, string? shortcut = null, Action? click = null)
    {
        var b = new ToggleButton { Content = ButtonContent(text, icon), Classes = { "ribbon" } };
        ToolTip.SetTip(b, Tip(text.Replace("­", ""), shortcut));
        b.Click += (_, _) =>
        {
            set(!get());
            click?.Invoke();
            Scheme.InvalidateVisual();
            SyncRibbon();
        };
        _ribbonSync.Add(() => b.IsChecked = get());
        return b;
    }

    private ToggleButton ToolButton(string text, string icon, Tool tool, string key) =>
        Toggle(text, icon, () => _settings.Tool == tool, _ => SetTool(tool), key);

    private ToggleButton ViewButton(string text, string icon, ResultView view, string key) =>
        Toggle(text, icon, () => Scheme.View == view, _ => SetView(view), key);

    /// <summary>Опора выбранного типа: включает инструмент «Опора» с этим типом.</summary>
    private ToggleButton SupportButton(string text, string icon, SupportKind kind) =>
        Toggle(text, icon, () => _settings.Tool == Tool.Support && _settings.SupportKind == kind, _ =>
        {
            _settings.SupportKind = kind;
            SetTool(Tool.Support);
        }, "S");
}
