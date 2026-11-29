using Avalonia.Controls;
using Sopromat.App.Editor;
using Sopromat.App.Outline;
using Sopromat.App.Tables;
using Sopromat.Core.Design;
using Sopromat.Core.Model;
using static Sopromat.App.Editor.Units;

namespace Sopromat.App;

/// <summary>
/// Главное окно: дерево модели один в один по устройству Ansys Mechanical (Outline):
/// Проект → Модель → Геометрия, Материалы, Поперечные сечения, Статический прочностной расчёт
/// (Настройки анализа, опоры, загружения с нагрузками, сочетания, Решение → объекты результатов).
/// Выбор пункта показывает «Подробности» и выделяет объект на схеме; двойной щелчок или Enter — окно параметров,
/// F2 — переименовать, Delete — удалить, правая кнопка — «Вставить», как в Ansys.
/// </summary>
public partial class MainWindow
{
    private OutlineTree _outline = null!;

    /// <summary>Сколько стержней показывать поштучно (больше — только в таблице).</summary>
    private const int TreeLimit = 300;

    internal const string KeyProject = "project", KeyModel = "model", KeyMaterials = "grp:materials", KeyAnalysis = "analysis",
        KeySettings = "settings", KeySolutionInfo = "solinfo", ResultPrefix = "res:";

    internal OutlineTree Outline => _outline;
    internal string TreeText(string key) => _outline.Text(key);
    private string? SelectedTreeKey => _outline.SelectedKey;

    /// <summary>Пункт дерева, соответствующий шагу работы (вкладке ленты).</summary>
    private static string StepKey(WorkStep step) => step switch
    {
        WorkStep.Supports or WorkStep.Loads => KeyAnalysis,
        WorkStep.Check => PanelKey.Strength,
        _ => PanelKey.StepPrefix + step,
    };

    /// <summary>Шаг, к которому относится пункт дерева (null — модель, проект, анализ в целом).</summary>
    private static WorkStep? StepOfKey(string key) => key switch
    {
        _ when key.StartsWith(ObjectKey.Node) || key.StartsWith(ObjectKey.Bar) || key == PanelKey.StepPrefix + WorkStep.Geometry => WorkStep.Geometry,
        _ when key.StartsWith(ObjectKey.Section) || key.StartsWith(ObjectKey.Material) || key is KeyMaterials || key == PanelKey.StepPrefix + WorkStep.Sections => WorkStep.Sections,
        _ when key.StartsWith(ObjectKey.Support) => WorkStep.Supports,
        _ when key.StartsWith(ObjectKey.Load) || key.StartsWith(PanelKey.CasePrefix) || key is KeySettings => WorkStep.Loads,
        _ when key.StartsWith(PanelKey.ComboPrefix) || key.StartsWith(ResultPrefix) || key is KeySolutionInfo or PanelKey.Reactions or PanelKey.Displacements
               || key == PanelKey.StepPrefix + WorkStep.Results => WorkStep.Results,
        PanelKey.Strength or PanelKey.Stability => WorkStep.Check,
        _ => null,
    };

    /// <summary>Пункт — объект схемы (выделяется на схеме, правится в окне параметров).</summary>
    private static bool IsSchemeObject(string key) =>
        key.StartsWith(ObjectKey.Node) || key.StartsWith(ObjectKey.Bar) || key.StartsWith(ObjectKey.Support) || key.StartsWith(ObjectKey.Load);

    private static bool Editable(string key) => IsSchemeObject(key) || key.StartsWith(ObjectKey.Section) || key.StartsWith(ObjectKey.Material) ||
        key.StartsWith(PanelKey.CasePrefix) || key.StartsWith(PanelKey.ComboPrefix);

    private static bool Renamable(string key) => key.StartsWith(ObjectKey.Section) || key.StartsWith(ObjectKey.Material) ||
        key.StartsWith(PanelKey.CasePrefix) || key.StartsWith(PanelKey.ComboPrefix);

    private void BuildTree()
    {
        _outline = new OutlineTree(ModelTree);
        SyncObjectTree(EvaluateSteps());
        _outline.Selected += key => { if (!_updating) OnTreeSelected(key); };
        _outline.Activated += key => { if (Editable(key)) _ = EditObject(key); };
        _outline.DeleteRequested += key => { if (Editable(key)) DeleteObject(key); };
        _outline.RenameRequested += key => { if (Renamable(key)) _ = RenameObject(key); };
        _outline.MenuFor = TreeMenu;
    }

    private void OnTreeSelected(string key)
    {
        try { OnTreeSelectedCore(key); }
        finally { RefreshProperties(); }   // «Подробности» — о выбранном пункте
    }

    private void OnTreeSelectedCore(string key)
    {
        static int Id(string k, string prefix) => int.TryParse(k[prefix.Length..], out int id) ? id : -1;
        // Не объект схемы — снять выделение на схеме, чтобы «Подробности» показали сам пункт.
        if (!IsSchemeObject(key) && _doc.SelectionCount > 0)
        {
            _updating = true;
            try { _doc.Select(null); } finally { _updating = false; }
        }
        // Пункт выделен вслед за схемой — ничего не переключаем.
        if (_doc.Selected is { } cur && (ObjectKey.Of(cur) == key || cur is Selection.NodeSel cn && key == ObjectKey.Support + cn.Id)) return;

        if (key.StartsWith(PanelKey.CasePrefix)) _doc.SetActive(Id(key, PanelKey.CasePrefix));
        else if (key.StartsWith(PanelKey.ComboPrefix)) _doc.SetActive(-Id(key, PanelKey.ComboPrefix));
        else if (key.StartsWith(ObjectKey.Load) && LoadKey(key) is var (lc, _)) _doc.SetActive(lc);

        string? table = key switch
        {
            _ when key.StartsWith(ResultPrefix) => PanelKey.Forces,
            PanelKey.Reactions or PanelKey.Displacements or PanelKey.Strength or PanelKey.Stability => key,
            _ when key.StartsWith(ObjectKey.Bar) => PanelKey.Bars,
            _ => null,
        };
        if (StepOfKey(key) is { } step && (step != _step || table is not null && CurrentPanel != table)) ShowStep(step, table);

        switch (key)
        {
            case "res:N": SetView(ResultView.N); break;
            case "res:Q": SetView(ResultView.Q); break;
            case "res:M": SetView(ResultView.M); break;
            case "res:Deformed" or PanelKey.Displacements: SetView(ResultView.Deformed); break;
            case PanelKey.Strength: SetView(ResultView.Stress); break;
            case PanelKey.Stability: SetView(ResultView.Buckling); break;
            case PanelKey.StepPrefix + nameof(WorkStep.Sections): SetView(ResultView.Sections); break;
        }

        if (key.StartsWith(ObjectKey.Node)) _doc.Select(new Selection.NodeSel(Id(key, ObjectKey.Node)));
        else if (key.StartsWith(ObjectKey.Support)) _doc.Select(new Selection.NodeSel(Id(key, ObjectKey.Support)));
        else if (key.StartsWith(ObjectKey.Bar)) _doc.Select(new Selection.BarSel(Id(key, ObjectKey.Bar)));
        else if (key.StartsWith(ObjectKey.Load) && LoadKey(key) is var (c, i)) _doc.Select(new Selection.LoadSel(c, i));
        else if (key.StartsWith(ObjectKey.Section))
        {
            int id = Id(key, ObjectKey.Section);   // сечение — подсветить его стержни
            _updating = true;
            try { _doc.SelectGroup(Array.Empty<int>(), _doc.Model.Bars.Where(b => b.SectionId == id).Select(b => b.Id)); }
            finally { _updating = false; }
        }
        else if (key.StartsWith(ObjectKey.Material))
        {
            int id = Id(key, ObjectKey.Material);
            _updating = true;
            try { _doc.SelectGroup(Array.Empty<int>(), _doc.Model.Bars.Where(b => b.MaterialId == id).Select(b => b.Id)); }
            finally { _updating = false; }
        }
    }

    /// <summary>«load:2/0» → (загружение 2, нагрузка 0).</summary>
    private static (int caseId, int index)? LoadKey(string key)
    {
        var parts = key[ObjectKey.Load.Length..].Split('/');
        return parts.Length == 2 && int.TryParse(parts[0], out int c) && int.TryParse(parts[1], out int i) ? (c, i) : null;
    }

    /// <summary>Выделение на схеме → пункт дерева.</summary>
    private void SyncSelectionToTree()
    {
        if (_updating) return;
        if (_doc.Selected is not { } sel || _doc.SelectionCount != 1)
        {
            // Рамка или пустой щелчок на схеме — пункт дерева больше не описывает выделенное.
            if (_doc.SelectionCount > 1 && SelectedTreeKey is { } k && !k.StartsWith(PanelKey.StepPrefix)) { _updating = true; try { _outline.Select(null); } finally { _updating = false; } }
            return;
        }
        string key = ObjectKey.Of(sel);
        if (sel is Selection.NodeSel n && _outline.Contains(ObjectKey.Support + n.Id)) key = ObjectKey.Support + n.Id;
        if (!_outline.Contains(key)) return;
        _updating = true;
        try { _outline.Select(key); }
        finally { _updating = false; }
    }

    // ================= Контекстное меню =================

    private static MenuItem Menu(string header, Action? click = null, string? gesture = null, IEnumerable<object>? items = null)
    {
        var m = new MenuItem { Header = header, InputGesture = gesture is null ? null : Avalonia.Input.KeyGesture.Parse(gesture) };
        if (click is not null) m.Click += (_, _) => click();
        if (items is not null) m.ItemsSource = items.ToList();
        return m;
    }

    private IEnumerable<object> TreeMenu(string key)
    {
        var list = new List<object>();
        if (key is KeyAnalysis or KeySettings || key.StartsWith(PanelKey.CasePrefix) || key.StartsWith(ObjectKey.Load) || key.StartsWith(ObjectKey.Support))
        {
            void ToolIn(Tool tool)
            {
                if (key.StartsWith(PanelKey.CasePrefix) && int.TryParse(key[PanelKey.CasePrefix.Length..], out int c)) _doc.SetActive(c);
                SetTool(tool);
            }
            list.Add(Menu("Вставить", items: new object[]
            {
                Menu("Шарнирно-неподвижная опора", () => SupportTool(SupportKind.Pinned)),
                Menu("Шарнирно-подвижная опора", () => SupportTool(SupportKind.Roller)),
                Menu("Заделка", () => SupportTool(SupportKind.Fixed)),
                Menu("Скользящая заделка", () => SupportTool(SupportKind.Slider)),
                new Separator(),
                Menu("Сила в узле", () => ToolIn(Tool.NodalLoad)),
                Menu("Сила на стержне", () => ToolIn(Tool.PointLoad)),
                Menu("Распределённая нагрузка", () => ToolIn(Tool.DistributedLoad)),
                Menu("Температура", () => ToolIn(Tool.Temperature)),
                Menu("Смещение опоры", () => ToolIn(Tool.Settlement)),
                new Separator(),
                Menu("Загружение", () => _doc.Edit(m => m.AddLoadCase($"Загружение {m.LoadCases.Count + 1}"))),
                Menu("Сочетание", AddCombination),
            }));
        }
        else if (key == StepKey(WorkStep.Geometry) || key.StartsWith(ObjectKey.Bar))
            list.Add(Menu("Вставить", items: new object[]
            {
                Menu("Стержень", () => SetTool(Tool.Bar), "B"), Menu("Узел", () => SetTool(Tool.Node)), Menu("Шарнир", () => SetTool(Tool.Hinge)),
            }));
        else if (key == KeyMaterials || key.StartsWith(ObjectKey.Material))
            list.Add(Menu("Вставить", items: new object[]
            {
                Menu("Из справочника…", AddCatalogMaterial),
                Menu("Новый материал (сталь)", () => _doc.Edit(m => m.AddMaterial(Material.Steel()))),
            }));
        else if (key == StepKey(WorkStep.Sections) || key.StartsWith(ObjectKey.Section))
            list.Add(Menu("Вставить сечение — вкладка «Сечения»", () => ShowStep(WorkStep.Sections)));

        if (Editable(key))
        {
            if (list.Count > 0) list.Add(new Separator());
            list.Add(Menu("Параметры…", () => _ = EditObject(key), "Enter"));
            if (Renamable(key)) list.Add(Menu("Переименовать", () => _ = RenameObject(key), "F2"));
            list.Add(Menu("Удалить", () => DeleteObject(key), "Delete"));
        }
        if (key.StartsWith(PanelKey.CasePrefix) && int.TryParse(key[PanelKey.CasePrefix.Length..], out int cid))
            list.Add(Menu("Сделать активным", () => _doc.SetActive(cid)));
        return list;
    }

    // ================= Построение дерева =================

    private static OutlineStatus StatusOf(Mark mark) => mark switch
    {
        Mark.Done => OutlineStatus.Ok, Mark.Warning => OutlineStatus.Warning, Mark.Error => OutlineStatus.Error,
        Mark.Busy => OutlineStatus.Pending, _ => OutlineStatus.Undefined,
    };

    private string SupportText(Support s)
    {
        string kind = SupportNames.KindName(s).ToLowerInvariant();
        if (s.Angle != 0) kind += $", {s.Angle:0.#}°";
        if (s.SpringX > 0 || s.SpringY > 0 || s.SpringRz > 0) kind += ", пружины";
        return kind;
    }

    /// <summary>Имя нагрузки в дереве — как объекты Ansys: вид и область приложения.</summary>
    private static string LoadName(Load l) => l switch
    {
        NodalLoad n => $"Сила — узел {n.NodeId}",
        BarPointLoad p => $"Сила — стержень {p.BarId}",
        BarDistributedLoad d => $"Распределённая — стержень {d.BarId}",
        BarTemperatureLoad t => $"Температура — стержень {t.BarId}",
        SupportDisplacement s => $"Смещение опоры — узел {s.NodeId}",
        _ => "Нагрузка",
    };

    /// <summary>Значения нагрузки одной строкой (подсказка в дереве, сводки).</summary>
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

    private void SyncObjectTree(Dictionary<WorkStep, StepStatus> status)
    {
        var m = _doc.Model;
        var ix = _doc.Index;
        bool solved = _doc.Result is not null;
        var resultStatus = _doc.IsCalculating ? OutlineStatus.Pending : solved ? OutlineStatus.Ok : OutlineStatus.Undefined;
        var failing = _doc.Strength.Where(s => s.Status == StrengthStatus.Exceeded).Select(s => s.BarId).ToHashSet();

        var bars = m.Bars.Count <= TreeLimit
            ? m.Bars.Select(b => new OutlineNode(ObjectKey.Bar + b.Id, $"Стержень {b.Id}", Icons.Bar,
                Status: failing.Contains(b.Id) ? OutlineStatus.Error : OutlineStatus.Ok,
                Tip: $"Узлы {b.StartNodeId}–{b.EndNodeId}, {ix.Sections.GetValueOrDefault(b.SectionId)?.Name ?? "?"}" +
                     (failing.Contains(b.Id) ? " — прочность не обеспечена" : ""))).ToList()
            : new List<OutlineNode>();
        var geometry = new OutlineNode(StepKey(WorkStep.Geometry), "Геометрия" + (m.Bars.Count > TreeLimit ? $" ({m.Bars.Count} стержней — в таблице)" : ""),
            Icons.TreeGeometry, bars, StatusOf(status[WorkStep.Geometry].Mark), Tip: status[WorkStep.Geometry].Text);

        var materials = new OutlineNode(KeyMaterials, "Материалы", Icons.Material,
            m.Materials.Select(x => new OutlineNode(ObjectKey.Material + x.Id, x.Name, Icons.Material,
                Status: x.YieldStrength <= 0 && m.Bars.Any(b => b.MaterialId == x.Id) ? OutlineStatus.Warning : OutlineStatus.Ok,
                Tip: x.YieldStrength <= 0 ? "Нет σт — прочность не проверить" : null)).ToList(),
            m.Materials.Count > 0 ? OutlineStatus.Ok : OutlineStatus.Undefined);

        var sections = new OutlineNode(StepKey(WorkStep.Sections), "Поперечные сечения", Icons.TreeSection,
            m.Sections.Select(s => new OutlineNode(ObjectKey.Section + s.Id, s.Name, Icons.TreeSection,
                Status: s.W <= 0 && m.Bars.Any(b => b.SectionId == s.Id) ? OutlineStatus.Warning : OutlineStatus.Ok,
                Tip: $"Стержней: {m.Bars.Count(b => b.SectionId == s.Id)}" + (s.W <= 0 ? "; нет W — прочность не проверить" : ""))).ToList(),
            StatusOf(status[WorkStep.Sections].Mark), Tip: status[WorkStep.Sections].Text);

        var children = new List<OutlineNode> { new(KeySettings, "Настройки анализа", Icons.TreeSettings, Status: OutlineStatus.Ok) };
        var supportStatus = _doc.IsMechanism ? OutlineStatus.Error : OutlineStatus.Ok;
        children.AddRange(m.Supports.OrderBy(s => s.NodeId).Select(s => new OutlineNode(ObjectKey.Support + s.NodeId,
            $"{SupportNames.KindName(s)} — узел {s.NodeId}", SupportIcon(s), Status: supportStatus, Tip: SupportText(s))));
        int active = _doc.ActiveKey;
        children.AddRange(m.LoadCases.Select(c => new OutlineNode($"{PanelKey.CasePrefix}{c.Id}",
            $"Загружение «{c.Name}»" + (c.SelfWeight ? " + собств. вес" : ""), Icons.TreeCase,
            c.Loads.Select((l, i) => new OutlineNode($"{ObjectKey.Load}{c.Id}/{i}", LoadName(l), LoadIcon(l), Status: OutlineStatus.Ok, Tip: LoadText(l))).ToList(),
            c.Loads.Count > 0 || c.SelfWeight ? OutlineStatus.Ok : OutlineStatus.Undefined, Bold: active == c.Id,
            Tip: active == c.Id ? "Активное загружение: новые нагрузки ставятся в него" : "Щелчок — сделать активным")));
        children.AddRange(m.Combinations.Select(c => new OutlineNode($"{PanelKey.ComboPrefix}{c.Id}", $"Сочетание «{c.Name}»", Icons.TreeCombo,
            Status: OutlineStatus.Ok, Bold: active == -c.Id, Tip: CombinationFormula.Format(c))));

        var check = status[WorkStep.Check];
        bool stabilityBad = _doc.Buckling.Any(b => b.Status == BucklingStatus.Insufficient) ||
                            _doc.Stability.Any(s => s.CriticalFactor < m.Design.StabilitySafetyFactor);
        var solution = new OutlineNode(StepKey(WorkStep.Results), "Решение", Icons.TreeSolution, new[]
        {
            new OutlineNode(KeySolutionInfo, "Информация о решении", Icons.TreeInfo, Status: StatusOf(status[WorkStep.Results].Mark), Tip: status[WorkStep.Results].Text),
            new OutlineNode("res:N", "Эпюра N", Icons.DiagramN, Status: resultStatus),
            new OutlineNode("res:Q", "Эпюра Q", Icons.DiagramQ, Status: resultStatus),
            new OutlineNode("res:M", "Эпюра M", Icons.DiagramM, Status: resultStatus),
            new OutlineNode("res:Deformed", "Деформированная схема", Icons.Deformed, Status: resultStatus),
            new OutlineNode(PanelKey.Reactions, "Реакции опор", Icons.Reactions, Status: resultStatus),
            new OutlineNode(PanelKey.Displacements, "Перемещения узлов", Icons.Displacements, Status: resultStatus),
            new OutlineNode(PanelKey.Strength, "Прочность", Icons.Strength,
                Status: !solved ? resultStatus : failing.Count > 0 ? OutlineStatus.Error :
                        _doc.Strength.Any(s => s.Status == StrengthStatus.NoData) ? OutlineStatus.Warning : OutlineStatus.Ok,
                Tip: check.Text),
            new OutlineNode(PanelKey.Stability, "Устойчивость", Icons.Buckling,
                Status: !solved ? resultStatus : _doc.IsStabilityCalculating ? OutlineStatus.Pending : stabilityBad ? OutlineStatus.Error : OutlineStatus.Ok),
        }, StatusOf(status[WorkStep.Results].Mark), Expanded: true, Tip: status[WorkStep.Results].Text);
        children.Add(solution);

        var analysisMark = new[] { status[WorkStep.Supports].Mark, status[WorkStep.Loads].Mark, status[WorkStep.Results].Mark }
            .OrderByDescending(x => x switch { Mark.Error => 4, Mark.Todo => 3, Mark.Busy => 2, Mark.Warning => 1, _ => 0 }).First();
        var analysis = new OutlineNode(KeyAnalysis, "Статический прочностной расчёт", Icons.TreeAnalysis, children, StatusOf(analysisMark),
            Expanded: true, Tip: status[WorkStep.Supports].Mark == Mark.Error ? status[WorkStep.Supports].Text : status[WorkStep.Results].Text);

        var model = new OutlineNode(KeyModel, "Модель", Icons.TreeModel, new[] { geometry, materials, sections, analysis }, Expanded: true);
        var project = new OutlineNode(KeyProject, "Проект — " + _doc.Title, Icons.TreeProject, new[] { model }, Expanded: true);
        _outline.Sync(new[] { project });
    }
}
