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
    private string _panelKey = PanelKey.Nodes;
    private static readonly HashSet<string> ResultPanels = new() { PanelKey.Reactions, PanelKey.Displacements, PanelKey.Forces, PanelKey.Strength };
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
        BuildPanels();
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
        ShowPanel(PanelKey.Nodes);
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
    internal void ShowNodesTable() => ShowPanel(PanelKey.Nodes);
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

            if (_doc.IsCalculating)
            {
                CalcText.Text = $"Расчёт… (узлов {m.Nodes.Count}, стержней {m.Bars.Count})";
                CalcText.Foreground = Palette.Info;
                ToolTip.SetTip(CalcText, "Большая модель считается в фоне; можно продолжать работу.");
            }
            else if (_doc.Error is { } err)
            {
                CalcText.Text = "⚠ " + err;
                CalcText.Foreground = Palette.Error;
                ToolTip.SetTip(CalcText, err);
            }
            else
            {
                CalcText.Text = $"Расчёт выполнен: узлов {m.Nodes.Count}, стержней {m.Bars.Count}, загружений {m.LoadCases.Count}, сочетаний {m.Combinations.Count}";
                CalcText.Foreground = Palette.Ok;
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

    private void ShowMessage(string text, bool error = false)
    {
        HintText.Text = text;
        HintText.Foreground = error ? Palette.Error : Palette.Info;
    }
}
