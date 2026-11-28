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

public partial class MainWindow : Window
{
    private readonly EditorDocument _doc = new();
    private readonly ToolSettings _settings = new();
    private readonly Dictionary<Tool, ToggleButton> _toolButtons = new();
    private readonly Dictionary<ResultView, ToggleButton> _viewButtons = new();
    private bool _updating;
    private string _paramLists = "";
    private bool _forceClose;

    // Таблицы ввода
    private readonly ObservableCollection<NodeRow> _nodes = new();
    private readonly ObservableCollection<BarRow> _bars = new();
    private readonly ObservableCollection<SupportRow> _supports = new();
    private readonly ObservableCollection<NodalLoadRow> _nodalLoads = new();
    private readonly ObservableCollection<PointLoadRow> _pointLoads = new();
    private readonly ObservableCollection<DistributedLoadRow> _distLoads = new();
    private readonly ObservableCollection<SectionRow> _sections = new();
    private readonly ObservableCollection<MaterialRow> _materials = new();
    private readonly ObservableCollection<LoadCaseRow> _cases = new();
    private readonly ObservableCollection<CombinationRow> _combos = new();
    // Таблицы результатов
    private readonly ObservableCollection<ReactionRow> _reactions = new();
    private readonly ObservableCollection<DisplacementRow> _displacements = new();
    private readonly ObservableCollection<ForceRow> _forces = new();
    private readonly ObservableCollection<StrengthRow> _strength = new();
    private DataGrid _sectionsGrid = null!;
    private TextBlock _strengthSummary = null!;
    private TextBox _safetyBox = null!;

    private readonly Dictionary<DataGrid, Action<IList<object>>> _deleteRows = new();
    private DataGrid _nodesGrid = null!, _barsGrid = null!, _nodalGrid = null!, _pointGrid = null!, _distGrid = null!;
    // Панели таблиц (нижняя часть рабочей области), выбираются деревом модели.
    private readonly Dictionary<string, (string title, Control content)> _panels = new();
    private readonly Dictionary<string, TreeViewItem> _treeItems = new();
    private TreeViewItem _casesNode = null!, _combosNode = null!;
    private string _panelKey = "nodes";
    private static readonly HashSet<string> ResultPanels = new() { "reactions", "displacements", "forces", "strength" };
    private TextBlock _loadsCaption = null!;

    private sealed record CaseItem(int Key, string Text)
    {
        public override string ToString() => Text;
    }

    public MainWindow()
    {
        InitializeComponent();

        Scheme.Document = _doc;
        Scheme.Settings = _settings;
        Scheme.CursorMoved += (x, y) => CoordText.Text = $"X {x:F3}  Y {y:F3} м";
        Scheme.Message += msg => ShowMessage(msg);

        BuildToolButtons();
        BuildViewButtons();
        BuildTabs();
        BuildTree();
        BuildExamplesMenu();

        CaseBox.SelectionChanged += (_, _) =>
        {
            if (_updating || CaseBox.SelectedItem is not CaseItem item) return;
            _doc.SetActive(item.Key);
        };
        ReactionsCheck.IsCheckedChanged += (_, _) => { Scheme.ShowReactions = ReactionsCheck.IsChecked == true; Scheme.InvalidateVisual(); };
        LoadsCheck.IsCheckedChanged += (_, _) => { Scheme.ShowLoads = LoadsCheck.IsChecked == true; Scheme.InvalidateVisual(); };

        _doc.Changed += RefreshAll;
        _doc.Failed += msg => ShowMessage(msg, error: true);
        _doc.SelectionChanged += SyncSelectionToTables;

        AdaptShortcutsToPlatform();
        SetTool(Tool.Select);
        RefreshAll();
        ShowPanel("nodes");
    }

    /// <summary>Модификатор команд: Ctrl на Windows/Linux, ⌘ (Cmd) на macOS.</summary>
    private static KeyModifiers CommandModifier =>
        Application.Current?.PlatformSettings?.HotkeyConfiguration.CommandModifiers ?? KeyModifiers.Control;

    /// <summary>На macOS подписи пунктов меню показывают ⌘ вместо Ctrl.</summary>
    private void AdaptShortcutsToPlatform()
    {
        var cmd = CommandModifier;
        if (cmd == KeyModifiers.Control) return;
        void Walk(IEnumerable<object?> items)
        {
            foreach (var item in items.OfType<MenuItem>())
            {
                if (item.InputGesture is { } g && g.KeyModifiers.HasFlag(KeyModifiers.Control))
                    item.InputGesture = new KeyGesture(g.Key, (g.KeyModifiers & ~KeyModifiers.Control) | cmd);
                Walk(item.Items);
            }
        }
        Walk(MainMenu.Items);
    }

    // Для UI-тестов
    internal EditorDocument Document => _doc;
    internal SchemeView SchemeControl => Scheme;
    internal ToolSettings Settings => _settings;
    internal void SelectTool(Tool tool) => SetTool(tool);
    internal void SelectView(ResultView view) => SetView(view);
    internal DataGrid NodesGrid => _nodesGrid;
    internal void ShowNodesTable() => ShowPanel("nodes");
    internal string CurrentPanel => _panelKey;

    public void OpenFile(string path)
    {
        try
        {
            _doc.Open(path);
            Scheme.FitAll();
        }
        catch (Exception ex) when (ex is ProjectFormatException or IOException or UnauthorizedAccessException)
        {
            ShowMessage(ex.Message, error: true);
        }
    }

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
        HintText.Foreground = new SolidColorBrush(Color.FromRgb(64, 64, 64));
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

        if (p.Count > 0) p.Add(new Border { Width = 1, Background = Brushes.Silver, Margin = new Thickness(10, 2) });
        AddLabel("Шаг сетки, м");
        var steps = new[] { "0.05", "0.1", "0.25", "0.5", "1", "2" };
        var stepBox = new ComboBox { ItemsSource = steps, Width = 80, SelectedItem = s.GridStep.ToString(Culture) };
        stepBox.SelectionChanged += (_, _) =>
        {
            if (TryParse(stepBox.SelectedItem as string, out double v)) { s.GridStep = v; Scheme.InvalidateVisual(); }
        };
        p.Add(stepBox);

        void AddLabel(string text) => p.Add(new TextBlock { Text = text, Classes = { "label" } });
        void AddNote(string text) => p.Add(new TextBlock { Text = text, Classes = { "label" }, Foreground = Brushes.DimGray });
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

    // ================= Таблицы =================

    private void BuildTabs()
    {
        IEnumerable<string> Sections() => _doc.Model.Sections.Select(s => $"{s.Id}: {s.Name}");
        IEnumerable<string> Materials() => _doc.Model.Materials.Select(s => $"{s.Id}: {s.Name}");

        _nodesGrid = GridFactory.Grid(_nodes).Text("№", nameof(NodeRow.Id), true, 50)
            .Text("X, м", nameof(NodeRow.X)).Text("Y, м", nameof(NodeRow.Y)).Text("Опора", nameof(NodeRow.Support), true, 170);
        Register(_nodesGrid, rows => _doc.Edit(m => { foreach (NodeRow r in rows) m.DeleteNode(r.Id); }));

        _barsGrid = GridFactory.Grid(_bars).Text("№", nameof(BarRow.Id), true, 54)
            .Text("Нач.", nameof(BarRow.Start), width: 50).Text("Кон.", nameof(BarRow.End), width: 50)
            .Text("L, м", nameof(BarRow.Length), true, 60)
            .Combo("Сечение", nameof(BarRow.Section), Sections, 170)
            .Combo("Материал", nameof(BarRow.Material), Materials, 120)
            .Check("Шарн. н.", nameof(BarRow.StartHinge)).Check("Шарн. к.", nameof(BarRow.EndHinge));
        Register(_barsGrid, rows => _doc.Edit(m => { foreach (BarRow r in rows) m.DeleteBar(r.Id); }));

        var supportsGrid = GridFactory.Grid(_supports).Text("Узел", nameof(SupportRow.Node), true, 54)
            .Combo("Тип", nameof(SupportRow.Kind), () => SupportRow.Kinds, 170)
            .Check("X", nameof(SupportRow.FixX), 36).Check("Y", nameof(SupportRow.FixY), 36).Check("φ", nameof(SupportRow.FixRz), 36)
            .Text("Угол, °", nameof(SupportRow.Angle), width: 60)
            .Text("kx, кН/м", nameof(SupportRow.SpringX)).Text("ky, кН/м", nameof(SupportRow.SpringY))
            .Text("kφ, кН·м/рад", nameof(SupportRow.SpringRz), width: 90);
        Register(supportsGrid, rows => _doc.Edit(m => { foreach (SupportRow r in rows) m.Supports.RemoveAll(s => s.NodeId == r.Node); }));

        _nodalGrid = GridFactory.Grid(_nodalLoads).Text("Узел", nameof(NodalLoadRow.Node), width: 50)
            .Text("Fx, кН", nameof(NodalLoadRow.Fx)).Text("Fy, кН", nameof(NodalLoadRow.Fy)).Text("M, кН·м", nameof(NodalLoadRow.Mz));
        _pointGrid = GridFactory.Grid(_pointLoads).Text("Стерж.", nameof(PointLoadRow.Bar), width: 50)
            .Text("a, м", nameof(PointLoadRow.Position), width: 60)
            .Text("Fx, кН", nameof(PointLoadRow.Fx)).Text("Fy, кН", nameof(PointLoadRow.Fy)).Text("M, кН·м", nameof(PointLoadRow.Mz))
            .Check("Местн. оси", nameof(PointLoadRow.Local), 80);
        _distGrid = GridFactory.Grid(_distLoads).Text("Стерж.", nameof(DistributedLoadRow.Bar), width: 50)
            .Text("от, м", nameof(DistributedLoadRow.Start), width: 55).Text("до, м", nameof(DistributedLoadRow.End), width: 55)
            .Text("q1, кН/м", nameof(DistributedLoadRow.Q1)).Text("q2, кН/м", nameof(DistributedLoadRow.Q2))
            .Combo("Направл.", nameof(DistributedLoadRow.Direction), () => DistributedLoadRow.Directions, 90)
            .Check("Проекц.", nameof(DistributedLoadRow.Projected), 65);
        foreach (var g in new[] { _nodalGrid, _pointGrid, _distGrid })
            Register(g, rows => DeleteLoads(rows.Cast<object>()));

        var sectionsGrid = _sectionsGrid = GridFactory.Grid(_sections).Text("№", nameof(SectionRow.Id), true, 48)
            .Text("Название", nameof(SectionRow.Name), width: 200)
            .Text("A, см²", nameof(SectionRow.A)).Text("I, см⁴", nameof(SectionRow.I), width: 80)
            .Text("W, см³", nameof(SectionRow.W), width: 76)
            .Text("Стержней", nameof(SectionRow.Used), true, 70);
        Register(sectionsGrid, rows => DeleteUsed(rows.Cast<SectionRow>().Select(r => r.Id), isSection: true));

        var materialsGrid = GridFactory.Grid(_materials).Text("№", nameof(MaterialRow.Id), true, 48)
            .Text("Название", nameof(MaterialRow.Name), width: 220).Text("E, МПа", nameof(MaterialRow.E), width: 90)
            .Text("σт, МПа", nameof(MaterialRow.Yield), width: 76).Text("σв, МПа", nameof(MaterialRow.Ultimate), width: 76);
        Register(materialsGrid, rows => DeleteUsed(rows.Cast<MaterialRow>().Select(r => r.Id), isSection: false));

        var casesGrid = GridFactory.Grid(_cases).Text("№", nameof(LoadCaseRow.Id), true, 48)
            .Text("Загружение", nameof(LoadCaseRow.Name), width: 240).Text("Нагрузок", nameof(LoadCaseRow.Count), true, 70);
        Register(casesGrid, rows => _doc.Edit(m => { foreach (LoadCaseRow r in rows) m.DeleteLoadCase(r.Id); }));
        var combosGrid = GridFactory.Grid(_combos).Text("№", nameof(CombinationRow.Id), true, 48)
            .Text("Сочетание", nameof(CombinationRow.Name), width: 170).Text("Формула (k*№ + …)", nameof(CombinationRow.Formula), width: 230);
        Register(combosGrid, rows => _doc.Edit(m => { foreach (CombinationRow r in rows) m.Combinations.RemoveAll(c => c.Id == r.Id); }));

        var reactionsGrid = GridFactory.Grid(_reactions, readOnly: true).Text("Узел", "Node", true, 60)
            .Text("Rx, кН", "Rx", true, 90).Text("Ry, кН", "Ry", true, 90).Text("M, кН·м", "Mz", true, 90);
        var dispGrid = GridFactory.Grid(_displacements, readOnly: true).Text("Узел", "Node", true, 60)
            .Text("ux, мм", "Ux", true, 90).Text("uy, мм", "Uy", true, 90).Text("φ, мрад", "Rz", true, 90);
        var forcesGrid = GridFactory.Grid(_forces, readOnly: true).Text("Ст.", "Bar", true, 48).Text("L", "L", true, 50)
            .Text("N н.", "N1", true, 72).Text("N к.", "N2", true, 72).Text("Q н.", "Q1", true, 72).Text("Q к.", "Q2", true, 72)
            .Text("M н.", "M1", true, 76).Text("M к.", "M2", true, 76)
            .Text("M max", "MMax", true, 76).Text("x", "XMax", true, 50).Text("M min", "MMin", true, 76).Text("x", "XMin", true, 50)
            .Text("|w| мм", "WMax", true, 60);

        var strengthGrid = GridFactory.Grid(_strength, readOnly: true).Text("Ст.", "Bar", true, 48)
            .Text("Статус", "Status", true, 125)
            .Text("K = σ/[σ]", "K", true, 90).Text("n факт", "Safety", true, 80)
            .Text("σmax, МПа", "Sigma", true, 96).Text("[σ], МПа", "Allowable", true, 90)
            .Text("x, м", "X", true, 64).Text("Загружение", "Case", true, 150)
            .Text("Сечение", "Section", true, 170).Text("Материал", "Material", true, 170);
        strengthGrid.LoadingRow += (_, e) =>
        {
            e.Row.Background = (e.Row.DataContext as StrengthRow)?.State switch
            {
                StrengthStatus.Exceeded => new SolidColorBrush(Color.FromRgb(255, 215, 215)),
                StrengthStatus.NoData => new SolidColorBrush(Color.FromRgb(235, 235, 235)),
                _ => Brushes.Transparent,
            };
        };
        _strengthSummary = new TextBlock { Margin = new Thickness(2, 4), TextWrapping = TextWrapping.Wrap };
        _safetyBox = new TextBox { Width = 60 };
        _safetyBox.LostFocus += (_, _) => ApplySafety();
        _safetyBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { ApplySafety(); e.Handled = true; } };
        var strengthHeader = new StackPanel
        {
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children =
                    {
                        new TextBlock { Text = "Коэффициент запаса n =", Classes = { "label" }, Margin = new Thickness(2, 0, 4, 0) },
                        _safetyBox,
                        new TextBlock { Text = "[σ] = σт / n.  σ = |N|/A + |M|/W, по огибающей всех загружений и сочетаний.", Classes = { "label" }, Foreground = Brushes.DimGray },
                    },
                },
                _strengthSummary,
            },
        };
        DockPanel.SetDock(strengthHeader, Dock.Top);

        _loadsCaption = new TextBlock { FontWeight = FontWeight.SemiBold, Margin = new Thickness(2, 2, 2, 4) };
        Action export = () => _ = ExportCsv();
        _panels["nodes"] = ("Узлы", Panel(_nodesGrid, ("Добавить узел", () => _doc.Edit(m => m.AddNode(0, 0)))));
        _panels["bars"] = ("Стержни", Panel(_barsGrid));
        _panels["supports"] = ("Опоры", Panel(supportsGrid));
        _panels["sections"] = ("Сечения", Panel(sectionsGrid,
            ("Из сортамента…", AddCatalogSection),
            ("Прямоугольник…", () => AddShapeSection(ShapeKind.Rectangle)),
            ("Круг…", () => AddShapeSection(ShapeKind.Circle)),
            ("Труба круглая…", () => AddShapeSection(ShapeKind.Pipe)),
            ("Труба прямоуг.…", () => AddShapeSection(ShapeKind.RectTube)),
            ("Подобрать профиль", SelectProfileForSection)));
        _panels["materials"] = ("Материалы", Panel(materialsGrid,
            ("Из справочника…", AddCatalogMaterial),
            ("Добавить", () => _doc.Edit(m => m.AddMaterial(Material.Steel())))));
        _panels["cases"] = ("Загружения", Panel(casesGrid, ("Добавить загружение", () => _doc.Edit(m => m.AddLoadCase($"Загружение {m.LoadCases.Count + 1}")))));
        _panels["loads"] = ("Нагрузки", LoadsPanel());
        _panels["combos"] = ("Сочетания", Panel(combosGrid, ("Добавить сочетание", AddCombination)));
        _panels["reactions"] = ("Реакции опор, кН / кН·м", Panel(reactionsGrid, ("Экспорт всех результатов в CSV…", export)));
        _panels["displacements"] = ("Перемещения узлов", Panel(dispGrid, ("Экспорт всех результатов в CSV…", export)));
        _panels["forces"] = ("Усилия в стержнях: начало / конец, экстремумы M (кН, кН·м, м)", Panel(forcesGrid, ("Экспорт всех результатов в CSV…", export)));
        _panels["strength"] = ("Проверка прочности по огибающей", new DockPanel { Children = { strengthHeader, strengthGrid } });

        foreach (var (grid, sel) in new (DataGrid, Func<object, Selection?>)[]
                 {
                     (_nodesGrid, o => new Selection.NodeSel(((NodeRow)o).Id)),
                     (_barsGrid, o => new Selection.BarSel(((BarRow)o).Id)),
                     (_nodalGrid, o => new Selection.LoadSel(((NodalLoadRow)o).CaseId, ((NodalLoadRow)o).Index)),
                     (_pointGrid, o => new Selection.LoadSel(((PointLoadRow)o).CaseId, ((PointLoadRow)o).Index)),
                     (_distGrid, o => new Selection.LoadSel(((DistributedLoadRow)o).CaseId, ((DistributedLoadRow)o).Index)),
                 })
        {
            grid.SelectionChanged += (_, _) =>
            {
                if (_updating || grid.SelectedItems.Count != 1 || grid.SelectedItem is null) return;
                _updating = true;
                try { _doc.Select(sel(grid.SelectedItem)); } finally { _updating = false; }
            };
        }
    }

    private Control LoadsPanel()
    {
        // Три таблицы рядом: узловые, сосредоточенные на стержнях, распределённые.
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("3*,4*,5*"), RowDefinitions = new RowDefinitions("Auto,*") };
        void Add(int col, string caption, DataGrid grid)
        {
            var t = new TextBlock { Text = caption, Margin = new Thickness(2, 2, 2, 2), Foreground = Brushes.DimGray };
            grid.Margin = new Thickness(0, 0, col < 2 ? 4 : 0, 0);
            Grid.SetColumn(t, col); Grid.SetColumn(grid, col); Grid.SetRow(grid, 1);
            g.Children.Add(t); g.Children.Add(grid);
        }
        Add(0, "В узлах (глобальные оси)", _nodalGrid);
        Add(1, "Сосредоточенные на стержнях (a — от начала)", _pointGrid);
        Add(2, "Распределённые (пустое «до» — до конца стержня)", _distGrid);
        var top = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        top.Children.Add(_loadsCaption);
        top.Children.Add(Buttons(("Удалить выбранные", () => DeleteLoads(
            _nodalGrid.SelectedItems.Cast<object>().Concat(_pointGrid.SelectedItems.Cast<object>()).Concat(_distGrid.SelectedItems.Cast<object>())))));
        DockPanel.SetDock(top, Dock.Top);
        return new DockPanel { Children = { top, g } };
    }

    // ================= Дерево модели =================

    private void BuildTree()
    {
        TreeViewItem Item(string key, bool expanded = false)
        {
            var t = new TreeViewItem { Tag = key, IsExpanded = expanded };
            _treeItems[key] = t;
            return t;
        }

        var scheme = Item("scheme", true);
        scheme.Items.Add(Item("nodes"));
        scheme.Items.Add(Item("bars"));
        scheme.Items.Add(Item("supports"));
        scheme.Items.Add(Item("sections"));
        scheme.Items.Add(Item("materials"));

        _casesNode = Item("cases", true);
        _combosNode = Item("combos", true);
        var loading = Item("loading", true);
        loading.Items.Add(_casesNode);
        loading.Items.Add(_combosNode);

        var results = Item("results", true);
        results.Items.Add(Item("reactions"));
        results.Items.Add(Item("displacements"));
        results.Items.Add(Item("forces"));
        results.Items.Add(Item("strength"));

        ModelTree.Items.Add(scheme);
        ModelTree.Items.Add(loading);
        ModelTree.Items.Add(results);
        ModelTree.SelectionChanged += (_, _) =>
        {
            if (_updating || ModelTree.SelectedItem is not TreeViewItem { Tag: string key }) return;
            OnTreeSelected(key);
        };
    }

    /// <summary>Подписи и состав дерева по текущей модели.</summary>
    private void UpdateTree()
    {
        var m = _doc.Model;
        void H(string key, string text) => _treeItems[key].Header = text;
        H("scheme", "Расчётная схема");
        H("nodes", $"Узлы ({m.Nodes.Count})");
        H("bars", $"Стержни ({m.Bars.Count})");
        H("supports", $"Опоры ({m.Supports.Count})");
        H("sections", $"Сечения ({m.Sections.Count})");
        H("materials", $"Материалы ({m.Materials.Count})");
        H("loading", "Нагрузки");
        H("cases", $"Загружения ({m.LoadCases.Count})");
        H("combos", $"Сочетания ({m.Combinations.Count})");
        H("results", _doc.Result is null ? "Результаты — нет расчёта" : "Результаты");
        H("reactions", "Реакции опор");
        H("displacements", "Перемещения");
        H("forces", "Усилия N, Q, M");
        int bad = _doc.Strength.Count(b => b.Status == StrengthStatus.Exceeded);
        H("strength", _doc.Strength.Count == 0 ? "Прочность" : bad > 0 ? $"Прочность — превышение ({bad})" : "Прочность — OK");
        _treeItems["strength"].Foreground = bad > 0 ? new SolidColorBrush(Color.FromRgb(190, 0, 0)) : Brushes.Black;

        SyncChildren(_casesNode, m.LoadCases.Select(c => ($"case:{c.Id}", $"{c.Id}. {c.Name} ({c.Loads.Count})")).ToList());
        SyncChildren(_combosNode, m.Combinations.Select(c => ($"combo:{c.Id}", $"{c.Id}. {c.Name}")).ToList());

        // Подсветка активного загружения или сочетания
        string activeKey = _doc.ActiveKey > 0 ? $"case:{_doc.ActiveKey}" : $"combo:{-_doc.ActiveKey}";
        foreach (var (key, item) in _treeItems)
            if (key.StartsWith("case:") || key.StartsWith("combo:"))
                item.FontWeight = key == activeKey ? FontWeight.Bold : FontWeight.Normal;
    }

    private void SyncChildren(TreeViewItem parent, List<(string key, string header)> children)
    {
        var current = parent.Items.OfType<TreeViewItem>().Select(i => (string)i.Tag!).ToList();
        if (!current.SequenceEqual(children.Select(c => c.key)))
        {
            foreach (var k in current) _treeItems.Remove(k);
            parent.Items.Clear();
            foreach (var (key, _) in children)
            {
                var item = new TreeViewItem { Tag = key };
                _treeItems[key] = item;
                parent.Items.Add(item);
            }
        }
        foreach (var (key, header) in children) _treeItems[key].Header = header;
    }

    private void OnTreeSelected(string key)
    {
        if (key.StartsWith("case:") && int.TryParse(key[5..], out int caseId))
        {
            _doc.SetActive(caseId);
            ShowPanel("loads");
            return;
        }
        if (key.StartsWith("combo:") && int.TryParse(key[6..], out int comboId))
        {
            _doc.SetActive(-comboId);
            ShowPanel("combos");
            return;
        }
        switch (key)
        {
            case "scheme": ShowPanel("nodes"); return;
            case "loading": ShowPanel("cases"); return;
            case "results": ShowPanel("forces"); return;
            case "displacements": SetView(ResultView.Deformed); break;
            case "forces" when Scheme.View is not (ResultView.N or ResultView.Q or ResultView.M): SetView(ResultView.M); break;
            case "strength": SetView(ResultView.Stress); break;
            case "reactions": ReactionsCheck.IsChecked = true; break;
        }
        ShowPanel(key);
    }

    /// <summary>Показать таблицу раздела в нижней части рабочей области.</summary>
    internal void ShowPanel(string key)
    {
        if (!_panels.TryGetValue(key, out var panel)) return;
        _panelKey = key;
        TablePanel.Content = panel.content;
        UpdatePanelTitle();
        // Пункт дерева для панели: нагрузки — активное загружение, сочетания — активное сочетание.
        string treeKey = key switch
        {
            "loads" => _doc.ActiveKey > 0 ? $"case:{_doc.ActiveKey}" : "cases",
            "combos" when _doc.ActiveKey < 0 => $"combo:{-_doc.ActiveKey}",
            _ => key,
        };
        if (_treeItems.TryGetValue(treeKey, out var item) && !ReferenceEquals(ModelTree.SelectedItem, item))
        {
            bool was = _updating;
            _updating = true;
            try { ModelTree.SelectedItem = item; } finally { _updating = was; }
        }
    }

    private void UpdatePanelTitle()
    {
        var title = _panels[_panelKey].title;
        if (ResultPanels.Contains(_panelKey) && _panelKey != "strength")
        {
            var r = _doc.ActiveResult;
            title += r is null ? " — нет результатов" : $" — {(r.IsCombination ? "сочетание" : "загружение")} «{r.Name}»";
        }
        PanelTitle.Text = title;
    }

    private void Register(DataGrid grid, Action<IList<object>> delete) => _deleteRows[grid] = delete;

    private Control Panel(DataGrid grid, params (string text, Action action)[] buttons)
    {
        var all = buttons.ToList();
        if (_deleteRows.TryGetValue(grid, out var del))
            all.Add(("Удалить выбранные", () => { var rows = grid.SelectedItems.Cast<object>().ToList(); if (rows.Count > 0) del(rows); }));
        var dock = new DockPanel();
        if (all.Count > 0) dock.Children.Add(Buttons(all.ToArray()));
        dock.Children.Add(grid);
        return dock;
    }

    private static Control Buttons(params (string text, Action action)[] buttons)
    {
        var sp = new WrapPanel { Margin = new Thickness(0, 0, 0, 3) };
        foreach (var (text, action) in buttons)
        {
            var b = new Button { Content = text, Padding = new Thickness(8, 2), Margin = new Thickness(0, 0, 4, 3) };
            b.Click += (_, _) => action();
            sp.Children.Add(b);
        }
        DockPanel.SetDock(sp, Dock.Top);
        return sp;
    }

    private void DeleteLoads(IEnumerable<object> rows)
    {
        var keys = rows.Select(r => r switch
        {
            NodalLoadRow n => (n.CaseId, n.Index),
            PointLoadRow p => (p.CaseId, p.Index),
            DistributedLoadRow d => (d.CaseId, d.Index),
            _ => (-1, -1),
        }).Where(k => k.Item1 >= 0).OrderByDescending(k => k.Item2).ToList();
        if (keys.Count == 0) return;
        _doc.Edit(m =>
        {
            foreach (var (caseId, index) in keys) m.LoadCases.First(c => c.Id == caseId).Loads.RemoveAt(index);
        });
    }

    private void DeleteUsed(IEnumerable<int> ids, bool isSection)
    {
        var list = ids.ToList();
        var used = list.Where(id => _doc.Model.Bars.Any(b => (isSection ? b.SectionId : b.MaterialId) == id)).ToList();
        if (used.Count > 0)
        {
            ShowMessage($"{(isSection ? "Сечения" : "Материалы")} {string.Join(", ", used)} используются стержнями — сначала назначьте другие.", error: true);
            return;
        }
        _doc.Edit(m =>
        {
            if (isSection) m.Sections.RemoveAll(s => list.Contains(s.Id));
            else m.Materials.RemoveAll(s => list.Contains(s.Id));
        });
    }

    private void AddCombination()
    {
        if (_doc.Model.LoadCases.Count == 0) { ShowMessage("Сначала создайте загружения.", error: true); return; }
        _doc.Edit(m =>
        {
            var c = new LoadCombination(m.Combinations.Select(x => x.Id).DefaultIfEmpty(0).Max() + 1,
                $"Сочетание {m.Combinations.Count + 1}", m.LoadCases.Select(lc => (lc.Id, 1.0)).ToArray());
            m.Combinations.Add(c);
        });
    }

    private enum ShapeKind { Rectangle, Circle, Pipe, RectTube }

    private async void AddShapeSection(ShapeKind kind)
    {
        var (title, prompt, initial, count) = kind switch
        {
            ShapeKind.Rectangle => ("Прямоугольное сечение", "Ширина b и высота h (h — в плоскости изгиба), мм:", "40 80", 2),
            ShapeKind.Circle => ("Круглое сечение", "Диаметр d, мм:", "50", 1),
            ShapeKind.Pipe => ("Труба круглая", "Наружный диаметр D и толщина стенки t, мм:", "57 3.5", 2),
            _ => ("Труба прямоугольная", "Ширина b, высота h (в плоскости изгиба) и толщина t, мм:", "60 80 4", 3),
        };
        var text = await Dialogs.Prompt(this, title, prompt, initial);
        if (text is null) return;
        var parts = text.Split(new[] { ' ', ';', 'x', 'х', '×' }, StringSplitOptions.RemoveEmptyEntries);
        var v = new double[parts.Length];
        bool ok = parts.Length == count;
        for (int i = 0; ok && i < parts.Length; i++) ok = TryParse(parts[i], out v[i]) && v[i] > 0;
        if (ok && kind == ShapeKind.Pipe) ok = 2 * v[1] < v[0];
        if (ok && kind == ShapeKind.RectTube) ok = 2 * v[2] < Math.Min(v[0], v[1]);
        if (!ok) { ShowMessage("Неверные размеры сечения.", error: true); return; }
        var section = kind switch
        {
            ShapeKind.Rectangle => Section.Rectangle(0, v[0] * mm, v[1] * mm),
            ShapeKind.Circle => Section.Circle(0, v[0] * mm),
            ShapeKind.Pipe => Section.Pipe(0, v[0] * mm, v[1] * mm),
            _ => Section.RectangularTube(0, v[0] * mm, v[1] * mm, v[2] * mm),
        };
        _doc.Edit(m => m.AddSection(section));
    }

    private async void AddCatalogSection()
    {
        var all = Catalog.Families.SelectMany(f => f.Profiles).ToList();
        var items = all.Select(p => $"{p.Name}   A = {Short(p.A / cm2)} см², I = {Short(p.I / cm4)} см⁴, W = {Short(p.W / cm3)} см³").ToList();
        int k = await Dialogs.Choose(this, "Сортамент", "Профиль (изгиб в плоскости стенки):", items);
        if (k < 0) return;
        _doc.Edit(m => m.AddSection(all[k].Clone(0)));
    }

    private async void AddCatalogMaterial()
    {
        var items = Catalog.Materials.Select(x =>
            $"{x.Name}   E = {Short(x.E / MPa)} МПа, σт = {Short(x.YieldStrength / MPa)} МПа, σв = {Short(x.UltimateStrength / MPa)} МПа").ToList();
        int k = await Dialogs.Choose(this, "Справочник материалов", "Типовые значения; уточняйте по сертификату на прокат:", items);
        if (k < 0) return;
        _doc.Edit(m => m.AddMaterial(Catalog.Materials[k].Clone()));
    }

    /// <summary>Подбор наименьшего по массе профиля для выбранного в таблице сечения.</summary>
    private async void SelectProfileForSection()
    {
        if (_sectionsGrid.SelectedItem is not SectionRow row) { ShowMessage("Выберите сечение в таблице.", error: true); return; }
        if (_doc.Result is null) { ShowMessage("Подбор невозможен: расчёт не выполнен. " + _doc.Error, error: true); return; }
        if (_doc.Model.Bars.All(b => b.SectionId != row.Id)) { ShowMessage("Это сечение не назначено ни одному стержню.", error: true); return; }
        var section = _doc.Model.Sections.First(s => s.Id == row.Id);
        var families = Catalog.Families.ToList();
        int k = await Dialogs.Choose(this, "Подбор профиля", $"Подобрать «{section.Name}» из семейства:", families.Select(f => f.Name).ToList(),
            Math.Max(0, families.IndexOf(Catalog.FamilyOf(section) ?? families[0])));
        if (k < 0) return;
        var chosen = StrengthCheck.SelectProfile(_doc.Model, row.Id, families[k].Profiles);
        if (chosen is null)
        {
            ShowMessage($"В семействе «{families[k].Name}» нет профиля, удовлетворяющего условию прочности.", error: true);
            return;
        }
        _doc.Edit(m =>
        {
            var s = m.Sections.First(x => x.Id == row.Id);
            s.Name = chosen.Name; s.A = chosen.A; s.I = chosen.I; s.W = chosen.W;
        });
        ShowMessage($"Подобрано: {chosen.Name} (для всех стержней с этим сечением).");
    }

    private void ApplySafety()
    {
        if (TryParse(_safetyBox.Text, out double n) && n > 0) _doc.Edit(m => m.Design.SafetyFactor = n);
        else _safetyBox.Text = _doc.Model.Design.SafetyFactor.ToString("0.###", Culture);
    }

    // ================= Обновление =================

    private void RefreshAll()
    {
        _updating = true;
        try
        {
            Title = $"{_doc.Title} — Sopromat";
            var m = _doc.Model;

            var items = m.LoadCases.Select(c => new CaseItem(c.Id, $"{c.Id}. {c.Name}"))
                .Concat(m.Combinations.Select(c => new CaseItem(-c.Id, $"Сочетание {c.Id}. {c.Name}"))).ToList();
            CaseBox.ItemsSource = items;
            CaseBox.SelectedItem = items.FirstOrDefault(i => i.Key == _doc.ActiveKey);

            GridFactory.Sync(_nodes, m.Nodes.Select(n => new NodeRow(_doc, n.Id)).ToList());
            GridFactory.Sync(_bars, m.Bars.Select(b => new BarRow(_doc, b.Id)).ToList());
            GridFactory.Sync(_supports, m.Supports.Select(s => new SupportRow(_doc, s.NodeId)).ToList());
            GridFactory.Sync(_sections, m.Sections.Select(s => new SectionRow(_doc, s.Id)).ToList());
            GridFactory.Sync(_materials, m.Materials.Select(s => new MaterialRow(_doc, s.Id)).ToList());
            GridFactory.Sync(_cases, m.LoadCases.Select(s => new LoadCaseRow(_doc, s.Id)).ToList());
            GridFactory.Sync(_combos, m.Combinations.Select(s => new CombinationRow(_doc, s.Id)).ToList());

            var lc = _doc.ActiveLoadCase;
            var loads = lc?.Loads ?? new List<Load>();
            GridFactory.Sync(_nodalLoads, loads.Select((l, i) => (l, i)).Where(t => t.l is NodalLoad).Select(t => new NodalLoadRow(_doc, lc!.Id, t.i)).ToList());
            GridFactory.Sync(_pointLoads, loads.Select((l, i) => (l, i)).Where(t => t.l is BarPointLoad).Select(t => new PointLoadRow(_doc, lc!.Id, t.i)).ToList());
            GridFactory.Sync(_distLoads, loads.Select((l, i) => (l, i)).Where(t => t.l is BarDistributedLoad).Select(t => new DistributedLoadRow(_doc, lc!.Id, t.i)).ToList());
            _loadsCaption.Text = lc is null ? "Выбрано сочетание — нагрузки редактируются в загружениях." : $"Загружение {lc.Id}. {lc.Name}";

            RefreshResults();
            RefreshStrength();
            UpdateTree();
            UpdatePanelTitle();

            if (_doc.Error is { } err)
            {
                CalcText.Text = "⚠ " + err;
                CalcText.Foreground = new SolidColorBrush(Color.FromRgb(190, 0, 0));
                ToolTip.SetTip(CalcText, err);
            }
            else
            {
                CalcText.Text = $"Расчёт выполнен: узлов {m.Nodes.Count}, стержней {m.Bars.Count}, загружений {m.LoadCases.Count}, сочетаний {m.Combinations.Count}";
                CalcText.Foreground = new SolidColorBrush(Color.FromRgb(0, 110, 0));
                ToolTip.SetTip(CalcText, null);
            }

            // Списки сечений/материалов на панели инструмента «Стержень» — только если они изменились,
            // иначе поле ввода координат теряло бы фокус после каждой точки.
            string lists = string.Join("|", m.Sections.Select(x => $"{x.Id}:{x.Name}")) + "#" +
                           string.Join("|", m.Materials.Select(x => $"{x.Id}:{x.Name}"));
            if (_settings.Tool == Tool.Bar && lists != _paramLists) BuildParams();
            _paramLists = lists;
        }
        finally { _updating = false; }
    }

    private void RefreshResults()
    {
        var r = _doc.ActiveResult;
        static string K(double v) => Math.Abs(v) < 5e-6 ? "0.000" : (v / kN).ToString("F3", Culture);
        if (r is null)
        {
            _reactions.Clear(); _displacements.Clear(); _forces.Clear();
            return;
        }
        GridFactory.Replace(_reactions, r.Reactions.Select(x => new ReactionRow(x.NodeId, K(x.Rx), K(x.Ry), K(x.Mz))));
        GridFactory.Replace(_displacements, r.Displacements.Values.Select(d =>
            new DisplacementRow(d.NodeId, (d.Ux / mm).ToString("F3", Culture), (d.Uy / mm).ToString("F3", Culture), (d.Rz * 1e3).ToString("F3", Culture))));
        static string K2(double v) => Math.Abs(v) < 5e-6 ? "0.00" : (v / kN).ToString("F2", Culture);
        GridFactory.Replace(_forces, r.Bars.Values.Select(b =>
        {
            var s = b.Start; var e = b.End; var mx = b.Extremes(Quantity.M); var w = b.Extremes(Quantity.Deflection);
            return new ForceRow(b.BarId, b.Length.ToString("0.###", Culture), K2(s.N), K2(e.N), K2(s.Q), K2(e.Q), K2(s.M), K2(e.M),
                K2(mx.Max), mx.XMax.ToString("F2", Culture), K2(mx.Min), mx.XMin.ToString("F2", Culture),
                (Math.Abs(w.AbsMax) / mm).ToString("F2", Culture));
        }));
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
                b.X.ToString("F2", Culture), b.CaseName, status, b.Status);
        }));
        var checkedBars = list.Where(b => b.Status != StrengthStatus.NoData).ToList();
        int bad = list.Count(b => b.Status == StrengthStatus.Exceeded), noData = list.Count(b => b.Status == StrengthStatus.NoData);
        string worst = checkedBars.Count == 0 ? "" :
            checkedBars.MaxBy(b => b.Utilization) is { } w ? $"Наибольший K = {w.Utilization:F2} (стержень {w.BarId}, «{w.CaseName}»). " : "";
        _strengthSummary.Text = worst + (bad == 0 ? "Прочность всех проверенных стержней обеспечена." : $"Не проходят: {bad} стерж.") +
                                (noData > 0 ? $" Без проверки (нет W или σт): {noData}." : "");
        _strengthSummary.Foreground = bad > 0 ? new SolidColorBrush(Color.FromRgb(190, 0, 0)) : new SolidColorBrush(Color.FromRgb(0, 110, 0));
    }

    private void SyncSelectionToTables()
    {
        if (_updating) return;
        _updating = true;
        try
        {
            switch (_doc.Selected)
            {
                case Selection.NodeSel n:
                    ShowPanel("nodes");
                    SelectRow(_nodesGrid, _nodes.FirstOrDefault(r => r.Id == n.Id));
                    break;
                case Selection.BarSel b:
                    ShowPanel("bars");
                    SelectRow(_barsGrid, _bars.FirstOrDefault(r => r.Id == b.Id));
                    break;
                case Selection.LoadSel l:
                    ShowPanel("loads");
                    SelectRow(_nodalGrid, _nodalLoads.FirstOrDefault(r => r.Index == l.Index));
                    SelectRow(_pointGrid, _pointLoads.FirstOrDefault(r => r.Index == l.Index));
                    SelectRow(_distGrid, _distLoads.FirstOrDefault(r => r.Index == l.Index));
                    break;
            }
        }
        finally { _updating = false; }
    }

    private static void SelectRow(DataGrid grid, object? row)
    {
        grid.SelectedItem = row;
        if (row is not null) grid.ScrollIntoView(row, null);
    }

    private void ShowMessage(string text, bool error = false)
    {
        HintText.Text = text;
        HintText.Foreground = error ? new SolidColorBrush(Color.FromRgb(190, 0, 0)) : new SolidColorBrush(Color.FromRgb(0, 70, 160));
    }

    // ================= Клавиатура =================

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        var focused = FocusManager?.GetFocusedElement() as Visual;
        bool inText = focused is TextBox;
        var grid = focused as DataGrid ?? focused?.FindAncestorOfType<DataGrid>();
        bool ctrl = e.KeyModifiers.HasFlag(CommandModifier), shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);

        if (ctrl)
        {
            switch (e.Key)
            {
                case Key.N: OnNew(null, e); break;
                case Key.O: OnOpen(null, e); break;
                case Key.S when shift: OnSaveAs(null, e); break;
                case Key.S: OnSave(null, e); break;
                case Key.Z when shift && !inText: _doc.Redo(); break; // ⌘+Shift+Z на macOS
                case Key.Z when !inText: _doc.Undo(); break;
                case Key.Y when !inText: _doc.Redo(); break;
                case Key.F: Scheme.FitAll(); break;
                default: return;
            }
            e.Handled = true;
            return;
        }
        if (inText) return;

        if (e.Key == Key.Escape) { SetTool(Tool.Select); _doc.Select(null); e.Handled = true; return; }
        // На клавиатуре Mac клавиша «delete» — это Backspace.
        if (e.Key == Key.Delete || e.Key == Key.Back)
        {
            if (grid is not null && _deleteRows.TryGetValue(grid, out var del))
            {
                var rows = grid.SelectedItems.Cast<object>().ToList();
                if (rows.Count > 0) del(rows);
            }
            else _doc.DeleteSelected();
            e.Handled = true;
            return;
        }
        if (grid is not null || e.KeyModifiers != KeyModifiers.None) return;

        Tool? tool = e.Key switch
        {
            Key.V => Tool.Select, Key.B => Tool.Bar, Key.N => Tool.Node, Key.S => Tool.Support, Key.H => Tool.Hinge,
            Key.F => Tool.NodalLoad, Key.P => Tool.PointLoad, Key.Q => Tool.DistributedLoad, Key.D => Tool.Delete,
            _ => null,
        };
        ResultView? view = e.Key switch
        {
            Key.D0 or Key.NumPad0 => ResultView.None, Key.D1 or Key.NumPad1 => ResultView.N, Key.D2 or Key.NumPad2 => ResultView.Q,
            Key.D3 or Key.NumPad3 => ResultView.M, Key.D4 or Key.NumPad4 => ResultView.Deformed,
            Key.D5 or Key.NumPad5 => ResultView.Stress, _ => null,
        };
        if (tool is { } t) { SetTool(t); e.Handled = true; }
        else if (view is { } v) { SetView(v); e.Handled = true; }
    }

    // ================= Файл и меню =================

    private static readonly FilePickerFileType ProjectType = new("Проект Sopromat") { Patterns = new[] { "*.sopromat.json", "*.json" } };

    private async Task<bool> ConfirmDiscard()
    {
        if (!_doc.IsDirty) return true;
        var answer = await Dialogs.Ask(this, "Несохранённые изменения", "Сохранить изменения в проекте?", "Сохранить", "Не сохранять", "Отмена");
        return answer switch
        {
            0 => await SaveAsync(false),
            1 => true,
            _ => false,
        };
    }

    private async void OnNew(object? sender, RoutedEventArgs e)
    {
        if (!await ConfirmDiscard()) return;
        _doc.New();
        Scheme.FitAll();
    }

    private async void OnOpen(object? sender, RoutedEventArgs e)
    {
        if (!await ConfirmDiscard()) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Открыть проект", AllowMultiple = false, FileTypeFilter = new[] { ProjectType },
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) OpenFile(path);
    }

    private async void OnSave(object? sender, RoutedEventArgs e) => await SaveAsync(false);
    private async void OnSaveAs(object? sender, RoutedEventArgs e) => await SaveAsync(true);

    private async Task<bool> SaveAsync(bool askPath)
    {
        string? path = askPath ? null : _doc.FilePath;
        if (path is null)
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Сохранить проект", DefaultExtension = "sopromat.json", SuggestedFileName = "Проект.sopromat.json",
                FileTypeChoices = new[] { ProjectType },
            });
            path = file?.TryGetLocalPath();
            if (path is null) return false;
        }
        try
        {
            _doc.Save(path);
            ShowMessage($"Сохранено: {path}");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowMessage($"Не удалось сохранить: {ex.Message}", error: true);
            return false;
        }
    }

    private async Task ExportCsv()
    {
        if (_doc.Result is null) { ShowMessage("Нет результатов: расчёт не выполнен.", error: true); return; }
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Экспорт результатов", DefaultExtension = "csv", SuggestedFileName = "Результаты.csv",
            FileTypeChoices = new[] { new FilePickerFileType("CSV (Excel)") { Patterns = new[] { "*.csv" } } },
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        File.WriteAllText(path, ResultsCsv.Build(_doc.Model, _doc.Result), new UTF8Encoding(true));
        ShowMessage($"Результаты записаны: {path}");
    }

    private void BuildExamplesMenu()
    {
        var names = new Dictionary<string, string> { ["beam"] = "Неразрезная балка", ["frame"] = "Рама", ["truss"] = "Ферма" };
        foreach (var (key, create) in Examples.All)
        {
            var item = new MenuItem { Header = names.GetValueOrDefault(key, key) };
            item.Click += async (_, _) =>
            {
                if (!await ConfirmDiscard()) return;
                _doc.LoadModel(create());
                Scheme.FitAll();
            };
            ExamplesMenu.Items.Add(item);
        }
    }

    private void OnExit(object? sender, RoutedEventArgs e) => Close();
    private void OnUndo(object? sender, RoutedEventArgs e) => _doc.Undo();
    private void OnRedo(object? sender, RoutedEventArgs e) => _doc.Redo();
    private void OnDelete(object? sender, RoutedEventArgs e) => _doc.DeleteSelected();
    private void OnFit(object? sender, RoutedEventArgs e) => Scheme.FitAll();
    private void OnDiagramBigger(object? sender, RoutedEventArgs e) { Scheme.DiagramScale *= 1.4; Scheme.InvalidateVisual(); }
    private void OnDiagramSmaller(object? sender, RoutedEventArgs e) { Scheme.DiagramScale /= 1.4; Scheme.InvalidateVisual(); }

    private void OnViewOptions(object? sender, RoutedEventArgs e)
    {
        Scheme.ShowNodeIds = MenuNodeIds.IsChecked;
        Scheme.ShowBarIds = MenuBarIds.IsChecked;
        Scheme.ShowGrid = MenuGrid.IsChecked;
        Scheme.InvalidateVisual();
    }

    private async void OnHelpSigns(object? sender, RoutedEventArgs e) => await Dialogs.Info(this, "Правила знаков и единицы", """
        Глобальные оси: X вправо, Y вверх; момент и поворот положительны против часовой стрелки.
        Местные оси стержня: x — от начального узла к конечному, y — повёрнута на 90° против часовой.

        N > 0 — растяжение.
        Q > 0 — вращает отсечённую часть по часовой стрелке.
        M > 0 — растянуто волокно со стороны −y местных осей (у горизонтального стержня слева направо — нижнее).
        Эпюра M строится на растянутом волокне; N и Q откладываются положительными в сторону +y.

        Ввод: м, кН, кН·м, кН/м; сечения — см², см⁴; E — МПа.
        Результаты: кН, кН·м, перемещения — мм, углы — мрад.
        """);

    private async void OnHelpKeys(object? sender, RoutedEventArgs e) => await Dialogs.Info(this, "Клавиши", """
        V — выбор        B — стержень       N — узел         S — опора        H — шарнир
        F — сила в узле  P — сила на стержне  Q — распределённая нагрузка    D — удаление
        0 — схема   1 — N   2 — Q   3 — M   4 — деформированная схема   5 — σ/[σ]
        Esc — отмена / выбор      Del — удалить выделенное (или строки таблицы)
        Ctrl+Z / Ctrl+Y — отменить / повторить     Ctrl+F — показать всё
        Ctrl+N / Ctrl+O / Ctrl+S / Ctrl+Shift+S — новый / открыть / сохранить / сохранить как
        На macOS вместо Ctrl — ⌘ (Cmd), вместо Del — delete (Backspace).
        Колесо мыши — масштаб; средняя или правая кнопка — сдвиг; правый щелчок — закончить цепочку стержней.
        """);

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_forceClose || !_doc.IsDirty) return;
        e.Cancel = true;
        if (await ConfirmDiscard()) { _forceClose = true; Close(); }
    }
}
