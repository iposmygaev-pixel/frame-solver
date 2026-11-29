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
    private sealed record TreeSpec(string Key, string Header, IReadOnlyList<TreeSpec>? Children = null, bool Bold = false, bool Expanded = false);

    /// <summary>Сколько узлов и стержней показывать поштучно (больше — только в таблицах).</summary>
    private const int TreeLimit = 300;

    private const string GroupNodes = "grp:nodes", GroupBars = "grp:bars", GroupSections = "grp:sections", GroupMaterials = "grp:materials";

    private static bool IsUnder(TreeViewItem item, TreeViewItem ancestor)
    {
        for (ILogical? x = item; x is not null; x = x.LogicalParent)
            if (ReferenceEquals(x, ancestor)) return true;
        return false;
    }

    /// <summary>Шаг, к которому относится пункт дерева.</summary>
    private static WorkStep? StepOfKey(string key) => key switch
    {
        _ when key.StartsWith(ObjectKey.Node) || key.StartsWith(ObjectKey.Bar) || key is GroupNodes or GroupBars => WorkStep.Geometry,
        _ when key.StartsWith(ObjectKey.Section) || key.StartsWith(ObjectKey.Material) || key is GroupSections or GroupMaterials => WorkStep.Sections,
        _ when key.StartsWith(ObjectKey.Support) => WorkStep.Supports,
        _ when key.StartsWith(ObjectKey.Load) => WorkStep.Loads,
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
        string kind = SupportRow.KindName(s).ToLowerInvariant();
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

    /// <summary>Пересобрать объекты в дереве (переиспользуя пункты — раскрытые ветки остаются раскрытыми).</summary>
    private void SyncObjectTree()
    {
        var m = _doc.Model;
        var ix = _doc.Index;

        var nodes = m.Nodes.Count <= TreeLimit
            ? m.Nodes.Select(n => new TreeSpec(ObjectKey.Node + n.Id, $"Узел {n.Id}  ({Short(L.From(n.X))}; {Short(L.From(n.Y))})" +
                (ix.SupportsByNode.GetValueOrDefault(n.Id) is { } s ? " — опора" : ""))).ToList()
            : new List<TreeSpec>();
        var bars = m.Bars.Count <= TreeLimit
            ? m.Bars.Select(b => new TreeSpec(ObjectKey.Bar + b.Id, $"Стержень {b.Id}: {b.StartNodeId}–{b.EndNodeId}, " +
                (ix.Sections.GetValueOrDefault(b.SectionId)?.Name ?? "?") + (b.StartHinge || b.EndHinge ? (b.IsTruss ? ", ферменный" : ", шарнир") : ""))).ToList()
            : new List<TreeSpec>();
        Sync(StepItem(WorkStep.Geometry), new[]
        {
            new TreeSpec(GroupNodes, $"Узлы ({m.Nodes.Count})" + (m.Nodes.Count > TreeLimit ? " — в таблице" : ""), nodes),
            new TreeSpec(GroupBars, $"Стержни ({m.Bars.Count})" + (m.Bars.Count > TreeLimit ? " — в таблице" : ""), bars),
        });

        Sync(StepItem(WorkStep.Sections), new[]
        {
            new TreeSpec(GroupSections, $"Сечения ({m.Sections.Count})",
                m.Sections.Select(s => new TreeSpec(ObjectKey.Section + s.Id, $"{s.Id}. {s.Name} — стержней {m.Bars.Count(b => b.SectionId == s.Id)}")).ToList(), Expanded: true),
            new TreeSpec(GroupMaterials, $"Материалы ({m.Materials.Count})",
                m.Materials.Select(x => new TreeSpec(ObjectKey.Material + x.Id, $"{x.Id}. {x.Name}")).ToList(), Expanded: true),
        });

        Sync(StepItem(WorkStep.Supports), m.Supports.OrderBy(s => s.NodeId)
            .Select(s => new TreeSpec(ObjectKey.Support + s.NodeId, $"Узел {s.NodeId} — {SupportText(s)}")).ToList());

        string active = _doc.ActiveKey > 0 ? $"{PanelKey.CasePrefix}{_doc.ActiveKey}" : $"{PanelKey.ComboPrefix}{-_doc.ActiveKey}";
        var loads = m.LoadCases.Select(c => new TreeSpec($"{PanelKey.CasePrefix}{c.Id}",
                $"{c.Name}  ({c.Loads.Count}{(c.SelfWeight ? " + собств. вес" : "")})",
                c.Loads.Select((l, i) => new TreeSpec($"{ObjectKey.Load}{c.Id}/{i}", LoadText(l))).ToList(),
                Bold: active == $"{PanelKey.CasePrefix}{c.Id}", Expanded: true))
            .Concat(m.Combinations.Select(c => new TreeSpec($"{PanelKey.ComboPrefix}{c.Id}", $"Σ {c.Name}", Bold: active == $"{PanelKey.ComboPrefix}{c.Id}")))
            .ToList();
        Sync(StepItem(WorkStep.Loads), loads);
    }

    private TreeViewItem StepItem(WorkStep step) => _treeItems[PanelKey.StepPrefix + step];

    private void Sync(TreeViewItem parent, IReadOnlyList<TreeSpec> specs)
    {
        var current = parent.Items.OfType<TreeViewItem>().ToList();
        if (!current.Select(i => (string)i.Tag!).SequenceEqual(specs.Select(s => s.Key)))
        {
            var keep = specs.Select(s => s.Key).ToHashSet();
            foreach (var old in current.Where(i => !keep.Contains((string)i.Tag!))) Forget(old);
            parent.Items.Clear();
            foreach (var spec in specs)
            {
                if (!_treeItems.TryGetValue(spec.Key, out var item))
                    _treeItems[spec.Key] = item = new TreeViewItem { Tag = spec.Key, IsExpanded = spec.Expanded };
                parent.Items.Add(item);
            }
        }
        foreach (var spec in specs)
        {
            var item = _treeItems[spec.Key];
            item.Header = spec.Header;
            item.FontWeight = spec.Bold ? FontWeight.Bold : FontWeight.Normal;
            if (spec.Children is not null) Sync(item, spec.Children);
        }
    }

    /// <summary>Убрать пункт и его потомков из словаря ключей.</summary>
    private void Forget(TreeViewItem item)
    {
        if (item.Tag is string k) _treeItems.Remove(k);
        foreach (var child in item.Items.OfType<TreeViewItem>()) Forget(child);
    }
}
