using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Sopromat.App.Editor;
using Sopromat.App.Tables;
using Sopromat.Core.Model;
using static Sopromat.App.Editor.Units;

namespace Sopromat.App;

/// <summary>
/// Главное окно: объекты модели в дереве «Ход работы». Выбор в дереве выделяет объект на схеме (и наоборот),
/// двойной щелчок или Enter — окно параметров, Delete — удалить, правая кнопка — меню.
/// </summary>
public partial class MainWindow
{
    /// <summary>Пункт дерева: ключ, текст, иконка, состояние (значок слева от иконки), подсказка, дочерние пункты.</summary>
    private sealed record TreeSpec(string Key, string Header, IconLayer[] Icon, IReadOnlyList<TreeSpec>? Children = null,
        bool Bold = false, bool Expanded = false, Mark? Status = null, string? Tip = null);

    /// <summary>Что сейчас нарисовано в заголовке пункта — чтобы не пересоздавать его при каждом изменении модели.</summary>
    private readonly Dictionary<string, (string Header, IconLayer[] Icon, bool Bold, Mark? Status, string? Tip)> _treeHeaders = new();

    /// <summary>Сколько узлов и стержней показывать поштучно (больше — только в таблицах).</summary>
    private const int TreeLimit = 300;

    private const string GroupNodes = "grp:nodes", GroupBars = "grp:bars", GroupMaterials = "grp:materials", GroupCombos = "grp:combos",
        RootModel = "model", RootAnalysis = "analysis";

    /// <summary>Ближайшая папка шага, содержащая пункт (или сам пункт); null — пункт вне шагов (модель, статический расчёт).</summary>
    private static TreeViewItem? StepFolderOf(TreeViewItem item)
    {
        for (ILogical? x = item; x is not null; x = x.LogicalParent)
            if (x is TreeViewItem { Tag: string k } t && k.StartsWith(PanelKey.StepPrefix)) return t;
        return null;
    }

    /// <summary>Шаг, к которому относится пункт дерева.</summary>
    private static WorkStep? StepOfKey(string key) => key switch
    {
        _ when key.StartsWith(ObjectKey.Node) || key.StartsWith(ObjectKey.Bar) || key is GroupNodes or GroupBars => WorkStep.Geometry,
        _ when key.StartsWith(ObjectKey.Section) || key.StartsWith(ObjectKey.Material) || key is GroupMaterials => WorkStep.Sections,
        _ when key.StartsWith(ObjectKey.Support) => WorkStep.Supports,
        _ when key.StartsWith(ObjectKey.Load) || key is GroupCombos => WorkStep.Loads,
        _ => null,
    };

    private static bool Editable(string key) =>
        key.StartsWith(ObjectKey.Node) || key.StartsWith(ObjectKey.Bar) || key.StartsWith(ObjectKey.Support) || key.StartsWith(ObjectKey.Section) ||
        key.StartsWith(ObjectKey.Material) || key.StartsWith(ObjectKey.Load) || key.StartsWith(PanelKey.CasePrefix) || key.StartsWith(PanelKey.ComboPrefix);

    private string? SelectedTreeKey => (ModelTree.SelectedItem as TreeViewItem)?.Tag as string;

    /// <summary>Обработчики дерева: двойной щелчок, клавиши, контекстное меню.</summary>
    private void WireObjectTree()
    {
        ModelTree.DoubleTapped += (_, e) =>
        {
            if (SelectedTreeKey is { } k && Editable(k)) { _ = EditObject(k); e.Handled = true; }
        };
        ModelTree.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (SelectedTreeKey is not { } k || !Editable(k)) return;
            if (e.Key == Key.Enter) { _ = EditObject(k); e.Handled = true; }
            else if (e.Key is Key.Delete or Key.Back) { DeleteObject(k); e.Handled = true; }
        }, RoutingStrategies.Tunnel);

        var edit = new MenuItem { Header = "Изменить…" };
        edit.Click += (_, _) => { if (SelectedTreeKey is { } k) _ = EditObject(k); };
        var del = new MenuItem { Header = "Удалить" };
        del.Click += (_, _) => { if (SelectedTreeKey is { } k) DeleteObject(k); };
        var addCase = new MenuItem { Header = "Новое загружение" };
        addCase.Click += (_, _) => _doc.Edit(m => m.AddLoadCase($"Загружение {m.LoadCases.Count + 1}"));
        var addCombo = new MenuItem { Header = "Новое сочетание" };
        addCombo.Click += (_, _) => AddCombination();
        var menu = new ContextMenu { ItemsSource = new object[] { edit, del, new Separator(), addCase, addCombo } };
        menu.Opening += (_, _) =>
        {
            bool can = SelectedTreeKey is { } k && Editable(k);
            edit.IsEnabled = del.IsEnabled = can;
        };
        ModelTree.ContextMenu = menu;
    }

    /// <summary>Выбор объекта в дереве: шаг, выделение на схеме, активное загружение. false — ключ не объект.</summary>
    private bool OnObjectSelected(string key)
    {
        static int Id(string k, string prefix) => int.TryParse(k[prefix.Length..], out int id) ? id : -1;
        if (StepOfKey(key) is not { } step) return false;
        if (_doc.Selected is { } cur && (ObjectKey.Of(cur) == key || cur is Selection.NodeSel cn && key == ObjectKey.Support + cn.Id))
            return true;   // пункт выделен вслед за схемой — ничего не переключаем
        if (key.StartsWith(ObjectKey.Load))
        {
            var parts = key[ObjectKey.Load.Length..].Split('/');
            if (parts.Length == 2 && int.TryParse(parts[0], out int c) && int.TryParse(parts[1], out int i))
            {
                _doc.SetActive(c);
                if (_step != step) ShowStep(step);
                _doc.Select(new Selection.LoadSel(c, i));
            }
            return true;
        }
        if (_step != step) ShowStep(step);
        if (key.StartsWith(ObjectKey.Node)) _doc.Select(new Selection.NodeSel(Id(key, ObjectKey.Node)));
        else if (key.StartsWith(ObjectKey.Support)) _doc.Select(new Selection.NodeSel(Id(key, ObjectKey.Support)));
        else if (key.StartsWith(ObjectKey.Bar)) _doc.Select(new Selection.BarSel(Id(key, ObjectKey.Bar)));
        else if (key.StartsWith(ObjectKey.Section))
        {
            int id = Id(key, ObjectKey.Section);   // сечение — выделить его стержни
            _doc.SelectGroup(Array.Empty<int>(), _doc.Model.Bars.Where(b => b.SectionId == id).Select(b => b.Id));
        }
        else if (key.StartsWith(ObjectKey.Material))
        {
            int id = Id(key, ObjectKey.Material);
            _doc.SelectGroup(Array.Empty<int>(), _doc.Model.Bars.Where(b => b.MaterialId == id).Select(b => b.Id));
        }
        return true;
    }

    /// <summary>Выделение на схеме → пункт дерева (если его ветка раскрыта).</summary>
    private void SyncSelectionToTree()
    {
        if (_updating || _doc.Selected is not { } sel) return;
        string key = ObjectKey.Of(sel);
        if (sel is Selection.NodeSel n && _step == WorkStep.Supports && _treeItems.ContainsKey(ObjectKey.Support + n.Id)) key = ObjectKey.Support + n.Id;
        if (!_treeItems.TryGetValue(key, out var item) || item.Parent is TreeViewItem { IsExpanded: false }) return;
        _updating = true;
        try { ModelTree.SelectedItem = item; item.BringIntoView(); }
        finally { _updating = false; }
    }

    private string SupportText(Support s)
    {
        string kind = SupportNames.KindName(s).ToLowerInvariant();
        if (s.Angle != 0) kind += $", {s.Angle:0.#}°";
        if (s.SpringX > 0 || s.SpringY > 0 || s.SpringRz > 0) kind += ", пружины";
        return kind;
    }

    private string LoadText(Load l) => l switch
    {
        NodalLoad n => $"Узел {n.NodeId}: " + Parts(("Fx", n.Fx, F), ("Fy", n.Fy, F), ("M", n.Mz, Mo)),
        BarPointLoad p => $"Стержень {p.BarId}, a = {Short(L.From(p.Position))} {L.Label}: " + Parts(("Fx", p.Fx, F), ("Fy", p.Fy, F), ("M", p.Mz, Mo)),
        BarDistributedLoad d => $"Стержень {d.BarId}: q = {Short(Q.From(d.Q1))}" + (Math.Abs(d.Q2 - d.Q1) > 1e-9 ? $"…{Short(Q.From(d.Q2))}" : "") + $" {Q.Label}",
        BarTemperatureLoad t => $"Стержень {t.BarId}: t {t.DeltaT:+0.#;−0.#;0}°" + (t.Gradient != 0 ? $", Δ {t.Gradient:+0.#;−0.#}°" : ""),
        SupportDisplacement s => $"Опора {s.NodeId}: смещение" + (s.Dx != 0 ? $" Δx {s.Dx / mm:0.##}" : "") + (s.Dy != 0 ? $" Δy {s.Dy / mm:0.##}" : "") + " мм" + (s.Rz != 0 ? $", φ {s.Rz * 1e3:0.##} мрад" : ""),
        _ => "нагрузка",
    };

    private static string Parts(params (string name, double v, Sopromat.Project.Unit u)[] parts)
    {
        var used = parts.Where(p => Math.Abs(p.v) > 1e-12).Select(p => $"{p.name} {Short(p.u.From(p.v))} {p.u.Label}").ToList();
        return used.Count == 0 ? "0" : string.Join(", ", used);
    }

    private static IconLayer[] SupportIcon(Support s) => (s.FixX, s.FixY, s.FixRz) switch
    {
        (true, true, true) => Icons.SupportFixed,
        (true, true, false) => Icons.SupportPinned,
        (_, _, true) => Icons.SupportSlider,
        _ => Icons.SupportRoller,
    };

    private static IconLayer[] LoadIcon(Load l) => l switch
    {
        NodalLoad => Icons.NodalLoad,
        BarPointLoad => Icons.PointLoad,
        BarDistributedLoad => Icons.DistributedLoad,
        BarTemperatureLoad => Icons.Temperature,
        SupportDisplacement => Icons.Settlement,
        _ => Icons.Loads,
    };

    /// <summary>
    /// Дерево модели в духе Ansys Mechanical: Модель → Геометрия, Сечения, Материалы, Статический расчёт
    /// (Опоры, Загружения, Сочетания, Решение → результаты и проверка). Пункты переиспользуются — раскрытые ветки остаются раскрытыми.
    /// </summary>
    private void SyncObjectTree(Dictionary<WorkStep, StepStatus> status)
    {
        var m = _doc.Model;
        var ix = _doc.Index;
        TreeSpec Folder(WorkStep step, string title, IconLayer[] icon, IReadOnlyList<TreeSpec>? children, bool expanded = false) =>
            new(PanelKey.StepPrefix + step, title, icon, children, Bold: step == _step, Expanded: expanded,
                Status: status[step].Mark, Tip: status[step].Text);

        var nodes = m.Nodes.Count <= TreeLimit
            ? m.Nodes.Select(n => new TreeSpec(ObjectKey.Node + n.Id, $"Узел {n.Id}  ({Short(L.From(n.X))}; {Short(L.From(n.Y))})", Icons.Node)).ToList()
            : new List<TreeSpec>();
        var bars = m.Bars.Count <= TreeLimit
            ? m.Bars.Select(b => new TreeSpec(ObjectKey.Bar + b.Id, $"Стержень {b.Id}  ({b.StartNodeId}–{b.EndNodeId})", Icons.Bar,
                Tip: (ix.Sections.GetValueOrDefault(b.SectionId)?.Name ?? "?") + (b.StartHinge || b.EndHinge ? (b.IsTruss ? ", ферменный" : ", шарнир") : ""))).ToList()
            : new List<TreeSpec>();
        string more = " — в таблице";
        var geometry = Folder(WorkStep.Geometry, "Геометрия", Icons.TreeFolder, new[]
        {
            new TreeSpec(GroupNodes, $"Узлы ({m.Nodes.Count})" + (m.Nodes.Count > TreeLimit ? more : ""), Icons.Node, nodes),
            new TreeSpec(GroupBars, $"Стержни ({m.Bars.Count})" + (m.Bars.Count > TreeLimit ? more : ""), Icons.Bar, bars),
        }, expanded: true);

        var sections = Folder(WorkStep.Sections, $"Сечения ({m.Sections.Count})", Icons.Rectangle,
            m.Sections.Select(s => new TreeSpec(ObjectKey.Section + s.Id, s.Name, Icons.Rectangle,
                Status: s.W <= 0 && m.Bars.Any(b => b.SectionId == s.Id) ? Mark.Warning : null,
                Tip: $"Стержней: {m.Bars.Count(b => b.SectionId == s.Id)}" + (s.W <= 0 ? "; нет W — прочность не проверить" : ""))).ToList());

        var materials = new TreeSpec(GroupMaterials, $"Материалы ({m.Materials.Count})", Icons.Material,
            m.Materials.Select(x => new TreeSpec(ObjectKey.Material + x.Id, x.Name, Icons.Material,
                Status: x.YieldStrength <= 0 && m.Bars.Any(b => b.MaterialId == x.Id) ? Mark.Warning : null,
                Tip: x.YieldStrength <= 0 ? "Нет σт — прочность не проверить" : null)).ToList());

        var supports = Folder(WorkStep.Supports, $"Опоры ({m.Supports.Count})", Icons.SupportPinned,
            m.Supports.OrderBy(s => s.NodeId).Select(s => new TreeSpec(ObjectKey.Support + s.NodeId,
                $"{SupportNames.KindName(s)} — узел {s.NodeId}", SupportIcon(s), Tip: SupportText(s))).ToList());

        string active = _doc.ActiveKey > 0 ? $"{PanelKey.CasePrefix}{_doc.ActiveKey}" : $"{PanelKey.ComboPrefix}{-_doc.ActiveKey}";
        var cases = Folder(WorkStep.Loads, $"Загружения ({m.LoadCases.Count})", Icons.TreeCase,
            m.LoadCases.Select(c => new TreeSpec($"{PanelKey.CasePrefix}{c.Id}",
                c.Name + (c.SelfWeight ? "  + собств. вес" : ""), Icons.TreeCase,
                c.Loads.Select((l, i) => new TreeSpec($"{ObjectKey.Load}{c.Id}/{i}", LoadText(l), LoadIcon(l))).ToList(),
                Bold: active == $"{PanelKey.CasePrefix}{c.Id}", Expanded: true,
                Tip: active == $"{PanelKey.CasePrefix}{c.Id}" ? "Активное загружение: новые нагрузки ставятся в него" : "Щелчок — сделать активным")).ToList(),
            expanded: true);
        var combos = new TreeSpec(GroupCombos, $"Сочетания ({m.Combinations.Count})", Icons.TreeCombo,
            m.Combinations.Select(c => new TreeSpec($"{PanelKey.ComboPrefix}{c.Id}", c.Name, Icons.TreeCombo,
                Bold: active == $"{PanelKey.ComboPrefix}{c.Id}")).ToList());

        var check = Folder(WorkStep.Check, "Проверка", Icons.TreeCheck, new[]
        {
            new TreeSpec(PanelKey.Strength, "Прочность", Icons.Strength),
            new TreeSpec(PanelKey.Stability, "Устойчивость", Icons.Buckling),
        }, expanded: true);
        var solution = Folder(WorkStep.Results, "Решение", Icons.TreeSolution, new[]
        {
            new TreeSpec(PanelKey.Forces, "Усилия N, Q, M", Icons.DiagramM),
            new TreeSpec(PanelKey.Reactions, "Реакции", Icons.Reactions),
            new TreeSpec(PanelKey.Displacements, "Перемещения", Icons.Deformed),
            check,
        }, expanded: true);

        var analysis = new TreeSpec(RootAnalysis, "Статический расчёт", Icons.TreeAnalysis, new[] { supports, cases, combos, solution }, Expanded: true,
            Status: status[WorkStep.Results].Mark, Tip: status[WorkStep.Results].Text);
        var model = new TreeSpec(RootModel, "Модель — " + _doc.Title, Icons.TreeModel, new[] { geometry, sections, materials, analysis }, Expanded: true);
        Sync(ModelTree.Items, new[] { model });
    }

    private TreeViewItem StepItem(WorkStep step) => _treeItems[PanelKey.StepPrefix + step];

    private void Sync(ItemCollection items, IReadOnlyList<TreeSpec> specs)
    {
        var current = items.OfType<TreeViewItem>().ToList();
        if (!current.Select(i => (string)i.Tag!).SequenceEqual(specs.Select(s => s.Key)))
        {
            var keep = specs.Select(s => s.Key).ToHashSet();
            foreach (var old in current.Where(i => !keep.Contains((string)i.Tag!))) Forget(old);
            items.Clear();
            foreach (var spec in specs)
            {
                if (!_treeItems.TryGetValue(spec.Key, out var item))
                    _treeItems[spec.Key] = item = new TreeViewItem { Tag = spec.Key, IsExpanded = spec.Expanded };
                items.Add(item);
            }
        }
        foreach (var spec in specs)
        {
            var item = _treeItems[spec.Key];
            var look = (spec.Header, spec.Icon, spec.Bold, spec.Status, spec.Tip);
            if (!_treeHeaders.TryGetValue(spec.Key, out var was) || was != look)
            {
                _treeHeaders[spec.Key] = look;
                item.Header = TreeHeader(spec);
                ToolTip.SetTip(item, spec.Tip);
            }
            if (spec.Children is not null) Sync(item.Items, spec.Children);
        }
    }

    /// <summary>Заголовок пункта: значок состояния, иконка 16 px, текст в одну строку.</summary>
    private static Control TreeHeader(TreeSpec spec)
    {
        var (glyph, brush) = spec.Status switch
        {
            Mark.Done => ("✓", Palette.Ok),
            Mark.Warning => ("!", (IBrush)new SolidColorBrush(Palette.StressHigh)),
            Mark.Error => ("✗", Palette.Error),
            Mark.Busy => ("⚡", Palette.Info),
            Mark.Todo => ("?", Palette.TextDim),
            _ => ("", Palette.TextDim),
        };
        return new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 4,
            Children =
            {
                new TextBlock { Text = glyph, Foreground = brush, FontWeight = FontWeight.Bold, Width = 10, TextAlignment = TextAlignment.Center,
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center },
                Icons.Make(spec.Icon, 16),
                new TextBlock { Text = spec.Header, FontWeight = spec.Bold ? FontWeight.SemiBold : FontWeight.Normal,
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center },
            },
        };
    }

    /// <summary>Текст заголовка пункта (для тестов и поиска).</summary>
    internal string TreeText(string key) => _treeHeaders.TryGetValue(key, out var h) ? h.Header : "";

    /// <summary>Убрать пункт и его потомков из словарей.</summary>
    private void Forget(TreeViewItem item)
    {
        if (item.Tag is string k) { _treeItems.Remove(k); _treeHeaders.Remove(k); }
        foreach (var child in item.Items.OfType<TreeViewItem>()) Forget(child);
    }
}
