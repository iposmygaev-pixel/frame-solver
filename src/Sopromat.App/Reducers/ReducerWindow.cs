using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Sopromat.App.Outline;
using Sopromat.App.Shafts;
using Sopromat.Core.Machine;
using Sopromat.Core.Reducers;
using Sopromat.Core.Shafts;
using Sopromat.Project;
using static Sopromat.App.Editor.Units;
using static Sopromat.App.RibbonKit;

namespace Sopromat.App.Reducers;

/// <summary>
/// Модуль «Редуктор»: кинематика, ступени-передачи (цилиндрические, конические, червячные) и валы одного редуктора. Силы зацепления, моменты и консольные
/// силы муфт передаются на валы автоматически; каждый вал проверяется полностью (прочность, выносливость,
/// подшипники, соединения, жёсткость). Слева — дерево как в Ansys и «Подробности», в центре — развёрнутая схема
/// в масштабе или чертёж выбранного вала с эпюрами.
/// </summary>
public sealed class ReducerWindow : Window
{
    private const double mm = 1e-3;
    private readonly ReducerDocument _doc;
    internal ReducerScheme Scheme { get; } = new();
    internal ShaftView ShaftView { get; } = new() { IsVisible = false };
    internal TreeView ModelTree { get; } = new();
    internal ScrollViewer DetailsPanel { get; } = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    internal TextBlock DetailsCaption { get; } = new() { Text = "Подробности", TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TabControl _ribbon = new() { Classes = { "ribbon" } };
    private OutlineTree _outline = null!;
    private Button _undo = null!, _redo = null!;
    private bool _updating;
    private bool _forceClose;

    internal const string KeyRoot = "reducer", KeyInput = "input", KeySolution = "solution", KeyKinematics = "kinematics",
        StagePrefix = "stage:", ShaftPrefix = "shaft:", GearResultPrefix = "gearres:", ShaftResultPrefix = "shaftres:", KeyTorsion = "torsion";

    public ReducerDocument Document => _doc;
    internal OutlineTree Outline => _outline;
    internal string TreeText(string key) => _outline.Text(key);

    public ReducerWindow(Reducer? reducer = null)
    {
        _doc = new ReducerDocument(reducer);
        Title = "Редуктор — Sopromat";
        Width = 1400; Height = 880; MinWidth = 900; MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        AppIcon.Apply(this);
        Scheme.Document = _doc;
        Scheme.Clicked += key => _outline.Select(key, silent: false);
        BuildRibbon();
        Content = Layout();
        _outline = new OutlineTree(ModelTree);
        _outline.Selected += _ => { if (!_updating) OnSelected(); };
        _outline.Activated += key => { if (Index(key, ShaftPrefix) is int i and >= 0) OpenShaft(i); };
        _outline.MenuFor = Menu;
        _doc.Changed += Refresh;
        _doc.Failed += m => ShowMessage(m, error: true);
        Refresh();
        _outline.Select(KeyRoot);
        OnSelected();
    }

    private static int Index(string key, string prefix) => key.StartsWith(prefix) && int.TryParse(key[prefix.Length..], out int i) ? i : -1;

    // ================= Раскладка и лента =================

    private Control Layout()
    {
        Border Bar(Control c, Thickness t, string bg) => new()
        {
            Child = c, BorderThickness = t,
            [!Border.BackgroundProperty] = this.GetResourceObservable(bg).ToBinding(),
            [!Border.BorderBrushProperty] = this.GetResourceObservable("FrameBorder").ToBinding(),
        };
        var ribbon = Bar(_ribbon, new Thickness(0, 0, 0, 1), "ToolbarBackground");
        DockPanel.SetDock(ribbon, Dock.Top);
        var status = Bar(_status, new Thickness(0, 1, 0, 0), "StatusBackground");
        status.Padding = new Thickness(6, 2); status.MinHeight = 22;
        DockPanel.SetDock(status, Dock.Bottom);

        Border Caption(Control text) => new() { Classes = { "caption" }, Child = text };
        var tc = Caption(new TextBlock { Text = "Дерево редуктора" }); DockPanel.SetDock(tc, Dock.Top);
        var dc = Caption(DetailsCaption); DockPanel.SetDock(dc, Dock.Top);
        var left = new Grid { RowDefinitions = new RowDefinitions("*,5,360"), [!Panel.BackgroundProperty] = this.GetResourceObservable("PanelBackground").ToBinding() };
        left.Children.Add(new DockPanel { Children = { tc, ModelTree } });
        var ls = new GridSplitter { ResizeDirection = GridResizeDirection.Rows, [!TemplatedControl.BackgroundProperty] = this.GetResourceObservable("FrameBorder").ToBinding() };
        Grid.SetRow(ls, 1); left.Children.Add(ls);
        var det = new DockPanel { Children = { dc, DetailsPanel } };
        Grid.SetRow(det, 2); left.Children.Add(det);

        var center = new Panel { Children = { Scheme, ShaftView } };
        var main = new Grid { ColumnDefinitions = new ColumnDefinitions("340,5,*") };
        main.Children.Add(left);
        var vs = new GridSplitter { ResizeDirection = GridResizeDirection.Columns, [!TemplatedControl.BackgroundProperty] = this.GetResourceObservable("FrameBorder").ToBinding() };
        Grid.SetColumn(vs, 1); main.Children.Add(vs);
        var cb = new Border { Child = center, BorderThickness = new Thickness(1, 0, 0, 0), [!Border.BorderBrushProperty] = this.GetResourceObservable("FrameBorder").ToBinding() };
        Grid.SetColumn(cb, 2); main.Children.Add(cb);
        return new DockPanel { Children = { ribbon, status, main } };
    }

    private void BuildRibbon()
    {
        _ribbon.ItemsSource = new[]
        {
            Tab("Файл", null,
                Group("Редуктор",
                    Large("Одноступенчатый", Icons.New, () => _ = New(1), tip: "Новый одноступенчатый цилиндрический редуктор"),
                    Large("Двухступенчатый", Icons.New, () => _ = New(2), tip: "Новый двухступенчатый цилиндрический редуктор"),
                    Large("Коническо-цилиндрический", Icons.New, () => _ = NewKind(StageKind.Bevel), tip: "Коническая быстроходная и цилиндрическая тихоходная ступени"),
                    Large("Червячный", Icons.New, () => _ = NewKind(StageKind.Worm), tip: "Одноступенчатый червячный редуктор"),
                    Large("Открыть", Icons.Open, () => _ = OpenFile(), "Ctrl+O", "Открыть редуктор (*.reducer.json)"),
                    Large("Сохранить", Icons.Save, () => _ = Save(false), "Ctrl+S"),
                    Large("Сохранить как", Icons.SaveAs, () => _ = Save(true))),
                Group("Документы",
                    Large("Пояснительная записка", Icons.Report, () => _ = ExportNote(), tip: "Пояснительная записка PDF по ГОСТ 2.105: кинематика, передачи, валы, подшипники, соединения")),
                Group("Окно", Large("Закрыть", Icons.Exit, Close))),
            Tab("Редуктор", null,
                Group("Правка",
                    _undo = Large("Отменить", Icons.Undo, _doc.Undo, "Ctrl+Z"),
                    _redo = Large("Повторить", Icons.Redo, _doc.Redo, "Ctrl+Y")),
                Group("Ступени",
                    Large("Добавить ступень", Icons.Gear, AddStage, tip: "Ещё одна цилиндрическая ступень (до трёх); валы пересоздаются"),
                    Large("Убрать ступень", Icons.Delete, RemoveStage, tip: "Убрать последнюю ступень; валы пересоздаются")),
                Group("Валы",
                    Large("Пересоздать валы", Icons.ShaftModule, RecreateShafts, tip: "Валы заново по моментам и размерам колёс: ступени, подшипники, шпонки"),
                    Large("Подобрать диаметры", Icons.SelectProfile, DesignAll, tip: "Проектировочный расчёт диаметров всех валов по нагрузкам от передач"))),
        };
        _ribbon.SelectedIndex = 1;
    }

    // ================= Дерево =================

    private void SyncTree()
    {
        var r = _doc.Reducer; var res = _doc.Result;
        var ok = OutlineStatus.Ok;
        OutlineStatus Res(bool good) => res is null ? (_doc.Error is null ? OutlineStatus.Undefined : OutlineStatus.Error) : good ? ok : OutlineStatus.Error;
        var children = new List<OutlineNode>
        {
            new(KeyInput, "Кинематика и нагрузка", Icons.TreeSettings, Status: ok,
                Tip: $"T1 = {r.T1:0.#} Н·м, n1 = {r.N1:0.#} об/мин, Lh = {r.Life:0} ч"),
        };
        for (int k = 0; k < r.Stages.Count; k++)
        {
            var g = res?.Gears.ElementAtOrDefault(k);
            children.Add(new(StagePrefix + k, $"Ступень {k + 1}: " + r.Stages[k].Kind switch
                {
                    StageKind.Bevel => "коническая", StageKind.Worm => "червячная",
                    _ => r.Stages[k].Beta > 0 ? "цилиндрическая косозубая" : "цилиндрическая",
                } + $", u = {r.Stages[k].U:0.##}",
                Icons.Gear, Status: g is null ? Res(false) : g.Ok ? ok : OutlineStatus.Error,
                Tip: g is null ? null : $"aw = {g.Aw:0.#} мм, m = {g.Module}, z = {g.Z1}/{g.Z2}"));
        }
        for (int i = 0; i < r.Shafts.Count; i++)
            children.Add(new(ShaftPrefix + i, $"Вал {i + 1} — {r.Shafts[i].Name}", Icons.ShaftModule,
                Status: res?.Shafts.ElementAtOrDefault(i) is { } sr ? (sr.AllOk ? ok : OutlineStatus.Error) : Res(false),
                Tip: res?.ShaftErrors.ElementAtOrDefault(i)));
        var sol = new List<OutlineNode> { new(KeyKinematics, "Кинематика", Icons.TreeInfo, Status: Res(true)) };
        for (int k = 0; k < r.Stages.Count; k++)
            sol.Add(new(GearResultPrefix + k, $"Передача {k + 1}", Icons.Gear, Status: res?.Gears.ElementAtOrDefault(k) is { } g ? (g.Ok ? ok : OutlineStatus.Error) : Res(false)));
        for (int i = 0; i < r.Shafts.Count; i++)
            sol.Add(new(ShaftResultPrefix + i, $"Вал {i + 1}: проверки", Icons.Strength,
                Status: res?.Shafts.ElementAtOrDefault(i) is { } sr ? (sr.AllOk ? ok : OutlineStatus.Error) : Res(false)));
        sol.Add(new(KeyTorsion, "Крутильные колебания", Icons.Buckling,
            Status: res?.Torsion is { } tr ? (tr.Ok ? ok : OutlineStatus.Error) : Res(false), Tip: res?.TorsionError));
        children.Add(new(KeySolution, "Решение", Icons.TreeSolution, sol, Res(res?.AllOk == true), Expanded: true));
        _outline.Sync(new[] { new OutlineNode(KeyRoot, $"Редуктор «{r.Name}» — {_doc.Title}", Icons.Gear, children, Expanded: true) });
    }

    private IEnumerable<object> Menu(string key)
    {
        MenuItem M(string h, Action a) { var m = new MenuItem { Header = h }; m.Click += (_, _) => a(); return m; }
        if (Index(key, ShaftPrefix) is int i and >= 0)
            return new object[] { M("Открыть в модуле «Вал»…", () => OpenShaft(i)), M("Подобрать диаметры", () => DesignShaft(i)) };
        if (key.StartsWith(StagePrefix) || key == KeyRoot) return new object[] { M("Добавить ступень", AddStage), M("Убрать последнюю ступень", RemoveStage) };
        return Array.Empty<object>();
    }

    private void OnSelected()
    {
        string key = _outline.SelectedKey ?? KeyRoot;
        int shaft = Math.Max(Index(key, ShaftPrefix), Index(key, ShaftResultPrefix));
        if (shaft >= 0 && _doc.Result is { } res && shaft < res.LoadedShafts.Count)
        {
            // Чертёж вала с эпюрами — по валу с нагрузками от передач.
            ShaftView.Document = new ShaftDocument(res.LoadedShafts[shaft]);
            ShaftView.IsVisible = true; Scheme.IsVisible = false;
        }
        else
        {
            ShaftView.IsVisible = false; Scheme.IsVisible = true;
            Scheme.Selected = key.StartsWith(StagePrefix) ? key : key.StartsWith(GearResultPrefix) ? StagePrefix + key[GearResultPrefix.Length..] : null;
            Scheme.InvalidateVisual();
        }
        RefreshDetails();
    }

    private void Refresh()
    {
        _updating = true;
        try
        {
            Title = $"{_doc.Title} — модуль «Редуктор» — Sopromat";
            SyncTree();
            _undo.IsEnabled = _doc.CanUndo; _redo.IsEnabled = _doc.CanRedo;
        }
        finally { _updating = false; }
        var res = _doc.Result;
        _status.Text = _doc.Error is { } e ? "⚠ " + e
            : res is null ? "" : $"u = {res.TotalRatio:0.###}, η = {res.Efficiency:0.###}, Tвых = {res.Kinematics[^1].T:0.#} Н·м, nвых = {res.Kinematics[^1].N:0.#} об/мин. " +
                                 (res.AllOk ? "Все проверки пройдены." : "Есть непройденные проверки — см. дерево.");
        _status.Foreground = _doc.Error is not null || res is { AllOk: false } ? Palette.Error : Palette.Ok;
        OnSelected();
        Scheme.InvalidateVisual();
    }

    private void ShowMessage(string text, bool error = false)
    {
        _status.Text = text;
        _status.Foreground = error ? Palette.Error : Palette.Text;
    }

    // ================= Подробности =================

    private void RefreshDetails()
    {
        if ((FocusManager?.GetFocusedElement() as Visual)?.FindAncestorOfType<ScrollViewer>() == DetailsPanel) return;
        var d = new DetailsGrid();
        string title = BuildDetails(d, _outline.SelectedKey ?? KeyRoot);
        DetailsCaption.Text = $"Подробности «{title}»";
        DetailsPanel.Content = d.Root;
    }

    private void Num(DetailsGrid d, string label, double value, Func<double, string?> check, Action<Reducer, double> apply, string? emptyMeans = null, string? tip = null, double scale = 1)
    {
        d.Field(label, emptyMeans is not null && value == 0 ? "" : (value / scale).ToString("0.####", Culture), t =>
        {
            double v;
            if (emptyMeans is not null && string.IsNullOrWhiteSpace(t)) v = 0;
            else if (!TryParse(t, out v)) { ShowMessage($"«{label}»: неверное число «{t}».", error: true); RefreshDetails(); return; }
            if (check(v * scale) is { } err) { ShowMessage($"«{label}»: {err}", error: true); RefreshDetails(); return; }
            _doc.Edit(r => apply(r, v * scale));
        }, tip: tip ?? (emptyMeans is null ? null : "Пусто — " + emptyMeans));
    }

    private static string? Positive(double v) => v > 0 ? null : "должно быть положительным.";

    private string BuildDetails(DetailsGrid d, string key)
    {
        var r = _doc.Reducer; var res = _doc.Result;
        int i;
        if ((i = Index(key, StagePrefix)) >= 0 && i < r.Stages.Count) return StageDetails(d, i);
        if ((i = Index(key, ShaftPrefix)) >= 0 && i < r.Shafts.Count) return ShaftDetails(d, i);
        if ((i = Index(key, GearResultPrefix)) >= 0) return GearResultDetails(d, i);
        if ((i = Index(key, ShaftResultPrefix)) >= 0) return ShaftResultDetails(d, i);
        if (key == KeyTorsion) return TorsionDetails(d);
        switch (key)
        {
            case KeyRoot:
                d.Category("Определение");
                d.Field("Название", r.Name, t => { if (!string.IsNullOrWhiteSpace(t)) _doc.Edit(x => x.Name = t.Trim()); });
                d.Info("Ступени", string.Join(" + ", r.Stages.Select(x => x.Kind switch { StageKind.Bevel => "коническая", StageKind.Worm => "червячная", _ => "цилиндрическая" })));
                if (res is not null)
                {
                    d.Category("Итог");
                    d.Info("Передаточное число", res.TotalRatio.ToString("0.###", Culture));
                    d.Info("КПД", res.Efficiency.ToString("0.###", Culture));
                    d.Info("Выход: T, Н·м / n, об/мин", $"{res.Kinematics[^1].T:0.#} / {res.Kinematics[^1].N:0.#}");
                    d.Info("Проверки", res.AllOk ? "все пройдены" : "есть непройденные", !res.AllOk);
                }
                else d.Note(_doc.Error ?? "", error: true);
                d.Actions(("Пояснительная записка…", () => _ = ExportNote()), ("Пересоздать валы", RecreateShafts));
                return $"Редуктор «{r.Name}»";
            case KeyInput:
                d.Category("Вход");
                Num(d, "Момент T1, Н·м", r.T1, Positive, (x, v) => x.T1 = v);
                Num(d, "Частота n1, об/мин", r.N1, Positive, (x, v) => x.N1 = v);
                d.Category("Работа");
                Num(d, "Ресурс Lh, ч", r.Life, Positive, (x, v) => x.Life = v);
                Num(d, "Коэффициент KA", r.KA, v => v >= 1 ? null : "не меньше 1.", (x, v) => x.KA = v, tip: "Внешняя динамическая нагрузка: электродвигатель 1, ДВС 1.25…1.5");
                Num(d, "КПД ступени", r.StageEfficiency, v => v > 0.5 && v <= 1 ? null : "от 0.5 до 1.", (x, v) => x.StageEfficiency = v, tip: "Зацепление и пара подшипников: 0.96…0.98");
                d.Category("Концы валов");
                d.YesNo("Вход — муфта", r.InputCoupling, v => _doc.Edit(x => x.InputCoupling = v));
                Num(d, "Вход: положение, мм", r.InputX, v => v >= 0 ? null : "не отрицательно.", (x, v) => x.InputX = v, scale: mm);
                d.YesNo("Выход — муфта", r.OutputCoupling, v => _doc.Edit(x => x.OutputCoupling = v));
                Num(d, "Выход: положение, мм", r.OutputX, v => v >= 0 ? null : "не отрицательно.", (x, v) => x.OutputX = v, scale: mm);
                d.Note("Муфта даёт консольную силу от несоосности (ГОСТ 16162): 50·√T на быстроходном, 125·√T на тихоходном валу. Шкив или звёздочку задайте нагрузкой в модуле «Вал».");
                d.Category("Крутильные колебания");
                Num(d, "J двигателя, кг·м²", r.MotorInertia, Positive, (x, v) => x.MotorInertia = v, tip: "Ротор асинхронного двигателя 4 кВт — около 0.01…0.02");
                Num(d, "J приводимой машины, кг·м²", r.LoadInertia, Positive, (x, v) => x.LoadInertia = v, tip: "Приведено к выходному валу редуктора");
                Num(d, "Жёсткость входной муфты, Н·м/рад", r.InputCouplingStiffness, v => v >= 0 ? null : "не отрицательна.", (x, v) => x.InputCouplingStiffness = v,
                    emptyMeans: "жёсткая", tip: "Упругая втулочно-пальцевая — 10³…10⁴");
                Num(d, "Жёсткость выходной муфты, Н·м/рад", r.OutputCouplingStiffness, v => v >= 0 ? null : "не отрицательна.", (x, v) => x.OutputCouplingStiffness = v, emptyMeans: "жёсткая");
                return "Кинематика и нагрузка";
            case KeySolution or KeyKinematics:
                d.Category("Кинематика");
                if (res is null) { d.Note(_doc.Error ?? "Расчёт не выполнен.", error: true); return "Кинематика"; }
                foreach (var k in res.Kinematics)
                    d.Info($"Вал {k.Index + 1}", $"T = {k.T:0.#} Н·м, n = {k.N:0.#} об/мин, P = {k.Power / 1e3:0.##} кВт");
                d.Info("u общее / КПД", $"{res.TotalRatio:0.###} / {res.Efficiency:0.###}");
                d.Category("Проверки");
                d.Info("Передачи", res.GearsOk ? "OK" : "не проходят", !res.GearsOk);
                d.Info("Валы", res.ShaftsOk ? "OK" : "не проходят", !res.ShaftsOk);
                d.Info("Крутильные колебания", res.TorsionOk ? "резонансов нет" : "резонанс", !res.TorsionOk);
                return key == KeySolution ? "Решение" : "Кинематика";
        }
        return "—";
    }

    private static readonly string[] Treatments = { "улучшение", "объёмная закалка", "закалка ТВЧ", "цементация" };

    private static readonly string[] StageKinds = { "цилиндрическая", "коническая прямозубая", "червячная" };
    private static readonly string[] WormMaterials = { "оловянная бронза БрО10Ф1", "безоловянная бронза БрА9Ж3Л", "чугун СЧ15" };

    private string StageDetails(DetailsGrid d, int k)
    {
        var st = _doc.Reducer.Stages[k];
        ReducerStage S(Reducer r) => r.Stages[k];
        d.Category("Определение");
        d.Choice("Вид передачи", StageKinds, (int)st.Kind, i => _doc.Edit(r =>
        {
            var kind = (StageKind)i;
            S(r).Kind = kind; S(r).Module = 0; S(r).Z1 = S(r).Z2 = 0; S(r).Width = 0; S(r).X1 = S(r).X2 = 0;
            S(r).U = kind switch { StageKind.Worm => Math.Max(S(r).U, 16), StageKind.Bevel => Math.Min(S(r).U, 3.15), _ => Math.Min(S(r).U, 5) };
            if (kind == StageKind.Bevel && k == 0) S(r).Placement = GearPlacement.Cantilever;
            ReducerAnalysis.CreateShafts(r);   // компоновка валов зависит от вида передачи
        }));
        var (uMin, uMax) = st.Kind switch { StageKind.Worm => (8.0, 80.0), StageKind.Bevel => (1.0, 6.3), _ => (1.0, 8.0) };
        Num(d, "Передаточное число u", st.U, v => v >= uMin && v <= uMax ? null : $"от {uMin} до {uMax}.", (r, v) => S(r).U = v);
        if (st.Kind == StageKind.Cylindrical)
        {
            Num(d, "Угол наклона β, °", st.Beta, v => v >= 0 && v <= 25 ? null : "от 0 до 25.", (r, v) => S(r).Beta = v, tip: "0 — прямозубая; косозубая 8…18°");
            Num(d, "ψba = b/aw", st.PsiBa, v => v >= 0.1 && v <= 0.8 ? null : "от 0.1 до 0.8.", (r, v) => S(r).PsiBa = v);
        }
        if (st.Kind == StageKind.Bevel) Num(d, "Kbe = b/Re", st.Kbe, v => v >= 0.2 && v <= 0.35 ? null : "от 0.2 до 0.35.", (r, v) => S(r).Kbe = v);
        if (st.Kind != StageKind.Worm)
            d.Choice("Расположение колёс", new[] { "симметрично", "несимметрично", "консольно" }, (int)st.Placement, i => _doc.Edit(r => S(r).Placement = (GearPlacement)i));
        d.Choice(st.Kind == StageKind.Worm ? "Осевая сила на червяке" : "Осевая сила на шестерне", new[] { "вправо (+x)", "влево (−x)" }, st.AxialSign >= 0 ? 0 : 1,
            i => _doc.Edit(r => S(r).AxialSign = i == 0 ? 1 : -1));
        d.Category("Материалы");
        if (st.Kind == StageKind.Worm)
        {
            d.Info("Червяк", "сталь, закалка HRC ≥ 45, шлифование");
            d.Choice("Венец колеса", WormMaterials, (int)st.WormMaterial, i => _doc.Edit(r => S(r).WormMaterial = (WormWheelMaterial)i));
            d.Choice("q", WormGears.Qs.Select(x => x.ToString(Culture)).ToArray(), Math.Max(0, Array.IndexOf(WormGears.Qs, st.Q)), i => _doc.Edit(r => S(r).Q = WormGears.Qs[i]));
        }
        else
        {
            d.Choice("Шестерня: обработка", Treatments, (int)st.Pinion.Treatment, i => _doc.Edit(r => S(r).Pinion = S(r).Pinion with { Treatment = (GearTreatment)i, Hardness = i == 0 ? 280 : 50 }));
            Num(d, "Шестерня: твёрдость", st.Pinion.Hardness, Positive, (r, v) => S(r).Pinion = S(r).Pinion with { Hardness = v }, tip: "HB для улучшения, HRC для закалки");
            d.Choice("Колесо: обработка", Treatments, (int)st.Wheel.Treatment, i => _doc.Edit(r => S(r).Wheel = S(r).Wheel with { Treatment = (GearTreatment)i, Hardness = i == 0 ? 250 : 48 }));
            Num(d, "Колесо: твёрдость", st.Wheel.Hardness, Positive, (r, v) => S(r).Wheel = S(r).Wheel with { Hardness = v });
        }
        d.Category("Геометрия (пусто — подобрать)");
        Num(d, st.Kind == StageKind.Bevel ? "Внешний модуль me, мм" : "Модуль m, мм", st.Module, v => v >= 0 ? null : "не отрицателен.", (r, v) => S(r).Module = v, emptyMeans: "подобрать");
        Num(d, st.Kind == StageKind.Worm ? "z1 (заходность)" : "z1", st.Z1, v => v >= 0 ? null : "не отрицательно.", (r, v) => S(r).Z1 = (int)Math.Round(v), emptyMeans: "подобрать");
        Num(d, "z2", st.Z2, v => v >= 0 ? null : "не отрицательно.", (r, v) => S(r).Z2 = (int)Math.Round(v), emptyMeans: "подобрать");
        if (st.Kind == StageKind.Cylindrical)
        {
            Num(d, "Ширина колеса b2, мм", st.Width, v => v >= 0 ? null : "не отрицательна.", (r, v) => S(r).Width = v, emptyMeans: "ψba·aw");
            Num(d, "Смещение x1", st.X1, _ => null, (r, v) => S(r).X1 = v);
            Num(d, "Смещение x2", st.X2, _ => null, (r, v) => S(r).X2 = v);
        }
        if (st.Kind == StageKind.Worm)
            Num(d, "Смещение колеса x", st.X2, v => Math.Abs(v) <= 1 ? null : "от −1 до 1.", (r, v) => S(r).X2 = v, tip: "aw = 0.5·m·(q + z2 + 2x); при подборе — до стандартного aw по ГОСТ 2144");
        d.Category("Размещение на валах");
        Num(d, $"{(st.Kind == StageKind.Worm ? "Червяк" : "Шестерня")} на валу {k + 1}, x, мм", st.PinionX, v => v >= 0 ? null : "не отрицательно.", (r, v) => S(r).PinionX = v, scale: mm);
        Num(d, $"Колесо на валу {k + 2}, x, мм", st.WheelX, v => v >= 0 ? null : "не отрицательно.", (r, v) => S(r).WheelX = v, scale: mm);
        if (_doc.Result?.Gears.ElementAtOrDefault(k) is { } g) StageSummary(d, g);
        d.Actions(("Подобрать геометрию заново", () => _doc.Edit(r => { S(r).Module = 0; S(r).Z1 = S(r).Z2 = 0; S(r).Width = 0; S(r).X1 = S(r).X2 = 0; })),
            ("Зафиксировать подобранную", () =>
            {
                if (_doc.Result?.Gears.ElementAtOrDefault(k) is not { } gg) return;
                _doc.Edit(r =>
                {
                    S(r).Module = gg.Module; S(r).Z1 = gg.Z1; S(r).Z2 = gg.Z2;
                    if (gg.Kind == StageKind.Cylindrical) { S(r).Width = gg.B2; S(r).X1 = gg.X1; S(r).X2 = gg.X2; S(r).Beta = gg.Beta; }
                    if (gg.Kind == StageKind.Worm) S(r).X2 = gg.X2;   // смещение даёт стандартное aw — без него aw изменится
                });
            }));
        return $"Ступень {k + 1}";
    }

    /// <summary>Результаты ступени любого вида.</summary>
    private static void StageSummary(DetailsGrid d, StageResult g)
    {
        d.Category("Результаты");
        switch (g.Kind)
        {
            case StageKind.Bevel when g.Bevel is { } b:
                d.Info("de2 / me / z1 / z2", $"{b.De2:0.#} мм / {b.Me:0.###} / {b.Z1} / {b.Z2}");
                d.Info("δ1 / δ2, °", $"{b.Delta1:0.##} / {b.Delta2:0.##}");
                d.Info("Re / b, мм", $"{b.Re:0.#} / {b.B:0}");
                d.Info("Ft / Fr1 / Fa1, Н", $"{b.Ft:0} / {b.Fr1:0} / {b.Fa1:0}");
                d.Info("σH / [σH], МПа", $"{b.SigmaH:0} / {b.AllowH:0}", !b.ContactOk);
                d.Info("σF1, σF2 / [σF], МПа", $"{b.SigmaF1:0}, {b.SigmaF2:0} / {b.AllowF1:0}, {b.AllowF2:0}", !b.BendingOk);
                break;
            case StageKind.Worm when g.Worm is { } w:
                d.Info("aw / m / q / z1 / z2", $"{w.Aw:0.#} мм / {w.Module} / {w.Q} / {w.Z1} / {w.Z2}");
                d.Info("γ / vs", $"{w.Gamma:0.##}° / {w.Vs:0.00} м/с");
                d.Info("КПД η", w.Efficiency.ToString("0.###", Culture));
                d.Info("Ft2 = Fa1 / Ft1 = Fa2 / Fr, Н", $"{w.Ft2:0} / {w.Ft1:0} / {w.Fr:0}");
                d.Info("σH / [σH], МПа", $"{w.SigmaH:0} / {w.AllowH:0}", !w.ContactOk);
                d.Info("σF / [σF], МПа", $"{w.SigmaF:0} / {w.AllowF:0}", !w.BendingOk);
                d.Info("Потери, Вт", w.HeatLoss.ToString("0", Culture));
                break;
            case StageKind.Cylindrical when g.Cylindrical is { } c:
                d.Info("aw / m / z1 / z2", $"{c.Aw:0.##} мм / {c.Module} / {c.Z1} / {c.Z2}");
                if (c.Beta > 0) d.Info("β", $"{c.Beta:0.###}°");
                d.Info("d1 / d2, мм", $"{c.D1:0.##} / {c.D2:0.##}");
                d.Info("b1 / b2, мм", $"{c.B1:0} / {c.B2:0}");
                d.Info("Ft / Fr / Fa, Н", $"{c.Ft:0} / {c.Fr:0} / {c.Fa:0}");
                d.Info("v / степень точности", $"{c.V:0.00} м/с / {c.Accuracy}");
                d.Info("σH / [σH], МПа", $"{c.SigmaH:0} / {c.AllowH:0}", !c.ContactOk);
                d.Info("σF1 / [σF1], МПа", $"{c.SigmaF1:0} / {c.AllowF1:0}", c.SigmaF1 > c.AllowF1);
                d.Info("σF2 / [σF2], МПа", $"{c.SigmaF2:0} / {c.AllowF2:0}", c.SigmaF2 > c.AllowF2);
                break;
        }
        foreach (var n in g.Notes) d.Note(n);
    }

    private string GearResultDetails(DetailsGrid d, int k)
    {
        if (_doc.Result?.Gears.ElementAtOrDefault(k) is { } g)
        {
            var kin = _doc.Result.Kinematics;
            d.Category("Нагрузка");
            d.Info("T1 / n1", $"{kin[k].T:0.#} Н·м / {kin[k].N:0.#} об/мин");
            d.Info("Вид / КПД ступени", $"{g.KindName} / {g.Efficiency:0.###}");
            StageSummary(d, g);
        }
        else d.Note(_doc.Error ?? "Расчёт не выполнен.", error: true);
        return $"Передача {k + 1}";
    }

    private string TorsionDetails(DetailsGrid d)
    {
        var res = _doc.Result;
        if (res?.Torsion is not { } t) { d.Note(res?.TorsionError ?? _doc.Error ?? "Расчёт не выполнен.", error: true); return "Крутильные колебания"; }
        d.Category("Модель (приведена к входному валу)");
        foreach (var m in t.Masses) d.Info(m.Name, $"J = {m.J:0.#####} кг·м²");
        foreach (var k in t.Springs) d.Info(k.Name, $"k = {k.K:0.###e0} Н·м/рад");
        d.Category("Собственные частоты");
        foreach (var m in t.Modes)
            d.Info($"f{m.Number}, Гц", $"{m.Frequency:0.#}" + (m.Nearest is { } e ? $" (ближайшее: {e.Name.ToLowerInvariant()} {e.Frequency:0.#} Гц, {100 * e.Margin:0} %)" : ""),
                m.Nearest is { } e2 && e2.Margin < t.RequiredMargin);
        d.Category("Возбуждение");
        foreach (var e in t.Excitations) d.Info(e.Name, $"{e.Frequency:0.##} Гц");
        if (t.Ok) d.Note($"Резонансов нет: собственные частоты отстроены от возбуждающих не менее чем на {100 * t.RequiredMargin:0} %.");
        foreach (var x in t.Resonances) d.Note(x, error: true);
        d.Note("Сдвинуть частоты: жёсткость муфт (упругая — ниже), моменты инерции, диаметры валов.");
        return "Крутильные колебания";
    }

    private string ShaftDetails(DetailsGrid d, int i)
    {
        var s = _doc.Reducer.Shafts[i];
        d.Category("Определение");
        d.Field("Название", s.Name, t => { if (!string.IsNullOrWhiteSpace(t)) _doc.Edit(r => r.Shafts[i].Name = t.Trim()); });
        d.Info("Длина, мм", (s.Length / mm).ToString("0.#", Culture));
        d.Info("Ступени ⌀, мм", string.Join(" / ", s.Steps.Select(x => (x.Diameter / mm).ToString("0.#", Culture))));
        d.Info("Материал", $"{s.Material.Name}, σв = {s.Material.UltimateStrength / 1e6:0} МПа");
        d.Info("Подшипники", string.Join(", ", s.Bearings.Select(b => b.Designation.Length > 0 ? b.Designation : "?")));
        d.Info("Соединения", s.Joints.Count.ToString());
        if (_doc.Result?.LoadedShafts.ElementAtOrDefault(i) is { } ls)
        {
            d.Category("Нагрузки от передач (авто)");
            foreach (var l in ls.Loads.Where(l => l.Note.StartsWith(ReducerAnalysis.AutoTag)))
                d.Info(l.Note[ReducerAnalysis.AutoTag.Length..].Trim() + $", x = {l.X / mm:0.#}",
                    $"T {l.T:0.#}" + (l.Fh != 0 ? $", Fг {l.Fh:0}" : "") + (l.Fv != 0 ? $", Fв {l.Fv:0}" : "") + (l.Fa != 0 ? $", Fa {l.Fa:0}" : ""));
        }
        ShaftChecks(d, i);
        d.Actions(("Открыть в модуле «Вал»…", () => OpenShaft(i)), ("Подобрать диаметры", () => DesignShaft(i)), ("Эскиз DXF…", () => _ = ExportDxf(i)));
        d.Note("Двойной щелчок по валу в дереве — модуль «Вал»: ступени, галтели, соединения, подшипники. Изменения возвращаются в редуктор.");
        return $"Вал {i + 1}";
    }

    private void ShaftChecks(DetailsGrid d, int i)
    {
        var res = _doc.Result;
        d.Category("Проверки");
        if (res?.Shafts.ElementAtOrDefault(i) is not { } r) { d.Note(res?.ShaftErrors.ElementAtOrDefault(i) ?? _doc.Error ?? "Расчёт не выполнен.", error: true); return; }
        d.Info("Статика σэкв max / [σ], МПа", $"{r.Sections.Max(c => c.SigmaEq) / 1e6:0.0} / {r.AllowableStress / 1e6:0}", !r.StaticOk);
        d.Info("Выносливость S min / [S]", r.Critical is null ? "—" : $"{r.Critical.S:0.00} / {r.RequiredFatigueSafety:0.0#}", !r.FatigueOk);
        foreach (var b in r.Bearings)
            d.Info($"Подшипник {b.Name}", double.IsNaN(b.Lh) ? "—" : $"Lh = {b.Lh:0} ч (≥ {b.RequiredLh:0})", !(b.LifeOk && b.SlopeOk));
        foreach (var j in r.Joints) d.Info(j.Name, j.Ok ? "OK" : "не проходит", !j.Ok);
        if (r.Stiffness is { } st)
            d.Info("Жёсткость", st.DeflectionOk && st.TwistOk && st.CriticalOk ? "OK" : "не обеспечена", !(st.DeflectionOk && st.TwistOk && st.CriticalOk));
    }

    private string ShaftResultDetails(DetailsGrid d, int i)
    {
        ShaftChecks(d, i);
        if (_doc.Result?.Shafts.ElementAtOrDefault(i) is { } r) foreach (var w in r.Warnings) d.Note("⚠ " + w);
        return $"Вал {i + 1}: проверки";
    }

    // ================= Команды =================

    internal ShaftWindow OpenShaftForTest(int i) => OpenShaft(i);
    internal void AddStageForTest() => AddStage();

    private void AddStage()
    {
        if (_doc.Reducer.Stages.Count >= 3) { ShowMessage("Не больше трёх ступеней.", error: true); return; }
        _doc.Edit(r =>
        {
            var last = r.Stages[^1];
            r.Stages.Add(last with { Kind = StageKind.Cylindrical, U = 3.15, Module = 0, Z1 = 0, Z2 = 0, Width = 0, X1 = 0, X2 = 0, Placement = GearPlacement.Symmetric });
            ReducerAnalysis.CreateShafts(r);
        });
        ShowMessage("Ступень добавлена, валы пересозданы.");
    }

    private void RemoveStage()
    {
        if (_doc.Reducer.Stages.Count <= 1) { ShowMessage("Должна остаться хотя бы одна ступень.", error: true); return; }
        _doc.Edit(r => { r.Stages.RemoveAt(r.Stages.Count - 1); ReducerAnalysis.CreateShafts(r); });
    }

    private void RecreateShafts() => _doc.Edit(ReducerAnalysis.CreateShafts);

    /// <summary>Подобрать диаметры вала по нагрузкам от передач (ряд ГОСТ 6636, подшипники, шпонки).</summary>
    internal void DesignShaft(int i)
    {
        if (_doc.Result?.LoadedShafts.ElementAtOrDefault(i) is not { } loaded) { ShowMessage("Сначала нужен выполненный расчёт.", error: true); return; }
        try
        {
            var p = ShaftDesigner.Propose(loaded, 25e6);
            _doc.Edit(r => ShaftDesigner.Apply(r.Shafts[i], p));
            ShowMessage($"Вал {i + 1}: диаметры, подшипники и шпонки подобраны по нагрузкам.");
        }
        catch (Core.Analysis.ModelValidationException ex) { ShowMessage(string.Join(" ", ex.Errors), error: true); }
    }

    private void DesignAll() { for (int i = 0; i < _doc.Reducer.Shafts.Count; i++) DesignShaft(i); }

    /// <summary>Вал — в модуле «Вал» (с нагрузками от передач); его изменения возвращаются в редуктор.</summary>
    internal ShaftWindow OpenShaft(int i)
    {
        var shaft = _doc.Result?.LoadedShafts.ElementAtOrDefault(i)?.Clone() ?? _doc.Reducer.Shafts[i].Clone();
        var w = new ShaftWindow(shaft) { Title = $"Вал {i + 1} редуктора" };
        w.Document.Changed += () =>
        {
            var copy = w.Document.Shaft.Clone();
            copy.Loads.RemoveAll(l => l.Note.StartsWith(ReducerAnalysis.AutoTag));
            _doc.Edit(r => r.Shafts[i] = copy);
        };
        w.Show();
        return w;
    }

    // ================= Файлы и записка =================

    private static readonly FilePickerFileType ReducerType = new("Редуктор Sopromat") { Patterns = new[] { "*" + ReducerFile.Extension } };

    private async Task<bool> ConfirmDiscard()
    {
        if (!_doc.IsDirty) return true;
        int k = await Dialogs.Ask(this, "Редуктор изменён", "Сохранить изменения?", "Сохранить", "Не сохранять", "Отмена");
        return k switch { 0 => await Save(false), 1 => true, _ => false };
    }

    private async Task New(int stages)
    {
        if (await ConfirmDiscard()) _doc.Replace(ReducerAnalysis.Example(stages), null);
    }

    private async Task NewKind(StageKind kind)
    {
        if (await ConfirmDiscard()) _doc.Replace(ReducerAnalysis.Example(kind), null);
    }

    private async Task OpenFile()
    {
        if (!await ConfirmDiscard()) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Открыть редуктор", FileTypeFilter = new[] { ReducerType } });
        if (files.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
        try { _doc.Replace(ReducerFile.Load(path), path); RecentFiles.Add(path); }
        catch (Exception ex) when (ex is ProjectFormatException or IOException or UnauthorizedAccessException) { ShowMessage("Не удалось открыть: " + ex.Message, error: true); }
    }

    private async Task<bool> Save(bool ask)
    {
        string? path = _doc.FilePath;
        if (ask || path is null)
        {
            var f = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Сохранить редуктор", DefaultExtension = "reducer.json", SuggestedFileName = _doc.Reducer.Name + ReducerFile.Extension,
                FileTypeChoices = new[] { ReducerType },
            });
            path = f?.TryGetLocalPath();
            if (path is null) return false;
        }
        try { _doc.Save(path); RecentFiles.Add(path); ShowMessage("Сохранено: " + path); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowMessage("Не удалось сохранить: " + ex.Message, error: true); return false; }
    }

    private async Task ExportDxf(int i)
    {
        var shaft = _doc.Reducer.Shafts[i];
        var f = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Эскиз вала DXF", DefaultExtension = "dxf", SuggestedFileName = $"{_doc.Reducer.Name} — {shaft.Name}.dxf",
            FileTypeChoices = new[] { new FilePickerFileType("DXF (AutoCAD R12)") { Patterns = new[] { "*.dxf" } } },
        });
        if (f?.TryGetLocalPath() is not { } path) return;
        try
        {
            ShaftDxf.Save(shaft, path, _doc.Result?.Shafts.ElementAtOrDefault(i));
            ShowMessage("Эскиз сохранён: " + path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { ShowMessage("Не удалось сохранить эскиз: " + ex.Message, error: true); }
    }

    private async Task ExportNote()
    {
        if (_doc.Result is null) { ShowMessage("Записка невозможна: расчёт не выполнен. " + _doc.Error, error: true); return; }
        var (ok, stamp) = await Report.ReportOptions.AskAsync(this, $"{_doc.Reducer.Name}. Пояснительная записка");
        if (!ok) return;
        var f = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Пояснительная записка", DefaultExtension = "pdf", SuggestedFileName = _doc.Reducer.Name + " — ПЗ.pdf",
            FileTypeChoices = new[] { new FilePickerFileType("PDF") { Patterns = new[] { "*.pdf" } } },
        });
        if (f?.TryGetLocalPath() is not { } path) return;
        try
        {
            using (var s = File.Create(path)) ReducerNote.Write(s, _doc, stamp);
            ShowMessage("Записка сохранена: " + path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowMessage("Не удалось сохранить записку: " + ex.Message, error: true); }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || !e.KeyModifiers.HasFlag(CommandModifier)) return;
        bool inText = FocusManager?.GetFocusedElement() is TextBox;
        switch (e.Key)
        {
            case Key.Z when !inText: _doc.Undo(); break;
            case Key.Y when !inText: _doc.Redo(); break;
            case Key.S: _ = Save(false); break;
            case Key.O: _ = OpenFile(); break;
            default: return;
        }
        e.Handled = true;
    }

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_forceClose || !_doc.IsDirty) return;
        e.Cancel = true;
        if (await ConfirmDiscard()) { _forceClose = true; Close(); }
    }
}
