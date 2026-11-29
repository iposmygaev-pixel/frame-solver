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

    private static int Index(string key, string prefix) => key.StartsWith(prefix) && int.TryParse(key[prefix.Length..], out int i) ? i : -1;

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

    // ================= Подробности =================

    private void RefreshDetails()
    {
        if (_outline is null) return;
        if ((FocusManager?.GetFocusedElement() as Visual)?.FindAncestorOfType<ScrollViewer>() == DetailsPanel) return;
        var d = new DetailsGrid();
        string title = BuildDetails(d, _outline.SelectedKey ?? KeyShaft);
        DetailsCaption.Text = $"Подробности «{title}»";
        DetailsPanel.Content = d.Root;
    }

    /// <summary>Числовое поле: значение в СИ показывается делённым на scale; check — сообщение об ошибке или null.</summary>
    private void Num(DetailsGrid d, string label, double si, double scale, Func<double, string?> check, Action<Shaft, double> apply,
        bool missing = false, string? tip = null, string? emptyMeans = null)
    {
        string shown = emptyMeans is not null && si == 0 ? "" : (si / scale).ToString("0.####", Culture);
        d.Field(label, shown, text =>
        {
            double v;
            if (emptyMeans is not null && string.IsNullOrWhiteSpace(text)) v = 0;
            else if (!TryParse(text, out v)) { ShowMessage($"«{label}»: неверное число «{text}».", error: true); RefreshDetails(); return; }
            double x = v * scale;
            if (check(x) is { } err) { ShowMessage($"«{label}»: {err}", error: true); RefreshDetails(); return; }
            _doc.Edit(s => apply(s, x));
        }, missing, tip ?? (emptyMeans is null ? null : "Пусто — " + emptyMeans));
    }

    private static string? Any(double _) => null;
    private static string? Positive(double v) => v > 0 ? null : "должно быть положительным.";
    private static string? NonNegative(double v) => v >= 0 ? null : "не может быть отрицательным.";

    private string BuildDetails(DetailsGrid d, string key)
    {
        var s = _doc.Shaft; var r = _doc.Result; var ds = s.Design;
        int i;
        if ((i = Index(key, StepPrefix)) >= 0 && i < s.Steps.Count) return StepDetails(d, i);
        if ((i = Index(key, JointPrefix)) >= 0 && i < s.Joints.Count) return JointDetails(d, i);
        if ((i = Index(key, BearingPrefix)) >= 0 && i < s.Bearings.Count) return BearingDetails(d, i);
        if ((i = Index(key, LoadPrefix)) >= 0 && i < s.Loads.Count) return LoadDetails(d, i);
        if (key.StartsWith(DiagramPrefix)) return DiagramDetails(d, key);

        switch (key)
        {
            case KeyShaft:
                d.Category("Определение");
                d.Field("Название", s.Name, t => { if (!string.IsNullOrWhiteSpace(t)) _doc.Edit(x => x.Name = t.Trim()); });
                d.Category("Статистика");
                d.Info("Длина, мм", (s.Length / mm).ToString("0.#", Culture));
                d.Info("Ступеней", s.Steps.Count.ToString());
                d.Info("Диаметры, мм", s.Steps.Count == 0 ? "—" : $"{s.Steps.Min(x => x.Diameter) / mm:0.#} … {s.Steps.Max(x => x.Diameter) / mm:0.#}");
                double mass = s.Steps.Sum(st => Math.PI / 4 * (st.Diameter * st.Diameter - st.Bore * st.Bore) * st.Length) * s.Material.Density;
                if (mass > 0) d.Info("Масса вала, кг", mass.ToString("0.##", Culture));
                d.Info("Соединений / опор / нагрузок", $"{s.Joints.Count} / {s.Bearings.Count} / {s.Loads.Count}");
                return $"Вал «{s.Name}»";

            case KeyGeometry:
                d.Category("Ступени (слева направо)");
                for (int k = 0; k < s.Steps.Count; k++)
                    d.Info($"Ступень {k + 1}", $"⌀{s.Steps[k].Diameter / mm:0.#} × {s.Steps[k].Length / mm:0.#} мм");
                d.Actions(("Вставить ступень", AddStep), ("Подобрать диаметры…", () => _ = DesignDiameters()));
                return "Геометрия";

            case KeyMaterial:
            {
                var m = s.Material;
                d.Category("Материал");
                d.Field("Название", m.Name, t => { if (!string.IsNullOrWhiteSpace(t)) _doc.Edit(x => x.Material.Name = t.Trim()); });
                Num(d, "Модуль упругости E, МПа", m.E, 1e6, Positive, (x, v) => x.Material.E = v);
                Num(d, "Предел текучести σт, МПа", m.YieldStrength, 1e6, Positive, (x, v) => x.Material.YieldStrength = v, missing: m.YieldStrength <= 0);
                Num(d, "Временное сопр. σв, МПа", m.UltimateStrength, 1e6, v => v >= m.YieldStrength ? null : "σв не может быть меньше σт.",
                    (x, v) => x.Material.UltimateStrength = v, missing: m.UltimateStrength <= 0);
                Num(d, "Плотность ρ, кг/м³", m.Density, 1, NonNegative, (x, v) => x.Material.Density = v, tip: "Для критической частоты вращения");
                d.Category("Пределы выносливости");
                Num(d, "σ−1, МПа", ds.SigmaMinus1, 1e6, NonNegative, (x, v) => x.Design.SigmaMinus1 = v, emptyMeans: $"0.43·σв = {0.43 * m.UltimateStrength / 1e6:0} МПа");
                Num(d, "τ−1, МПа", ds.TauMinus1, 1e6, NonNegative, (x, v) => x.Design.TauMinus1 = v, emptyMeans: "0.58·σ−1");
                d.Actions(("Из справочника…", () => _ = PickMaterial()));
                return $"Материал «{m.Name}»";
            }

            case KeyJoints:
                d.Category("Соединения");
                if (s.Joints.Count == 0) d.Note("Соединений нет. Правая кнопка → «Вставить»: шпонка, шлицы, посадка, канавка.");
                for (int k = 0; k < s.Joints.Count; k++) d.Info(ShaftNames.JointKinds[(int)s.Joints[k].Kind], $"x = {s.Joints[k].Start / mm:0.#}…{s.Joints[k].End / mm:0.#} мм");
                return "Соединения и ослабления";

            case KeyBearings:
                d.Category("Опоры");
                for (int k = 0; k < s.Bearings.Count; k++)
                    d.Info($"Опора {ShaftNames.Bearing(k)}", $"{s.Bearings[k].Designation} x = {s.Bearings[k].X / mm:0.#} мм" + (s.Bearings[k].Axial ? ", осевая" : ""));
                d.Category("Установка");
                d.Choice("Радиально-упорные", new[] { "враспор", "врастяжку" }, (int)ds.Arrangement, k => _doc.Edit(x => x.Design.Arrangement = (BearingArrangement)k));
                if (s.Bearings.Count < 2) d.Note("Нужны две опоры: правая кнопка → «Вставить подшипник…».", error: true);
                return "Опоры";

            case KeyLoads:
                d.Category("Нагрузки");
                foreach (var (l, k) in s.Loads.Select((l, k) => (l, k))) d.Info(LoadName(l, k), LoadText(l));
                double tSum = s.Loads.Sum(l => l.T);
                d.Info("Сумма T, Н·м", tSum.ToString("0.###", Culture), Math.Abs(tSum) > 1e-6);
                d.Actions(("Вставить нагрузку", AddLoad));
                d.Note("Силы от передач — кнопка «Передача» на ленте.");
                return "Нагрузки";

            case KeySettings:
                d.Category("Запасы");
                Num(d, "Запас по текучести n", ds.StaticSafety, 1, Positive, (x, v) => x.Design.StaticSafety = v, tip: "[σ] = σт / n");
                Num(d, "Требуемый запас выносливости [S]", ds.FatigueSafety, 1, Positive, (x, v) => x.Design.FatigueSafety = v, tip: "Обычно 1.5…2.5");
                Num(d, "Перегрузка Kп (пуск, удар)", ds.PeakFactor, 1, v => v >= 1 ? null : "не меньше 1.", (x, v) => x.Design.PeakFactor = v,
                    tip: "К наибольшему режиму, для статической прочности; асинхронный пуск — 2…2.5");
                d.Category("Режимы нагружения");
                d.Field("Доля × коэффициент", FormatModes(ds.Modes), t =>
                {
                    if (ParseModes(t) is { } list) _doc.Edit(x => x.Design.Modes = list);
                    else { ShowMessage("Режимы: «доля×коэффициент» через «;», например 30×1; 50×0.7; 20×0.3 (пусто — один режим).", error: true); RefreshDetails(); }
                }, tip: "Вал — на наибольший режим, подшипники — на эквивалентную нагрузку");
                d.Category("Поверхность");
                d.Choice("Шероховатость", new[] { "полирование Ra 0.4", "шлифование Ra 0.8", "чистовое точение Ra 1.6", "точение Ra 3.2", "черновое точение Ra 6.3" },
                    (int)ds.Finish, k => _doc.Edit(x => x.Design.Finish = (SurfaceFinish)k));
                Num(d, "Упрочнение Kv", ds.Hardening, 1, Positive, (x, v) => x.Design.Hardening = v, tip: "1 — нет; ТВЧ, накатка роликами — 1.3…2.5");
                d.Category("Работа и подшипники");
                Num(d, "Частота вращения n, об/мин", ds.Speed, 1, NonNegative, (x, v) => x.Design.Speed = v, tip: "Для ресурса подшипников и резонанса");
                Num(d, "Требуемый ресурс [Lh], ч", ds.RequiredLife, 1, Positive, (x, v) => x.Design.RequiredLife = v);
                Num(d, "Коэффициент нагрузки Kб", ds.BearingLoadFactor, 1, Positive, (x, v) => x.Design.BearingLoadFactor = v, tip: "Спокойная 1.0…1.2, толчки 1.3…1.8");
                Num(d, "Надёжность подшипников, %", ds.BearingReliability, 1, v => v >= 90 && v <= 99 ? null : "от 90 до 99.", (x, v) => x.Design.BearingReliability = v,
                    tip: "90 % — базовый ресурс L10; выше — коэффициент a1 по ГОСТ 18855");
                d.Choice("Условия работы (a23)", new[] { "без поправки (a23 = 1)", "обычные", "хорошие: чистое масло", "плохие: загрязнение, нагрев" },
                    (int)ds.BearingConditions, k => _doc.Edit(x => x.Design.BearingConditions = (BearingConditions)k));
                Num(d, "Запас статической грузоподъёмности [s0]", ds.BearingStaticSafety, 1, Positive, (x, v) => x.Design.BearingStaticSafety = v,
                    tip: "1 — плавная работа, 1.5…2 — удары; P0 считается при перегрузке Kп");
                d.YesNo("Податливость опор", ds.BearingCompliance, v => _doc.Edit(x => x.Design.BearingCompliance = v));
                d.Category("Соединения");
                Num(d, "[σ]см, МПа", ds.AllowableCrush, 1e6, Positive, (x, v) => x.Design.AllowableCrush = v, tip: "Стальная ступица 100…150, чугунная 60…80");
                Num(d, "[τ]ср шпонки, МПа", ds.AllowableKeyShear, 1e6, Positive, (x, v) => x.Design.AllowableKeyShear = v);
                Num(d, "Трение в посадке f", ds.FitFriction, 1, Positive, (x, v) => x.Design.FitFriction = v, tip: "Прессование 0.08, нагрев 0.14");
                Num(d, "Запас сцепления посадки K", ds.FitSafety, 1, Positive, (x, v) => x.Design.FitSafety = v);
                Num(d, "Твёрдость шлицев HRC", ds.SplineHardness, 1, v => v >= 20 && v <= 65 ? null : "от 20 до 65.", (x, v) => x.Design.SplineHardness = v,
                    tip: "Для расчёта шлицев на износ");
                d.Category("Жёсткость");
                Num(d, "[f] / l между опорами", ds.DeflectionRatio, 1, Positive, (x, v) => x.Design.DeflectionRatio = v, tip: "0.0002…0.0003");
                Num(d, "[φ0], °/м", ds.AllowableTwist, Math.PI / 180, Positive, (x, v) => x.Design.AllowableTwist = v, tip: "0.5…1 °/м");
                return "Настройки анализа";

            case KeySolution or KeySolutionInfo:
                SolutionDetails(d);
                return key == KeySolution ? "Решение" : "Информация о решении";

            case KeyChecks:
                return ChecksDetails(d);
            case KeyJointChecks:
                d.Category("Соединения");
                if (r is null) { d.Note(_doc.Error ?? "Расчёт не выполнен.", error: true); return "Шпонки, шлицы, посадки"; }
                foreach (var j in r.Joints) d.Info(j.Name, j.Ok ? "OK" : "не проходит", !j.Ok);
                d.Note("Подробно — таблица внизу; пояснения к каждому соединению — в колонке «Пояснение».");
                return "Шпонки, шлицы, посадки";
            case KeyBearingChecks:
                d.Category("Подшипники");
                if (r is null) { d.Note(_doc.Error ?? "Расчёт не выполнен.", error: true); return "Подшипники"; }
                foreach (var b in r.Bearings)
                    d.Info(b.Name, (double.IsNaN(b.LhAdjusted) ? "" : $"Lh = {b.LhAdjusted:0} ч, ") + (double.IsInfinity(b.S0) ? "" : $"s0 = {b.S0:0.#}, ") + $"θ = {b.Slope * 1e3:0.00} мрад", !(b.LifeOk && b.SlopeOk));
                return "Подшипники";
            case KeyStiffness:
                d.Category("Жёсткость и колебания");
                if (r?.Stiffness is not { } st) { d.Note(_doc.Error ?? "Расчёт не выполнен.", error: true); return "Жёсткость и колебания"; }
                d.Info("Прогиб max, мм", (r.MaxDeflection.W / mm).ToString("0.0000", Culture), !st.DeflectionOk);
                d.Info("φ0, °/м", (st.TwistRate * 180 / Math.PI).ToString("0.000", Culture), !st.TwistOk);
                d.Info("nкр, об/мин", st.CriticalSpeed is { } nc ? nc.ToString("0", Culture) : "— (нет плотности)", !st.CriticalOk);
                d.Info("Опоры", ds.BearingCompliance ? "податливые (жёсткость подшипников)" : "жёсткие");
                return "Жёсткость и колебания";
        }
        d.Note("Выберите пункт дерева.");
        return "—";
    }

    private string StepDetails(DetailsGrid d, int i)
    {
        var s = _doc.Shaft; var st = s.Steps[i];
        bool hasNext = i + 1 < s.Steps.Count;
        d.Category("Область");
        d.Info("От x, мм", (s.StepStart(i) / mm).ToString("0.#", Culture));
        d.Info("До x, мм", ((s.StepStart(i) + st.Length) / mm).ToString("0.#", Culture));
        d.Category("Определение");
        Num(d, "Длина, мм", st.Length, mm, Positive, (x, v) => x.Steps[i].Length = v);
        Num(d, "Диаметр ⌀, мм", st.Diameter, mm, v => v > st.Bore ? null : "должен быть больше отверстия.", (x, v) => x.Steps[i].Diameter = v);
        Num(d, "Отверстие ⌀, мм", st.Bore, mm, v => v >= 0 && v < st.Diameter ? null : "от 0 до диаметра ступени.", (x, v) => x.Steps[i].Bore = v, emptyMeans: "сплошной вал");
        d.Category("Переходы");
        if (hasNext)
        {
            bool sharp = st.FilletRight <= 0 && Math.Abs(s.Steps[i + 1].Diameter - st.Diameter) > 1e-9;
            Num(d, "Галтель r к след. ступени, мм", st.FilletRight, mm, NonNegative, (x, v) => x.Steps[i].FilletRight = v, missing: sharp,
                tip: "Больше радиус — меньше концентрация напряжений");
        }
        Num(d, "Фаска слева, мм", st.ChamferLeft, mm, NonNegative, (x, v) => x.Steps[i].ChamferLeft = v);
        Num(d, "Фаска справа, мм", st.ChamferRight, mm, NonNegative, (x, v) => x.Steps[i].ChamferRight = v);
        d.Actions(("Вставить ступень после", AddStep), ("Удалить", () => DeleteItem(StepPrefix + i)));
        return $"Ступень {i + 1}";
    }

    private string JointDetails(DetailsGrid d, int i)
    {
        var s = _doc.Shaft; var j = s.Joints[i];
        double dmm = s.Length > 0 ? s.DiameterAt(Math.Clamp(j.Start + j.Length / 2, 0, s.Length - 1e-12)) / mm : 0;
        d.Category("Область");
        Num(d, "От x, мм", j.Start, mm, NonNegative, (x, v) => x.Joints[i].Start = v);
        Num(d, "Длина, мм", j.Length, mm, Positive, (x, v) => x.Joints[i].Length = v);
        d.Info("⌀ вала, мм", dmm.ToString("0.#", Culture));
        d.Category("Определение");
        d.Choice("Вид", ShaftNames.JointKinds, (int)j.Kind, k => _doc.Edit(x => x.Joints[i].Kind = (JointKind)k));
        switch (j.Kind)
        {
            case JointKind.Keyway:
            {
                var std = ShaftStandards.Key(dmm);
                Num(d, "Ширина b, мм", j.Width, mm, Positive, (x, v) => x.Joints[i].Width = v, tip: $"ГОСТ 23360 для ⌀{dmm:0}: {std.b}×{std.h}, t1 = {std.t1}");
                Num(d, "Глубина паза t1, мм", j.Depth, mm, Positive, (x, v) => x.Joints[i].Depth = v);
                Num(d, "Высота шпонки h, мм", j.KeyHeight, mm, NonNegative, (x, v) => x.Joints[i].KeyHeight = v, emptyMeans: $"по ГОСТ 23360: {std.h} мм");
                d.Choice("Паз выполнен", ShaftNames.Cutters, (int)j.Cutter, k => _doc.Edit(x => x.Joints[i].Cutter = (KeywayCutter)k));
                d.Choice("Шпонки", new[] { "одна", "две под 180°" }, j.Count >= 2 ? 1 : 0, k => _doc.Edit(x => x.Joints[i].Count = k + 1));
                break;
            }
            case JointKind.StraightSpline or JointKind.InvoluteSpline:
                Num(d, "Высота зуба (D − d)/2, мм", j.Depth, mm, Positive, (x, v) => x.Joints[i].Depth = v);
                d.Field("Число зубьев z", j.Teeth > 0 ? j.Teeth.ToString() : "", t =>
                {
                    if (string.IsNullOrWhiteSpace(t)) _doc.Edit(x => x.Joints[i].Teeth = 0);
                    else if (int.TryParse(t.Trim(), out int z) && z >= 3) _doc.Edit(x => x.Joints[i].Teeth = z);
                    else { ShowMessage("Число зубьев — целое, не меньше 3.", error: true); RefreshDetails(); }
                }, tip: $"Пусто — по ГОСТ: {ShaftStandards.SplineTeeth(j.Kind, dmm)}");
                d.Choice("Соединение", new[] { "неподвижное", "подвижное без нагрузки", "подвижное под нагрузкой" }, (int)j.Mobility,
                    k => _doc.Edit(x => x.Joints[i].Mobility = (SplineMobility)k));
                break;
            case JointKind.PressFit:
                Num(d, "⌀ ступицы наружный, мм", j.HubDiameter, mm, v => v == 0 || v > dmm * mm ? null : "больше диаметра вала.", (x, v) => x.Joints[i].HubDiameter = v,
                    emptyMeans: $"1.6·d = {1.6 * dmm:0.#} мм");
                break;
            case JointKind.RingGroove:
                Num(d, "Ширина канавки, мм", j.Width, mm, Positive, (x, v) => x.Joints[i].Width = v);
                Num(d, "Глубина, мм", j.Depth, mm, Positive, (x, v) => x.Joints[i].Depth = v);
                break;
        }
        d.Field("Примечание", j.Note, t => _doc.Edit(x => x.Joints[i].Note = t.Trim()));
        if (_doc.Result?.Joints.FirstOrDefault(c => c.Index == i) is { } c)
        {
            d.Category("Результаты");
            d.Info("T, Н·м", c.Torque.ToString("0", Culture));
            if (c.Kind != JointKind.PressFit)
            {
                d.Info("σсм / [σ]см, МПа", $"{F(c.Crush / 1e6, "0.0")} / {c.AllowableCrush / 1e6:0}", c.Crush > c.AllowableCrush);
                if (c.Kind == JointKind.Keyway) d.Info("τср / [τ]ср, МПа", $"{F(c.Shear / 1e6, "0.0")} / {c.AllowableShear / 1e6:0}", c.Shear > c.AllowableShear);
                if (c.WearPressure > 0) d.Info("Износ: σ / [σ]изн, МПа", $"{c.WearPressure / 1e6:0.0} / {c.AllowableWear / 1e6:0.0}", c.WearPressure > c.AllowableWear);
            }
            else
            {
                d.Info("p треб., МПа", F(c.Pressure / 1e6, "0.0"));
                d.Info("Посадка", c.Fit is { } ft ? $"{ft.Name} ({ft.Min * 1e6:0}…{ft.Max * 1e6:0} мкм)" : "нет подходящей", c.Fit is null);
            }
            d.Note(c.Detail, error: !c.Ok);
        }
        d.Actions(("Удалить", () => DeleteItem(JointPrefix + i)));
        return ShaftNames.JointKinds[(int)j.Kind];
    }

    private string BearingDetails(DetailsGrid d, int i)
    {
        var s = _doc.Shaft; var b = s.Bearings[i];
        d.Category("Область");
        Num(d, "Положение x, мм", b.X, mm, v => v >= 0 && v <= s.Length ? null : "в пределах вала.", (x, v) => x.Bearings[i].X = v);
        d.YesNo("Осевая (фиксирующая)", b.Axial, v => _doc.Edit(x => { for (int k = 0; k < x.Bearings.Count; k++) x.Bearings[k].Axial = v && k == i; }));
        d.Category("Подшипник");
        var catalog = ShaftNames.Catalog().Prepend("— не из каталога —").ToList();
        int ci = ShaftNames.CatalogSizes.ToList().FindIndex(z => z.Designation == b.Designation);
        d.Choice("Из каталога", catalog, ci + 1, k =>
        {
            if (k == 0) return;
            var size = ShaftNames.CatalogSizes[k - 1];
            _doc.Edit(x => { var q = x.Bearings[i]; q.Designation = size.Designation; q.Kind = size.Kind; q.C = size.C; q.C0 = size.C0; q.E = size.E; q.Y = size.Y; });
        });
        d.Field("Обозначение", b.Designation, t => _doc.Edit(x => x.Bearings[i].Designation = t.Trim()));
        d.Choice("Тип", ShaftNames.BearingKinds, (int)b.Kind, k => _doc.Edit(x => x.Bearings[i].Kind = (BearingKind)k));
        Num(d, "C, кН", b.C, 1e3, NonNegative, (x, v) => x.Bearings[i].C = v, missing: b.C <= 0, tip: "Динамическая грузоподъёмность — для ресурса");
        Num(d, "C0, кН", b.C0, 1e3, NonNegative, (x, v) => x.Bearings[i].C0 = v);
        if (b.Kind == BearingKind.TaperedRoller)
        {
            Num(d, "e", b.E, 1, NonNegative, (x, v) => x.Bearings[i].E = v, emptyMeans: "0.37");
            Num(d, "Y", b.Y, 1, NonNegative, (x, v) => x.Bearings[i].Y = v, emptyMeans: "1.6");
        }
        d.Category("Податливость");
        double est = ShaftStandards.RadialStiffness(b, Math.Max(1, _doc.Result?.Bearings.FirstOrDefault(q => q.Index == i)?.Fr ?? 1000), s.DiameterAt(Math.Clamp(b.X, 0, s.Length - 1e-12)));
        Num(d, "Радиальная жёсткость, Н/мкм", b.Stiffness, 1e6, NonNegative, (x, v) => x.Bearings[i].Stiffness = v,
            emptyMeans: $"оценка по Пальмгрену ≈ {est / 1e6:0} Н/мкм");
        d.Field("Примечание", b.Note, t => _doc.Edit(x => x.Bearings[i].Note = t.Trim()));
        if (_doc.Result?.Bearings.FirstOrDefault(q => q.Index == i) is { } c && _doc.Result.Reactions.Count > i)
        {
            var re = _doc.Result.Reactions[i];
            d.Category("Результаты");
            d.Info("Rв / Rг, Н", $"{re.Rv:0} / {re.Rh:0}");
            d.Info("Fr / Fa, Н", $"{c.Fr:0} / {c.Fa:0}");
            d.Info("P, Н", c.P.ToString("0", Culture));
            d.Info("Lh / [Lh], ч", double.IsNaN(c.Lh) ? "— (нет C или n)" : $"{c.Lh:0} / {c.RequiredLh:0}", !c.LifeOk);
            if (c.A1 != 1 || c.A23 != 1) d.Info("Lnah = a1·a23·Lh, ч", double.IsNaN(c.LhAdjusted) ? "—" : $"{c.LhAdjusted:0} (a1 = {c.A1:0.##}, a23 = {c.A23:0.##})", !c.LifeOk);
            d.Info("P0 / s0 = C0/P0", double.IsInfinity(c.S0) ? "— (нет C0)" : $"{c.P0:0} Н / {c.S0:0.##} (≥ {c.RequiredS0:0.##})", !c.StaticOk);
            d.Info("Посадки колец", $"вал {c.ShaftFit}, корпус {c.HousingFit}");
            d.Info("θ / [θ], мрад", $"{c.Slope * 1e3:0.00} / {c.AllowableSlope * 1e3:0.0}", !c.SlopeOk);
            if (c.Note.Length > 0) d.Note(c.Note);
        }
        d.Actions(("Удалить", () => DeleteItem(BearingPrefix + i)));
        return $"Опора {ShaftNames.Bearing(i)}";
    }

    private string LoadDetails(DetailsGrid d, int i)
    {
        var s = _doc.Shaft; var l = s.Loads[i];
        d.Category("Область");
        Num(d, "Положение x, мм", l.X, mm, v => v >= 0 && v <= s.Length ? null : "в пределах вала.", (x, v) => x.Loads[i].X = v);
        d.Category("Силы, Н");
        Num(d, "Fв (вертикальная, вниз −)", l.Fv, 1, Any, (x, v) => x.Loads[i].Fv = v);
        Num(d, "Fг (горизонтальная)", l.Fh, 1, Any, (x, v) => x.Loads[i].Fh = v);
        Num(d, "Fa (осевая, вправо +)", l.Fa, 1, Any, (x, v) => x.Loads[i].Fa = v);
        d.Category("Моменты, Н·м");
        Num(d, "Mв", l.Mv, 1, Any, (x, v) => x.Loads[i].Mv = v);
        Num(d, "Mг", l.Mh, 1, Any, (x, v) => x.Loads[i].Mh = v);
        Num(d, "T (подводимый +)", l.T, 1, Any, (x, v) => x.Loads[i].T = v, tip: "Сумма T по валу должна быть равна нулю");
        d.Category("Деталь");
        Num(d, "Масса, кг", l.Mass, 1, NonNegative, (x, v) => x.Loads[i].Mass = v, emptyMeans: "не учитывать", tip: "Для критической частоты");
        Num(d, "Модуль m, мм", l.Module, mm, NonNegative, (x, v) => x.Loads[i].Module = v, emptyMeans: "не колесо", tip: "Прогиб под колесом ≤ 0.01·m");
        d.Field("Примечание", l.Note, t => _doc.Edit(x => x.Loads[i].Note = t.Trim()));
        d.Actions(("Удалить", () => DeleteItem(LoadPrefix + i)));
        return LoadName(l, i);
    }

    private string DiagramDetails(DetailsGrid d, string key)
    {
        var r = _doc.Result;
        string name = TreeText(key);
        d.Category("Определение");
        d.Info("Величина", name);
        if (r is null) { d.Note(_doc.Error ?? "Расчёт не выполнен.", error: true); return name; }
        d.Category("Результаты");
        var dg = Enum.Parse<ShaftDiagram>(key[DiagramPrefix.Length..]);
        Func<ShaftStation, double> f = dg switch
        {
            ShaftDiagram.Mv => x => x.Mv, ShaftDiagram.Mh => x => x.Mh, ShaftDiagram.M => x => x.M, ShaftDiagram.T => x => x.T,
            ShaftDiagram.Stress => x => ShaftView.NominalStress(x, _doc.Shaft) / 1e6, ShaftDiagram.Deflection => x => x.W / mm, _ => x => x.Phi * 180 / Math.PI,
        };
        string unit = dg switch { ShaftDiagram.Stress => "МПа", ShaftDiagram.Deflection => "мм", ShaftDiagram.Twist => "°", _ => "Н·м" };
        var max = r.Stations.MaxBy(f)!; var min = r.Stations.MinBy(f)!;
        d.Info($"Максимум, {unit}", $"{f(max).ToString("0.###", Culture)} (x = {max.X / mm:0} мм)");
        d.Info($"Минимум, {unit}", $"{f(min).ToString("0.###", Culture)} (x = {min.X / mm:0} мм)");
        return name;
    }

    private void SolutionDetails(DetailsGrid d)
    {
        var s = _doc.Shaft; var r = _doc.Result;
        d.Category("Состояние");
        if (r is null) { d.Info("Расчёт", "не выполнен", true); d.Note(_doc.Error ?? "", error: true); return; }
        var failed = Failed(r).ToList();
        d.Info("Итог", failed.Count == 0 ? "все проверки пройдены" : "не пройдено: " + string.Join(", ", failed), failed.Count > 0);
        if (r.LoadFactor != 1 || r.PeakFactor != 1 || s.Design.Modes.Count > 0)
            d.Info("Нагрузки", $"× {r.LoadFactor:0.##} (наибольший режим), статика × Kп = {r.PeakFactor:0.##}");
        d.Category("Статическая прочность");
        var worst = r.Sections.MaxBy(c => c.SigmaEq);
        d.Info("σэкв max, МПа", worst is null ? "—" : $"{worst.SigmaEq / 1e6:0.0} ({worst.Name})", !r.StaticOk);
        d.Info("[σ], МПа", (r.AllowableStress / 1e6).ToString("0", Culture));
        d.Category("Выносливость");
        d.Info("S min / [S]", r.Critical is null ? "—" : $"{r.Critical.S:0.00} / {r.RequiredFatigueSafety:0.0#}", !r.FatigueOk);
        if (r.Critical is { } cr) d.Info("Опасное сечение", $"{cr.Name}, x = {cr.X / mm:0.#} мм");
        d.Info("σ−1 / τ−1, МПа", $"{r.SigmaMinus1 / 1e6:0} / {r.TauMinus1 / 1e6:0}");
        foreach (var w in r.Warnings) d.Note("⚠ " + w);
    }

    private string ChecksDetails(DetailsGrid d)
    {
        var r = _doc.Result; var s = _doc.Shaft;
        if (r is null) { d.Note(_doc.Error ?? "Расчёт не выполнен.", error: true); return "Проверка сечений"; }
        if (ChecksGrid.SelectedItem is SectionCheckRow row && r.Sections.FirstOrDefault(c => Math.Abs(c.X - row.XValue) < 1e-7 && c.Name == row.Name) is { } c)
        {
            static double Z(double v) => Math.Abs(v) < 0.05 ? 0 : v;
            d.Category("Сечение");
            d.Info("Место", $"{c.Name}, x = {c.X / mm:0.#} мм, ⌀{c.D / mm:0.#}");
            d.Info("W / Wp, мм³", $"{c.W / 1e-9:0} / {c.Wp / 1e-9:0}");
            d.Category("Нагрузки");
            d.Info("M / T, Н·м", $"{Z(c.M):0.0} / {Z(c.T):0.0}");
            d.Info("N, Н", $"{Z(c.N):0}");
            d.Category("Статика");
            d.Info("σи / τ, МПа", $"{c.SigmaBend / 1e6:0.0} / {c.Tau / 1e6:0.0}");
            d.Info("σэкв, МПа", $"{c.SigmaEq / 1e6:0.0}", c.SigmaEq > r.AllowableStress);
            d.Info("nт", F(c.StaticSafety, "0.0"));
            d.Category("Выносливость");
            if (c.AlphaSigma is { } a) d.Info("Теоретический ασ", $"{a:0.00}");
            d.Info("Kσ / Kτ", $"{c.KSigma:0.00} / {c.KTau:0.00}" + (c.KIncludesSize ? " (с масштабом)" : ""));
            if (!c.KIncludesSize) d.Info("Масштаб Kd", $"{c.Kd:0.00}");
            d.Info("KFσ / KFτ", $"{c.KFSigma:0.00} / {c.KFTau:0.00}");
            d.Info("KσD / KτD", $"{c.KSigmaD:0.00} / {c.KTauD:0.00}");
            d.Info("Sσ / Sτ / S", $"{F(c.SSigma, "0.00")} / {F(c.STau, "0.00")} / {F(c.S, "0.00")}", c.S < r.RequiredFatigueSafety);
            d.Note(c.Basis);
            if (c.Kind == ShaftSectionKind.Fillet)
                d.Note("Снизить концентрацию: больше радиус галтели, меньше перепад диаметров, поднутрение.");
            return c.Name;
        }
        d.Category("Итог");
        d.Info("Статическая прочность", r.StaticOk ? "OK" : "не обеспечена", !r.StaticOk);
        d.Info("Выносливость", r.FatigueOk ? "OK" : "не обеспечена", !r.FatigueOk);
        d.Note("Выберите сечение в таблице внизу или щёлкните по чертежу.");
        return "Проверка сечений";
    }
}
