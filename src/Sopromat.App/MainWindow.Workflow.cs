using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Sopromat.App.Editor;
using Sopromat.Core.Design;
using Sopromat.Core.Model;
using static Sopromat.App.Editor.Units;

namespace Sopromat.App;

/// <summary>Шаг работы: вкладка ленты, набор таблиц внизу и вид схемы.</summary>
public enum WorkStep
{
    Geometry,
    Sections,
    Supports,
    Loads,
    Results,
    Check,
}

/// <summary>
/// Главное окно: работа по шагам. Каждый шаг — вкладка ленты, свои таблицы внизу (явными вкладками)
/// и свой вид схемы. Слева — «Ход работы»: шаги со статусом и подсказкой, что сделать дальше.
/// </summary>
public partial class MainWindow
{
    /// <summary>Ключи таблиц нижней панели и пунктов «Хода работы».</summary>
    internal static class PanelKey
    {
        public const string Nodes = "nodes";
        public const string Bars = "bars";
        public const string Supports = "supports";
        public const string Sections = "sections";
        public const string Materials = "materials";
        public const string Cases = "cases";
        public const string Loads = "loads";
        public const string Combos = "combos";
        public const string Reactions = "reactions";
        public const string Displacements = "displacements";
        public const string Forces = "forces";
        public const string Strength = "strength";
        public const string Stability = "stability";
        public const string StepPrefix = "step:";
        public const string CasePrefix = "case:";
        public const string ComboPrefix = "combo:";
    }

    private sealed record StepInfo(WorkStep Step, string Title, string[] Tables, ResultView View, Tool[] Tools);

    private static readonly StepInfo[] Steps =
    {
        new(WorkStep.Geometry, "Геометрия", new[] { PanelKey.Nodes, PanelKey.Bars }, ResultView.None,
            new[] { Tool.Select, Tool.Bar, Tool.Node, Tool.Hinge, Tool.Delete }),
        new(WorkStep.Sections, "Сечения и материалы", new[] { PanelKey.Sections, PanelKey.Materials }, ResultView.Sections,
            new[] { Tool.Select, Tool.Delete }),
        new(WorkStep.Supports, "Опоры", new[] { PanelKey.Supports }, ResultView.None,
            new[] { Tool.Select, Tool.Support, Tool.Delete }),
        new(WorkStep.Loads, "Нагрузки", new[] { PanelKey.Loads, PanelKey.Cases, PanelKey.Combos }, ResultView.None,
            new[] { Tool.Select, Tool.NodalLoad, Tool.PointLoad, Tool.DistributedLoad, Tool.Temperature, Tool.Settlement, Tool.Delete }),
        new(WorkStep.Results, "Результаты", new[] { PanelKey.Forces, PanelKey.Reactions, PanelKey.Displacements }, ResultView.M,
            new[] { Tool.Select }),
        new(WorkStep.Check, "Проверка", new[] { PanelKey.Strength, PanelKey.Stability }, ResultView.Stress,
            new[] { Tool.Select }),
    };

    private static readonly Dictionary<string, string> TableTitles = new()
    {
        [PanelKey.Nodes] = "Узлы", [PanelKey.Bars] = "Стержни", [PanelKey.Sections] = "Сечения",
        [PanelKey.Materials] = "Материалы", [PanelKey.Supports] = "Опоры", [PanelKey.Loads] = "Нагрузки загружения",
        [PanelKey.Cases] = "Загружения", [PanelKey.Combos] = "Сочетания", [PanelKey.Forces] = "Усилия",
        [PanelKey.Reactions] = "Реакции", [PanelKey.Displacements] = "Перемещения",
        [PanelKey.Strength] = "Прочность", [PanelKey.Stability] = "Устойчивость",
    };

    private WorkStep _step = WorkStep.Geometry;
    private readonly Dictionary<WorkStep, ResultView> _stepView = Steps.ToDictionary(s => s.Step, s => s.View);
    private readonly Dictionary<string, TabItem> _tableTabs = new();
    private readonly Dictionary<string, TreeViewItem> _treeItems = new();
    private TreeViewItem _loadsStepItem = null!;

    internal WorkStep CurrentStep => _step;
    internal string CurrentPanel => (TableTabs.SelectedItem as TabItem)?.Tag as string ?? "";

    private static StepInfo Info(WorkStep step) => Steps.First(s => s.Step == step);
    private static WorkStep? StepOfTable(string key) => Steps.FirstOrDefault(s => s.Tables.Contains(key))?.Step;

    /// <summary>Инструмент относится к шагу: «Стержень» — геометрия, «Опора» — опоры и т. д.</summary>
    private static WorkStep? StepOfTool(Tool tool) => tool switch
    {
        Tool.Bar or Tool.Node or Tool.Hinge => WorkStep.Geometry,
        Tool.Support => WorkStep.Supports,
        Tool.NodalLoad or Tool.PointLoad or Tool.DistributedLoad or Tool.Temperature or Tool.Settlement => WorkStep.Loads,
        _ => null,
    };

    private static WorkStep? StepOfView(ResultView view) => view switch
    {
        ResultView.N or ResultView.Q or ResultView.M or ResultView.Deformed => WorkStep.Results,
        ResultView.Stress or ResultView.Buckling => WorkStep.Check,
        ResultView.Sections => WorkStep.Sections,
        _ => null,
    };

    /// <summary>Перейти к шагу: вкладка ленты, вид схемы, таблицы, допустимые инструменты.</summary>
    internal void ShowStep(WorkStep step, string? table = null)
    {
        // Вернёмся к шагу — вернётся и его вид (если вид относится к этому шагу).
        if (_step != step && (Scheme.View == ResultView.None || StepOfView(Scheme.View) == _step)) _stepView[_step] = Scheme.View;
        _step = step;
        var info = Info(step);

        bool was = _updating;
        _updating = true;
        try
        {
            var tab = Ribbon.Items.OfType<TabItem>().FirstOrDefault(t => (t.Tag as WorkStep?) == step);
            if (tab is not null) Ribbon.SelectedItem = tab;
            // В «Ходе работы» подсвечен текущий шаг (или его пункт — загружение, таблица).
            var stepItem = _treeItems[PanelKey.StepPrefix + step];
            if (ModelTree.SelectedItem is not TreeViewItem sel || (sel != stepItem && !stepItem.Items.Contains(sel)))
                ModelTree.SelectedItem = stepItem;
        }
        finally { _updating = was; }

        if (!info.Tools.Contains(_settings.Tool)) SetTool(Tool.Select, switchStep: false);
        SetView(_stepView[step], switchStep: false);
        CaseRow.IsVisible = step is WorkStep.Loads or WorkStep.Results or WorkStep.Check;
        Scheme.LoadsInContext = step is WorkStep.Loads or WorkStep.Results;
        Scheme.ResultsInContext = step is WorkStep.Results or WorkStep.Check;
        BuildParams();   // шаг сетки — только на шагах, где щелчки привязываются к сетке

        // Таблицы шага — явными вкладками внизу.
        foreach (var t in _tableTabs.Values) t.Content = null;   // отсоединить таблицы от прежних вкладок
        _tableTabs.Clear();
        var items = info.Tables.Select(key =>
        {
            var t = new TabItem { Tag = key, Content = _panels[key].content };
            ToolTip.SetTip(t, Format(_panels[key].title));
            _tableTabs[key] = t;
            return t;
        }).ToList();
        TableTabs.ItemsSource = items;
        TableTabs.SelectedItem = table is not null && _tableTabs.TryGetValue(table, out var selected) ? selected : items.FirstOrDefault();
        UpdateTableHeaders();
        UpdateWorkflow();
    }

    /// <summary>Открыть таблицу (шаг, которому она принадлежит, становится текущим).</summary>
    internal void ShowPanel(string key)
    {
        if (StepOfTable(key) is { } step) ShowStep(step, key);
    }

    internal void ShowNodesTable() => ShowPanel(PanelKey.Nodes);

    /// <summary>Подписи вкладок таблиц: единицы и, для результатов, текущее загружение.</summary>
    private void UpdateTableHeaders()
    {
        var r = _doc.ActiveResult;
        foreach (var (key, tab) in _tableTabs)
        {
            string title = TableTitles[key];
            if (key is PanelKey.Forces or PanelKey.Reactions or PanelKey.Displacements && r is not null) title += $" — «{r.Name}»";
            if (key == PanelKey.Loads && _doc.ActiveLoadCase is { } lc) title = $"Нагрузки — «{lc.Name}»";
            tab.Header = title;
        }
    }

    // ================= Ход работы (слева) =================

    private void BuildTree()
    {
        TreeViewItem Item(string key, bool expanded = false)
        {
            var t = new TreeViewItem { Tag = key, IsExpanded = expanded };
            _treeItems[key] = t;
            return t;
        }

        foreach (var s in Steps)
        {
            var step = Item(PanelKey.StepPrefix + s.Step, expanded: s.Step is WorkStep.Loads or WorkStep.Results or WorkStep.Check);
            if (s.Step == WorkStep.Loads) _loadsStepItem = step;
            if (s.Step == WorkStep.Results)
                foreach (var key in s.Tables) step.Items.Add(Item(key));
            if (s.Step == WorkStep.Check)
                foreach (var key in s.Tables) step.Items.Add(Item(key));
            ModelTree.Items.Add(step);
        }
        ModelTree.SelectionChanged += (_, _) =>
        {
            if (_updating || ModelTree.SelectedItem is not TreeViewItem { Tag: string key }) return;
            OnTreeSelected(key);
        };
    }

    private void OnTreeSelected(string key)
    {
        if (key.StartsWith(PanelKey.StepPrefix) && Enum.TryParse<WorkStep>(key[PanelKey.StepPrefix.Length..], out var step))
            ShowStep(step);
        else if (key.StartsWith(PanelKey.CasePrefix) && int.TryParse(key[PanelKey.CasePrefix.Length..], out int caseId))
        {
            _doc.SetActive(caseId);
            if (_step is not (WorkStep.Results or WorkStep.Check)) ShowStep(WorkStep.Loads, PanelKey.Loads);
        }
        else if (key.StartsWith(PanelKey.ComboPrefix) && int.TryParse(key[PanelKey.ComboPrefix.Length..], out int comboId))
        {
            _doc.SetActive(-comboId);
            if (_step is not (WorkStep.Results or WorkStep.Check)) ShowStep(WorkStep.Results);
        }
        else
        {
            ShowPanel(key);
            if (key == PanelKey.Displacements) SetView(ResultView.Deformed);
            if (key == PanelKey.Stability) SetView(ResultView.Buckling);
            if (key == PanelKey.Strength) SetView(ResultView.Stress);
            if (key == PanelKey.Forces && Scheme.View is not (ResultView.N or ResultView.Q or ResultView.M)) SetView(ResultView.M);
        }
    }

    private enum Mark { Done, Warning, Error, Todo, Busy }

    private sealed record StepStatus(Mark Mark, string Text);

    /// <summary>Статусы шагов и подсказка «что дальше».</summary>
    private Dictionary<WorkStep, StepStatus> EvaluateSteps()
    {
        var m = _doc.Model;
        var st = new Dictionary<WorkStep, StepStatus>();
        bool mechanism = _doc.IsMechanism;

        st[WorkStep.Geometry] = m.Bars.Count == 0
            ? new(Mark.Todo, "Начертите стержни")
            : new(Mark.Done, $"{m.Nodes.Count} узл., {m.Bars.Count} стерж.");

        var noW = m.Sections.Where(s => s.W <= 0 && m.Bars.Any(b => b.SectionId == s.Id)).ToList();
        var noYield = m.Materials.Where(x => x.YieldStrength <= 0 && m.Bars.Any(b => b.MaterialId == x.Id)).ToList();
        st[WorkStep.Sections] = m.Bars.Count == 0 ? new(Mark.Todo, "После геометрии")
            : noW.Count > 0 ? new(Mark.Warning, $"Нет W у сечения «{noW[0].Name}» — прочность не проверить")
            : noYield.Count > 0 ? new(Mark.Warning, $"Нет σт у материала «{noYield[0].Name}»")
            : new(Mark.Done, $"{m.Sections.Count} сеч., {m.Materials.Count} мат.");

        st[WorkStep.Supports] = m.Supports.Count == 0 ? new(Mark.Todo, "Поставьте опоры")
            : mechanism ? new(Mark.Error, "Система изменяема — добавьте связи")
            : new(Mark.Done, $"{m.Supports.Count} оп.");

        int loads = m.LoadCases.Sum(c => c.Loads.Count) + m.LoadCases.Count(c => c.SelfWeight);
        st[WorkStep.Loads] = loads == 0 ? new(Mark.Todo, "Приложите нагрузки")
            : new(Mark.Done, $"{m.LoadCases.Count} загруж., {m.Combinations.Count} сочет.");

        st[WorkStep.Results] = _doc.IsCalculating ? new(Mark.Busy, "Идёт расчёт…")
            : _doc.Result is not null ? new(Mark.Done, "Расчёт выполнен")
            : m.Bars.Count == 0 || m.Supports.Count == 0 || loads == 0 ? new(Mark.Todo, "Появятся после шагов 1–4")
            : new(Mark.Error, _doc.Error ?? "Расчёт не выполнен");

        if (_doc.Result is null) st[WorkStep.Check] = new(Mark.Todo, "После расчёта");
        else
        {
            int badS = _doc.Strength.Count(s => s.Status == StrengthStatus.Exceeded);
            int badB = _doc.Buckling.Count(b => b.Status == BucklingStatus.Insufficient);
            double required = m.Design.StabilitySafetyFactor;
            bool frameBad = _doc.Stability.Any(s => s.CriticalFactor < required);
            bool noData = _doc.Strength.Any(s => s.Status == StrengthStatus.NoData);
            st[WorkStep.Check] = badS > 0 ? new(Mark.Error, $"Прочность: не проходят {badS} стерж.")
                : badB > 0 || frameBad ? new(Mark.Error, "Устойчивость не обеспечена")
                : _doc.IsStabilityCalculating ? new(Mark.Busy, "Прочность OK, устойчивость — расчёт…")
                : noData ? new(Mark.Warning, "Не все стержни проверены (нет W или σт)")
                : new(Mark.Done, "Прочность и устойчивость обеспечены");
        }
        return st;
    }

    private void UpdateWorkflow()
    {
        var status = EvaluateSteps();
        int n = 1;
        foreach (var s in Steps)
        {
            var item = _treeItems[PanelKey.StepPrefix + s.Step];
            var (mark, text) = (status[s.Step].Mark, status[s.Step].Text);
            var (glyph, brush) = mark switch
            {
                Mark.Done => ("✓", Palette.Ok),
                Mark.Warning => ("!", (IBrush)new SolidColorBrush(Palette.StressHigh)),
                Mark.Error => ("✗", Palette.Error),
                Mark.Busy => ("…", Palette.Info),
                _ => ("○", Palette.TextDim),
            };
            item.Header = new StackPanel
            {
                Margin = new Thickness(0, 2),
                Children =
                {
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal, Spacing = 6,
                        Children =
                        {
                            new TextBlock { Text = glyph, Foreground = brush, FontWeight = FontWeight.Bold, Width = 12 },
                            new TextBlock
                            {
                                Text = $"{n}. {s.Title}",
                                FontWeight = s.Step == _step ? FontWeight.Bold : FontWeight.SemiBold,
                            },
                        },
                    },
                    new TextBlock
                    {
                        Text = text, Foreground = mark is Mark.Error ? Palette.Error : Palette.TextDim, FontSize = 11,
                        Margin = new Thickness(18, 0, 0, 0), TextWrapping = TextWrapping.Wrap, MaxWidth = 210,
                    },
                },
            };
            n++;
        }

        // Загружения и сочетания — внутри шага «Нагрузки».
        var m = _doc.Model;
        SyncChildren(_loadsStepItem, m.LoadCases.Select(c => ($"{PanelKey.CasePrefix}{c.Id}", $"{c.Name}  ({c.Loads.Count}{(c.SelfWeight ? " + СВ" : "")})"))
            .Concat(m.Combinations.Select(c => ($"{PanelKey.ComboPrefix}{c.Id}", $"Σ {c.Name}"))).ToList());
        string activeKey = _doc.ActiveKey > 0 ? $"{PanelKey.CasePrefix}{_doc.ActiveKey}" : $"{PanelKey.ComboPrefix}{-_doc.ActiveKey}";
        foreach (var (key, item) in _treeItems)
            if (key.StartsWith(PanelKey.CasePrefix) || key.StartsWith(PanelKey.ComboPrefix))
                item.FontWeight = key == activeKey ? FontWeight.Bold : FontWeight.Normal;
        foreach (var key in new[] { PanelKey.Forces, PanelKey.Reactions, PanelKey.Displacements, PanelKey.Strength, PanelKey.Stability })
            _treeItems[key].Header = TableTitles[key];

        ShowHint(NextStepHint(status));
        UpdateTableHeaders();
    }

    private sealed record Hint(string Text, WorkStep? Go, bool Error = false);

    /// <summary>Подсказка «что дальше»: первый незавершённый шаг или проблема, и куда перейти.</summary>
    private Hint? NextStepHint(Dictionary<WorkStep, StepStatus> st)
    {
        if (st[WorkStep.Geometry].Mark == Mark.Todo)
            return new("Начните с геометрии: вкладка «Геометрия» → «Стержень» (клавиша B), затем щелчками задайте точки на сетке. " +
                       "Точные координаты можно ввести в строке параметров над схемой.\nВал машины — отдельный модуль: «Файл» → «Расчёт вала».", WorkStep.Geometry);
        if (st[WorkStep.Supports].Mark == Mark.Todo)
            return new("Дальше — опоры: выберите тип опоры и щёлкните по узлу.", WorkStep.Supports);
        if (st[WorkStep.Supports].Mark == Mark.Error)
            return new("Система изменяема: не хватает связей (узел обведён на схеме). Добавьте опору или уберите лишний шарнир.",
                WorkStep.Supports, Error: true);
        if (st[WorkStep.Loads].Mark == Mark.Todo)
            return new("Дальше — нагрузки: выберите «В узле», «На стержне» или «Распределённая» и щёлкните по схеме.", WorkStep.Loads);
        if (st[WorkStep.Results].Mark == Mark.Error)
            return new("Расчёт не выполнен: " + st[WorkStep.Results].Text, null, Error: true);
        if (st[WorkStep.Check].Mark == Mark.Error)
            return new($"{st[WorkStep.Check].Text.TrimEnd('.')}. Увеличьте сечение или подберите его кнопкой «Подобрать».",
                WorkStep.Check, Error: true);
        return null;
    }

    private void ShowHint(Hint? hint)
    {
        // Пустая схема — крупная подсказка в центре холста; остальное — полоса над схемой.
        bool empty = _doc.Model.Nodes.Count == 0;
        Scheme.Banner = empty ? hint?.Text : null;
        var shown = empty ? null : hint;
        HintBar.IsVisible = shown is not null;
        if (shown is null) return;
        HintBarText.Text = shown.Text;
        HintBar.Classes.Set("error", shown.Error);
        HintGo.IsVisible = shown.Go is { } go && go != _step;
        if (shown.Go is { } target) { HintGo.Content = $"Перейти: {Info(target).Title} →"; _hintTarget = target; }
    }

    private WorkStep _hintTarget;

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
}
