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

/// <summary>Главное окно: дерево модели и нижняя панель с таблицей выбранного раздела.</summary>
public partial class MainWindow
{
    /// <summary>Ключи разделов: пункты дерева и соответствующие им таблицы нижней панели.</summary>
    internal static class PanelKey
    {
        public const string Scheme = "scheme";
        public const string Nodes = "nodes";
        public const string Bars = "bars";
        public const string Supports = "supports";
        public const string Sections = "sections";
        public const string Materials = "materials";
        public const string Loading = "loading";
        public const string Cases = "cases";
        public const string Loads = "loads";
        public const string Combos = "combos";
        public const string Results = "results";
        public const string Reactions = "reactions";
        public const string Displacements = "displacements";
        public const string Forces = "forces";
        public const string Strength = "strength";
        public const string Stability = "stability";
        /// <summary>Пункт дерева для конкретного загружения: «case:3».</summary>
        public const string CasePrefix = "case:";
        /// <summary>Пункт дерева для конкретного сочетания: «combo:1».</summary>
        public const string ComboPrefix = "combo:";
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

        var scheme = Item(PanelKey.Scheme, true);
        scheme.Items.Add(Item(PanelKey.Nodes));
        scheme.Items.Add(Item(PanelKey.Bars));
        scheme.Items.Add(Item(PanelKey.Supports));
        scheme.Items.Add(Item(PanelKey.Sections));
        scheme.Items.Add(Item(PanelKey.Materials));

        _casesNode = Item(PanelKey.Cases, true);
        _combosNode = Item(PanelKey.Combos, true);
        var loading = Item(PanelKey.Loading, true);
        loading.Items.Add(_casesNode);
        loading.Items.Add(_combosNode);

        var results = Item(PanelKey.Results, true);
        results.Items.Add(Item(PanelKey.Reactions));
        results.Items.Add(Item(PanelKey.Displacements));
        results.Items.Add(Item(PanelKey.Forces));
        results.Items.Add(Item(PanelKey.Strength));
        results.Items.Add(Item(PanelKey.Stability));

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
        H(PanelKey.Scheme, "Расчётная схема");
        H(PanelKey.Nodes, $"Узлы ({m.Nodes.Count})");
        H(PanelKey.Bars, $"Стержни ({m.Bars.Count})");
        H(PanelKey.Supports, $"Опоры ({m.Supports.Count})");
        H(PanelKey.Sections, $"Сечения ({m.Sections.Count})");
        H(PanelKey.Materials, $"Материалы ({m.Materials.Count})");
        H(PanelKey.Loading, "Нагрузки");
        H(PanelKey.Cases, $"Загружения ({m.LoadCases.Count})");
        H(PanelKey.Combos, $"Сочетания ({m.Combinations.Count})");
        H(PanelKey.Results, _doc.IsCalculating ? "Результаты — расчёт…" : _doc.Result is null ? "Результаты — нет расчёта" : "Результаты");
        H(PanelKey.Reactions, "Реакции опор");
        H(PanelKey.Displacements, "Перемещения");
        H(PanelKey.Forces, "Усилия N, Q, M");
        int bad = _doc.Strength.Count(b => b.Status == StrengthStatus.Exceeded);
        H(PanelKey.Strength, _doc.Strength.Count == 0 ? "Прочность" : bad > 0 ? $"Прочность — превышение ({bad})" : "Прочность — OK");
        double required = _doc.Model.Design.StabilitySafetyFactor;
        int badBuckling = _doc.Buckling.Count(b => b.Status == BucklingStatus.Insufficient);
        double? minLambda = _doc.Stability.Where(s => s.CriticalFactor.HasValue).Select(s => s.CriticalFactor!.Value).DefaultIfEmpty(double.NaN).Min() is var l && !double.IsNaN(l) ? l : null;
        bool stabilityBad = badBuckling > 0 || minLambda < required;
        H(PanelKey.Stability, _doc.IsStabilityCalculating ? "Устойчивость — расчёт…"
            : _doc.Buckling.Count == 0 ? "Устойчивость"
            : stabilityBad ? $"Устойчивость — недостаточно{(minLambda is { } ml ? $" (λкр {ml:F2})" : "")}"
            : $"Устойчивость — OK{(minLambda is { } ok ? $" (λкр {ok:F2})" : "")}");
        _treeItems[PanelKey.Stability].Foreground = stabilityBad ? Palette.Error : Palette.Text;
        _treeItems[PanelKey.Strength].Foreground = bad > 0 ? Palette.Error : Palette.Text;

        SyncChildren(_casesNode, m.LoadCases.Select(c => ($"{PanelKey.CasePrefix}{c.Id}", $"{c.Id}. {c.Name} ({c.Loads.Count})")).ToList());
        SyncChildren(_combosNode, m.Combinations.Select(c => ($"{PanelKey.ComboPrefix}{c.Id}", $"{c.Id}. {c.Name}")).ToList());

        // Подсветка активного загружения или сочетания
        string activeKey = _doc.ActiveKey > 0 ? $"{PanelKey.CasePrefix}{_doc.ActiveKey}" : $"{PanelKey.ComboPrefix}{-_doc.ActiveKey}";
        foreach (var (key, item) in _treeItems)
            if (key.StartsWith(PanelKey.CasePrefix) || key.StartsWith(PanelKey.ComboPrefix))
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
        if (key.StartsWith(PanelKey.CasePrefix) && int.TryParse(key[PanelKey.CasePrefix.Length..], out int caseId))
        {
            _doc.SetActive(caseId);
            ShowPanel(PanelKey.Loads);
            return;
        }
        if (key.StartsWith(PanelKey.ComboPrefix) && int.TryParse(key[PanelKey.ComboPrefix.Length..], out int comboId))
        {
            _doc.SetActive(-comboId);
            ShowPanel(PanelKey.Combos);
            return;
        }
        switch (key)
        {
            case PanelKey.Scheme: ShowPanel(PanelKey.Nodes); return;
            case PanelKey.Loading: ShowPanel(PanelKey.Cases); return;
            case PanelKey.Results: ShowPanel(PanelKey.Forces); return;
            case PanelKey.Displacements: SetView(ResultView.Deformed); break;
            case PanelKey.Forces when Scheme.View is not (ResultView.N or ResultView.Q or ResultView.M): SetView(ResultView.M); break;
            case PanelKey.Strength: SetView(ResultView.Stress); break;
            case PanelKey.Stability: SetView(ResultView.Buckling); break;
            case PanelKey.Reactions: Scheme.ShowReactions = true; SyncRibbon(); break;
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
            PanelKey.Loads => _doc.ActiveKey > 0 ? $"{PanelKey.CasePrefix}{_doc.ActiveKey}" : PanelKey.Cases,
            PanelKey.Combos when _doc.ActiveKey < 0 => $"{PanelKey.ComboPrefix}{-_doc.ActiveKey}",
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
        var title = Format(_panels[_panelKey].title);
        if (ResultPanels.Contains(_panelKey) && _panelKey != PanelKey.Strength)
        {
            var r = _doc.ActiveResult;
            title += r is null ? " — нет результатов" : $" — {(r.IsCombination ? "сочетание" : "загружение")} «{r.Name}»";
        }
        PanelTitle.Text = title;
    }
}
