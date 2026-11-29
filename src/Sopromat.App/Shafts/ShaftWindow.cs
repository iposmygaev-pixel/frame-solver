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

/// <summary>
/// Модуль «Вал»: вал «как на чертеже» с эпюрами под ним, таблицы ступеней, соединений, опор и нагрузок,
/// проверка расчётных сечений на статическую прочность и выносливость с учётом концентраторов.
/// </summary>
public sealed partial class ShaftWindow : Window
{
    private const double mm = 1e-3;
    private readonly ShaftDocument _doc;
    internal ShaftView View { get; } = new();
    internal TabControl Ribbon { get; } = new() { Classes = { "ribbon" } };
    internal TabControl Tables { get; } = new() { Classes = { "tables" } };
    /// <summary>Дерево вала (как Outline в Ansys) и «Подробности» выбранного пункта.</summary>
    internal TreeView ModelTree { get; } = new();
    internal ScrollViewer DetailsPanel { get; } = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    internal TextBlock DetailsCaption { get; } = new() { Text = "Подробности", TextTrimming = TextTrimming.CharacterEllipsis };
    private Grid _work = null!;
    private GridSplitter _tablesSplit = null!;
    private GridLength _tablesHeight = new(230);
    private readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly List<Action> _sync = new();
    private bool _updating;

    internal ObservableCollection<SectionCheckRow> Checks { get; } = new();
    private readonly ObservableCollection<BearingCheckRow> _bearingChecks = new();
    private readonly ObservableCollection<JointCheckRow> _jointChecks = new();
    private readonly ObservableCollection<StiffnessRow> _stiffness = new();
    internal DataGrid ChecksGrid { get; private set; } = null!;
    private Button _undo = null!, _redo = null!;

    public ShaftDocument Document => _doc;

    // Вкладки таблиц результатов внизу.
    private const int TabChecks = 0, TabJointChecks = 1, TabBearingChecks = 2, TabStiffness = 3;

    public ShaftWindow(Shaft? shaft = null, string? path = null)
    {
        _doc = new ShaftDocument(shaft);
        if (path is not null && shaft is not null) _doc.Replace(shaft, path);
        Title = "Вал — Sopromat";
        Width = 1400; Height = 880; MinWidth = 900; MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        AppIcon.Apply(this);
        View.Document = _doc;
        View.Clicked += SelectAt;

        BuildRibbon();
        BuildTables();
        Content = Layout();
        BuildOutline();
        _doc.Changed += Refresh;
        _doc.Failed += m => ShowMessage(m, error: true);
        Refresh();
    }

    // ================= Раскладка =================

    private Control Layout()
    {
        var ribbonBorder = new Border
        {
            Child = Ribbon, BorderThickness = new Thickness(0, 0, 0, 1),
            [!Border.BackgroundProperty] = this.GetResourceObservable("ToolbarBackground").ToBinding(),
            [!Border.BorderBrushProperty] = this.GetResourceObservable("FrameBorder").ToBinding(),
        };
        DockPanel.SetDock(ribbonBorder, Dock.Top);
        var status = new Border
        {
            Padding = new Thickness(6, 2), BorderThickness = new Thickness(0, 1, 0, 0), Child = _status, MinHeight = 22,
            [!Border.BackgroundProperty] = this.GetResourceObservable("StatusBackground").ToBinding(),
            [!Border.BorderBrushProperty] = this.GetResourceObservable("FrameBorder").ToBinding(),
        };
        DockPanel.SetDock(status, Dock.Bottom);

        Border Caption(Control text) => new()
        {
            Classes = { "caption" }, Child = text,
        };
        var treeCaption = Caption(new TextBlock { Text = "Дерево вала" });
        DockPanel.SetDock(treeCaption, Dock.Top);
        var detailsCaption = Caption(DetailsCaption);
        DockPanel.SetDock(detailsCaption, Dock.Top);
        var left = new Grid
        {
            RowDefinitions = new RowDefinitions("*,5,330"),
            [!Panel.BackgroundProperty] = this.GetResourceObservable("PanelBackground").ToBinding(),
        };
        left.Children.Add(new DockPanel { Children = { treeCaption, ModelTree } });
        var lsplit = new GridSplitter { ResizeDirection = GridResizeDirection.Rows, [!TemplatedControl.BackgroundProperty] = this.GetResourceObservable("FrameBorder").ToBinding() };
        Grid.SetRow(lsplit, 1); left.Children.Add(lsplit);
        var details = new DockPanel { Children = { detailsCaption, DetailsPanel } };
        Grid.SetRow(details, 2); left.Children.Add(details);

        var work = _work = new Grid { RowDefinitions = new RowDefinitions("*,5,230") };
        work.Children.Add(new Border { Child = View, BorderThickness = new Thickness(1, 0, 0, 0), [!Border.BorderBrushProperty] = this.GetResourceObservable("FrameBorder").ToBinding() });
        var split = _tablesSplit = new GridSplitter { ResizeDirection = GridResizeDirection.Rows, [!TemplatedControl.BackgroundProperty] = this.GetResourceObservable("FrameBorder").ToBinding() };
        Grid.SetRow(split, 1); work.Children.Add(split);
        Tables.Background = (IBrush?)this.FindResource("PanelBackground");
        Grid.SetRow(Tables, 2); work.Children.Add(Tables);

        var main = new Grid { ColumnDefinitions = new ColumnDefinitions("320,5,*") };
        main.Children.Add(left);
        var vsplit = new GridSplitter { ResizeDirection = GridResizeDirection.Columns, [!TemplatedControl.BackgroundProperty] = this.GetResourceObservable("FrameBorder").ToBinding() };
        Grid.SetColumn(vsplit, 1); main.Children.Add(vsplit);
        Grid.SetColumn(work, 2); main.Children.Add(work);

        return new DockPanel { Children = { ribbonBorder, status, main } };
    }

    // ================= Лента =================

    private void BuildRibbon()
    {
        Ribbon.ItemsSource = new[]
        {
            Tab("Файл", null,
                Group("Вал",
                    Large("Новый", Icons.New, () => _ = NewShaft(), "Ctrl+N", "Новый вал"),
                    Large("Открыть", Icons.Open, () => _ = OpenShaft(), "Ctrl+O", "Открыть вал (*.shaft.json)"),
                    Large("Сохранить", Icons.Save, () => _ = SaveShaft(false), "Ctrl+S"),
                    Large("Сохранить как", Icons.SaveAs, () => _ = SaveShaft(true)),
                    Recent(path => _ = OpenRecent(path))),
                Group("Пример",
                    Large("Вал редуктора", Icons.ShaftModule, () => _ = LoadExample(), tip: "Тихоходный вал цилиндрического редуктора: полумуфта, колесо, подшипники")),
                Group("Отчёт",
                    Large("Отчёт PDF", Icons.Report, () => _ = ExportPdf(), tip: "Отчёт: геометрия, нагрузки, эпюры, проверка сечений"),
                    Large("Эскиз DXF", Icons.Export, () => _ = ExportDxf(), tip: "Эскиз вала для КОМПАС-3D / AutoCAD: контур, галтели, пазы, размеры, посадки, шероховатость")),
                Group("Окно",
                    Large("Закрыть", Icons.Exit, Close))),

            Tab("Вал", null,
                Group("Правка",
                    _undo = Large("Отменить", Icons.Undo, _doc.Undo, "Ctrl+Z"),
                    _redo = Large("Повторить", Icons.Redo, _doc.Redo, "Ctrl+Y")),
                Group("Проектирование",
                    Large("Подобрать диаметры", Icons.SelectProfile, () => _ = DesignDiameters(),
                        tip: "Проектировочный расчёт: диаметры ступеней по нагрузкам, подшипники и шпонки — с предварительным просмотром")),
                Group("Геометрия",
                    Large("Ступень", Icons.ShaftStep, AddStep, tip: "Добавить ступень после выбранной в дереве (или в конец)"),
                    Large("Удалить", Icons.Delete, DeleteSelected, "Del", "Удалить выбранный в дереве элемент")),
                Group("Соединения и ослабления",
                    Large("Шпонка", Icons.Keyway, () => _ = AddJoint(JointKind.Keyway), tip: "Шпоночный паз под призматическую шпонку (размеры по ГОСТ 23360 подставляются по диаметру)"),
                    Large("Шлицы", Icons.Spline, () => _ = AddJoint(JointKind.StraightSpline), tip: "Шлицевой участок (прямобочные или эвольвентные)"),
                    Large("Посадка", Icons.PressFit, () => _ = AddJoint(JointKind.PressFit), tip: "Посадка с натягом: колесо, полумуфта, кольцо подшипника"),
                    Large("Канавка", Icons.RingGroove, () => _ = AddJoint(JointKind.RingGroove), tip: "Канавка под стопорное кольцо")),
                Group("Опоры",
                    Large("Подшипник", Icons.Bearing, AddBearing, tip: "Опора вала; осевую силу воспринимает одна — отметьте её в «Подробностях»")),
                Group("Нагрузки",
                    DriveButton(),
                    Large("Нагрузка", Icons.ShaftLoad, AddLoad, tip: "Силы, моменты и крутящий момент в сечении — значения в «Подробностях»")),
                Group("Материал",
                    Large("Справочник", Icons.Material, () => _ = PickMaterial(), tip: "Материал вала из справочника (σт, σв)"))),

            Tab("Эпюры", null,
                Group("Изгиб",
                    DiagramToggle("Mв", Icons.DiagramM, ShaftDiagram.Mv, "Изгибающий момент в вертикальной плоскости"),
                    DiagramToggle("Mг", Icons.DiagramM, ShaftDiagram.Mh, "Изгибающий момент в горизонтальной плоскости"),
                    DiagramToggle("M сумм.", Icons.DiagramM, ShaftDiagram.M, "Суммарный изгибающий момент √(Mв² + Mг²)")),
                Group("Кручение и напряжения",
                    DiagramToggle("T", Icons.DiagramQ, ShaftDiagram.T, "Крутящий момент"),
                    DiagramToggle("σэкв", Icons.Strength, ShaftDiagram.Stress, "Эквивалентное напряжение по III теории (номинальное, по диаметру ступени)"),
                    DiagramToggle("Прогиб", Icons.Deformed, ShaftDiagram.Deflection, "Суммарный прогиб √(fв² + fг²)"),
                    DiagramToggle("Закручивание", Icons.Buckling, ShaftDiagram.Twist, "Угол закручивания сечений относительно левого торца, °"))),

            Tab("Справка", null,
                Group("Справка",
                    Large("Расчёт вала", Icons.Help, () => _ = Help(), "F1", "Порядок работы и методика расчёта"))),
        };
        Ribbon.SelectedIndex = 1;
    }

    private ToggleButton DiagramToggle(string text, IconLayer[] icon, ShaftDiagram d, string tip)
    {
        var b = new ToggleButton { Content = ButtonContent(text, icon), Classes = { "ribbon" } };
        ToolTip.SetTip(b, tip);
        b.Click += (_, _) =>
        {
            if (!View.Diagrams.Remove(d)) View.Diagrams.Add(d);
            View.InvalidateVisual();
            Sync();
        };
        _sync.Add(() => b.IsChecked = View.Diagrams.Contains(d));
        return b;
    }

    private void Sync()
    {
        foreach (var s in _sync) s();
        _undo.IsEnabled = _doc.CanUndo;
        _redo.IsEnabled = _doc.CanRedo;
    }

}
