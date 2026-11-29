using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Sopromat.App.Outline;
using Sopromat.Core.Catalogs;
using Sopromat.Core.Shafts;
using static Sopromat.App.Editor.Units;

namespace Sopromat.App.Shafts;

/// <summary>
/// Модуль «Вал»: дерево как в Ansys Mechanical — Вал → Геометрия (ступени), Материал, Соединения, Опоры, Нагрузки,
/// Настройки анализа, Решение (эпюры, проверки). Выбор пункта — «Подробности» с правкой в ячейках и подсветка на чертеже.
/// </summary>
public sealed partial class ShaftWindow
{
    private OutlineTree _outline = null!;

    internal const string KeyShaft = "shaft", KeyGeometry = "geometry", KeyMaterial = "material", KeyJoints = "joints", KeyBearings = "bearings",
        KeyLoads = "loads", KeySettings = "settings", KeySolution = "solution", KeySolutionInfo = "solinfo",
        KeyChecks = "checks", KeyJointChecks = "jointchecks", KeyBearingChecks = "bearingchecks", KeyStiffness = "stiffness",
        StepPrefix = "step:", JointPrefix = "joint:", BearingPrefix = "bearing:", LoadPrefix = "load:", DiagramPrefix = "diag:";

    internal OutlineTree Outline => _outline;
    internal string TreeText(string key) => _outline.Text(key);

    private static int Index(string key, string prefix) => Fmt.KeyIndex(key, prefix);

    private void BuildOutline()
    {
        _outline = new OutlineTree(ModelTree);
        _outline.Selected += _ => { if (!_updating) OnItemSelected(); };
        _outline.Activated += key => { if (Deletable(key)) DetailsPanel.Focus(); };
        _outline.DeleteRequested += DeleteItem;
        _outline.MenuFor = ItemMenu;
        SyncOutline();
        _outline.Select(KeyGeometry);
        OnItemSelected();
    }

    private static bool Deletable(string key) => key.StartsWith(StepPrefix) || key.StartsWith(JointPrefix) || key.StartsWith(BearingPrefix) || key.StartsWith(LoadPrefix);

    private void OnItemSelected()
    {
        var key = _outline.SelectedKey ?? "";
        // Объект решения — таблица внизу и эпюра на чертеже; ввод — без таблиц, чертёж крупнее.
        int tab = key switch
        {
            KeyChecks => TabChecks, KeyJointChecks => TabJointChecks, KeyBearingChecks => TabBearingChecks, KeyStiffness => TabStiffness, _ => -1,
        };
        ShowTables(tab >= 0);
        if (tab >= 0) Tables.SelectedIndex = tab;
        if (key.StartsWith(DiagramPrefix) && Enum.TryParse<ShaftDiagram>(key[DiagramPrefix.Length..], out var dg))
        {
            View.Diagrams.Clear();
            View.Diagrams.Add(dg);
            Sync();
        }
        if (key != KeyChecks) { View.SelectedX = null; ChecksGrid.SelectedItem = null; }
        UpdateHighlight();
        RefreshDetails();
    }

    private void ShowTables(bool show)
    {
        var row = _work.RowDefinitions[2];
        if (!show && row.Height.Value > 0) { _tablesHeight = row.Height; row.Height = new GridLength(0); }
        else if (show && row.Height.Value == 0) row.Height = _tablesHeight;
        Tables.IsVisible = _tablesSplit.IsVisible = show;
    }

    /// <summary>Выбрать пункт дерева (для команд ленты и тестов).</summary>
    internal void SelectItem(string key)
    {
        _outline.Select(key, silent: false);
    }

    // ================= Дерево =================

    private void SyncOutline()
    {
        if (_outline is null) return;
        var s = _doc.Shaft; var r = _doc.Result;
        var ok = OutlineStatus.Ok;
        var resultStatus = r is null ? (_doc.Error is null ? OutlineStatus.Undefined : OutlineStatus.Error) : ok;

        var steps = s.Steps.Select((st, i) => new OutlineNode(StepPrefix + i,
            $"Ступень {i + 1}: ⌀{st.Diameter / mm:0.#} × {st.Length / mm:0.#}" + (st.Bore > 0 ? $", отв. ⌀{st.Bore / mm:0.#}" : ""), Icons.ShaftStep1,
            Status: ok, Tip: $"x = {s.StepStart(i) / mm:0.#}…{(s.StepStart(i) + st.Length) / mm:0.#} мм")).ToList();

        var jointChecks = r?.Joints.ToDictionary(j => j.Index) ?? new();
        var joints = s.Joints.Select((j, i) => new OutlineNode(JointPrefix + i, JointName(j, i), JointIcon(j.Kind),
            Status: jointChecks.TryGetValue(i, out var jc) ? (jc.Ok ? ok : OutlineStatus.Error) : ok,
            Tip: jointChecks.TryGetValue(i, out var jt) ? jt.Detail : null)).ToList();

        var bearingChecks = r?.Bearings.ToDictionary(b => b.Index) ?? new();
        var bearings = s.Bearings.Select((b, i) => new OutlineNode(BearingPrefix + i,
            $"Опора {ShaftNames.Bearing(i)}" + (b.Designation.Length > 0 ? $" — {b.Designation}" : "") + $" (x = {b.X / mm:0.#})", Icons.Bearing,
            Status: bearingChecks.TryGetValue(i, out var bc) ? (bc.LifeOk && bc.SlopeOk ? ok : OutlineStatus.Error) : ok,
            Tip: ShaftStandards.KindName(b.Kind) + (b.Axial ? ", осевая (фиксирующая)" : ""))).ToList();

        var loads = s.Loads.Select((l, i) => new OutlineNode(LoadPrefix + i, LoadName(l, i), Icons.ShaftLoad, Status: ok, Tip: LoadText(l))).ToList();

        bool torqueOk = Math.Abs(s.Loads.Sum(l => l.T)) < 1e-6 * Math.Max(1, s.Loads.Sum(l => Math.Abs(l.T)));
        var diagrams = new (ShaftDiagram d, string name, IconLayer[] icon)[]
        {
            (ShaftDiagram.Mv, "Изгибающий момент Mв", Icons.DiagramM), (ShaftDiagram.Mh, "Изгибающий момент Mг", Icons.DiagramM),
            (ShaftDiagram.M, "Суммарный момент M", Icons.DiagramM), (ShaftDiagram.T, "Крутящий момент T", Icons.DiagramQ),
            (ShaftDiagram.Stress, "Эквивалентное напряжение σэкв", Icons.Strength), (ShaftDiagram.Deflection, "Прогиб", Icons.Deformed),
            (ShaftDiagram.Twist, "Угол закручивания", Icons.Buckling),
        };
        OutlineStatus Check(bool good) => r is null ? resultStatus : good ? ok : OutlineStatus.Error;
        var solution = new List<OutlineNode>
        {
            new(KeySolutionInfo, "Информация о решении", Icons.TreeInfo, Status: r is null ? resultStatus : r.AllOk ? ok : OutlineStatus.Warning,
                Tip: _doc.Error ?? (r is { AllOk: false } ? "Не пройдено: " + string.Join(", ", Failed(r)) : null)),
        };
        solution.AddRange(diagrams.Select(x => new OutlineNode(DiagramPrefix + x.d, x.name, x.icon, Status: resultStatus)));
        solution.Add(new(KeyChecks, "Проверка сечений", Icons.Strength, Status: Check(r is { StaticOk: true, FatigueOk: true })));
        solution.Add(new(KeyJointChecks, "Шпонки, шлицы, посадки", Icons.Keyway, Status: Check(r is { JointsOk: true })));
        solution.Add(new(KeyBearingChecks, "Подшипники", Icons.Bearing, Status: Check(r is { BearingsOk: true })));
        solution.Add(new(KeyStiffness, "Жёсткость и колебания", Icons.Deformed,
            Status: Check(r?.Stiffness is { DeflectionOk: true, TwistOk: true, CriticalOk: true } || r?.Stiffness is null)));

        var root = new OutlineNode(KeyShaft, $"Вал «{s.Name}» — {_doc.Title}", Icons.ShaftModule, new[]
        {
            new OutlineNode(KeyGeometry, "Геометрия", Icons.TreeGeometry, steps, s.Steps.Count > 0 ? ok : OutlineStatus.Undefined, Expanded: true),
            new OutlineNode(KeyMaterial, $"Материал «{s.Material.Name}»", Icons.Material,
                Status: s.Material.UltimateStrength > 0 && s.Material.YieldStrength > 0 ? ok : OutlineStatus.Undefined),
            new OutlineNode(KeyJoints, "Соединения и ослабления", Icons.Keyway, joints, r is { JointsOk: false } ? OutlineStatus.Error : ok, Expanded: true),
            new OutlineNode(KeyBearings, "Опоры", Icons.Bearing, bearings, s.Bearings.Count >= 2 ? (r is { BearingsOk: false } ? OutlineStatus.Error : ok) : OutlineStatus.Undefined,
                Expanded: true, Tip: s.Bearings.Count < 2 ? "Нужны две опоры" : null),
            new OutlineNode(KeyLoads, "Нагрузки", Icons.ShaftLoad, loads, s.Loads.Count == 0 ? OutlineStatus.Undefined : torqueOk ? ok : OutlineStatus.Error,
                Expanded: true, Tip: torqueOk ? null : "Крутящие моменты не уравновешены"),
            new OutlineNode(KeySettings, "Настройки анализа", Icons.TreeSettings, Status: ok),
            new OutlineNode(KeySolution, "Решение", Icons.TreeSolution, solution, r is null ? resultStatus : r.AllOk ? ok : OutlineStatus.Error, Expanded: true),
        }, Expanded: true);
        _outline.Sync(new[] { root });
    }

    private static string JointName(ShaftJoint j, int i) =>
        $"{ShaftNames.JointKinds[(int)j.Kind]} (x = {j.Start / mm:0.#}…{j.End / mm:0.#})" + (j.Note.Length > 0 ? $" — {j.Note}" : "");

    private static IconLayer[] JointIcon(JointKind k) => k switch
    {
        JointKind.Keyway => Icons.Keyway, JointKind.PressFit => Icons.PressFit, JointKind.RingGroove => Icons.RingGroove, _ => Icons.Spline,
    };

    private static string LoadName(ShaftLoad l, int i) => (l.Note.Length > 0 ? l.Note : $"Нагрузка {i + 1}") + $" (x = {l.X / mm:0.#})";

    private static string LoadText(ShaftLoad l)
    {
        var parts = new List<string>();
        void P(string n, double v, string u) { if (Math.Abs(v) > 1e-9) parts.Add($"{n} {v.ToString("0.##", Culture)} {u}"); }
        P("Fв", l.Fv, "Н"); P("Fг", l.Fh, "Н"); P("Fa", l.Fa, "Н"); P("Mв", l.Mv, "Н·м"); P("Mг", l.Mh, "Н·м"); P("T", l.T, "Н·м");
        if (l.Mass > 0) parts.Add($"m {l.Mass:0.##} кг");
        return parts.Count == 0 ? "нагрузок нет" : string.Join(", ", parts);
    }

    // ================= Меню, удаление =================

    private static MenuItem Menu(string header, Action click, string? gesture = null)
    {
        var m = new MenuItem { Header = header, InputGesture = gesture is null ? null : Avalonia.Input.KeyGesture.Parse(gesture) };
        m.Click += (_, _) => click();
        return m;
    }

    private IEnumerable<object> ItemMenu(string key)
    {
        var list = new List<object>();
        if (key == KeyGeometry || key.StartsWith(StepPrefix)) list.Add(Menu("Вставить ступень", AddStep));
        if (key == KeyJoints || key.StartsWith(JointPrefix))
            list.Add(new MenuItem
            {
                Header = "Вставить",
                ItemsSource = new object[]
                {
                    Menu("Шпоночный паз", () => _ = AddJoint(JointKind.Keyway)), Menu("Шлицы прямобочные", () => _ = AddJoint(JointKind.StraightSpline)),
                    Menu("Шлицы эвольвентные", () => _ = AddJoint(JointKind.InvoluteSpline)), Menu("Посадка с натягом", () => _ = AddJoint(JointKind.PressFit)),
                    Menu("Канавка под кольцо", () => _ = AddJoint(JointKind.RingGroove)),
                },
            });
        if (key == KeyBearings || key.StartsWith(BearingPrefix)) list.Add(Menu("Вставить подшипник…", AddBearing));
        if (key == KeyLoads || key.StartsWith(LoadPrefix)) list.Add(Menu("Вставить нагрузку", AddLoad));
        if (key == KeyMaterial) list.Add(Menu("Из справочника…", () => _ = PickMaterial()));
        if (Deletable(key))
        {
            if (list.Count > 0) list.Add(new Separator());
            list.Add(Menu("Удалить", () => DeleteItem(key), "Delete"));
        }
        return list;
    }

    private void DeleteItem(string key)
    {
        int i;
        if ((i = Index(key, StepPrefix)) >= 0)
        {
            if (_doc.Shaft.Steps.Count <= 1) { ShowMessage("У вала должна остаться хотя бы одна ступень.", error: true); return; }
            _doc.Edit(s => s.Steps.RemoveAt(i));
        }
        else if ((i = Index(key, JointPrefix)) >= 0) _doc.Edit(s => s.Joints.RemoveAt(i));
        else if ((i = Index(key, BearingPrefix)) >= 0) _doc.Edit(s => s.Bearings.RemoveAt(i));
        else if ((i = Index(key, LoadPrefix)) >= 0) _doc.Edit(s => s.Loads.RemoveAt(i));
    }

    // ================= Чертёж ↔ дерево =================

    /// <summary>
    /// Щелчок по чертежу выбирает элемент той ветки, что открыта в дереве: ступень, соединение, опору, нагрузку;
    /// в решении — ближайшее расчётное сечение.
    /// </summary>
    internal void SelectAtForTest(double x) => SelectAt(x);

    private void SelectAt(double x)
    {
        var s = _doc.Shaft;
        string key = _outline.SelectedKey ?? KeyGeometry;
        static int Nearest<T>(IList<T> items, Func<T, double> distance) =>
            items.Count == 0 ? -1 : items.Select((it, i) => (d: distance(it), i)).MinBy(t => t.d).i;
        string? pick = null;
        if (key == KeyJoints || key.StartsWith(JointPrefix)) { int i = Nearest(s.Joints, j => x < j.Start ? j.Start - x : x > j.End ? x - j.End : 0); if (i >= 0) pick = JointPrefix + i; }
        else if (key == KeyBearings || key.StartsWith(BearingPrefix)) { int i = Nearest(s.Bearings, b => Math.Abs(b.X - x)); if (i >= 0) pick = BearingPrefix + i; }
        else if (key == KeyLoads || key.StartsWith(LoadPrefix)) { int i = Nearest(s.Loads, l => Math.Abs(l.X - x)); if (i >= 0) pick = LoadPrefix + i; }
        else if (key == KeySolution || key.StartsWith(DiagramPrefix) || key is KeyChecks or KeySolutionInfo or KeyJointChecks or KeyBearingChecks or KeyStiffness)
        {
            if (Checks.Count == 0) return;
            var row = Checks.MinBy(c => Math.Abs(c.XValue - x))!;
            _outline.Select(KeyChecks, silent: false);
            ChecksGrid.SelectedItem = row;
            ChecksGrid.ScrollIntoView(row, null);
            return;
        }
        else pick = StepPrefix + s.StepAt(Math.Min(x, s.Length - 1e-12));
        if (pick is not null) _outline.Select(pick, silent: false);
    }

    /// <summary>Подсветка на чертеже элемента, выбранного в дереве.</summary>
    private void UpdateHighlight()
    {
        var s = _doc.Shaft;
        string key = _outline?.SelectedKey ?? "";
        int i;
        View.Highlight =
            (i = Index(key, StepPrefix)) >= 0 && i < s.Steps.Count ? (s.StepStart(i), s.StepStart(i) + s.Steps[i].Length)
            : (i = Index(key, JointPrefix)) >= 0 && i < s.Joints.Count ? (s.Joints[i].Start, s.Joints[i].End)
            : (i = Index(key, BearingPrefix)) >= 0 && i < s.Bearings.Count ? (s.Bearings[i].X, s.Bearings[i].X)
            : (i = Index(key, LoadPrefix)) >= 0 && i < s.Loads.Count ? (s.Loads[i].X, s.Loads[i].X)
            : null;
        View.InvalidateVisual();
    }
}
