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
/// Модуль «Редуктор»: кинематика, ступени-передачи и валы одного редуктора. Силы зацепления, моменты и консольные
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
        StagePrefix = "stage:", ShaftPrefix = "shaft:", GearResultPrefix = "gearres:", ShaftResultPrefix = "shaftres:";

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
            children.Add(new(StagePrefix + k, $"Ступень {k + 1}: цилиндрическая, u = {r.Stages[k].U:0.##}" + (r.Stages[k].Beta > 0 ? ", косозубая" : ""),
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
        switch (key)
        {
            case KeyRoot:
                d.Category("Определение");
                d.Field("Название", r.Name, t => { if (!string.IsNullOrWhiteSpace(t)) _doc.Edit(x => x.Name = t.Trim()); });
                d.Info("Тип", $"цилиндрический, ступеней {r.Stages.Count}");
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
                return key == KeySolution ? "Решение" : "Кинематика";
        }
        return "—";
    }

    private static readonly string[] Treatments = { "улучшение", "объёмная закалка", "закалка ТВЧ", "цементация" };

    private string StageDetails(DetailsGrid d, int k)
    {
        var st = _doc.Reducer.Stages[k];
        ReducerStage S(Reducer r) => r.Stages[k];
        d.Category("Определение");
        Num(d, "Передаточное число u", st.U, v => v >= 1 && v <= 8 ? null : "от 1 до 8.", (r, v) => S(r).U = v);
        Num(d, "Угол наклона β, °", st.Beta, v => v >= 0 && v <= 25 ? null : "от 0 до 25.", (r, v) => S(r).Beta = v, tip: "0 — прямозубая; косозубая 8…18°");
        Num(d, "ψba = b/aw", st.PsiBa, v => v >= 0.1 && v <= 0.8 ? null : "от 0.1 до 0.8.", (r, v) => S(r).PsiBa = v);
        d.Choice("Расположение колёс", new[] { "симметрично", "несимметрично", "консольно" }, (int)st.Placement, i => _doc.Edit(r => S(r).Placement = (GearPlacement)i));
        d.Choice("Осевая сила на шестерне", new[] { "вправо (+x)", "влево (−x)" }, st.AxialSign >= 0 ? 0 : 1, i => _doc.Edit(r => S(r).AxialSign = i == 0 ? 1 : -1));
        d.Category("Материалы");
        d.Choice("Шестерня: обработка", Treatments, (int)st.Pinion.Treatment, i => _doc.Edit(r => S(r).Pinion = S(r).Pinion with { Treatment = (GearTreatment)i, Hardness = i == 0 ? 280 : 50 }));
        Num(d, "Шестерня: твёрдость", st.Pinion.Hardness, Positive, (r, v) => S(r).Pinion = S(r).Pinion with { Hardness = v }, tip: "HB для улучшения, HRC для закалки");
        d.Choice("Колесо: обработка", Treatments, (int)st.Wheel.Treatment, i => _doc.Edit(r => S(r).Wheel = S(r).Wheel with { Treatment = (GearTreatment)i, Hardness = i == 0 ? 250 : 48 }));
        Num(d, "Колесо: твёрдость", st.Wheel.Hardness, Positive, (r, v) => S(r).Wheel = S(r).Wheel with { Hardness = v });
        d.Category("Геометрия (пусто — подобрать)");
        Num(d, "Модуль m, мм", st.Module, v => v >= 0 ? null : "не отрицателен.", (r, v) => S(r).Module = v, emptyMeans: "подобрать");
        Num(d, "z1", st.Z1, v => v >= 0 ? null : "не отрицательно.", (r, v) => S(r).Z1 = (int)Math.Round(v), emptyMeans: "подобрать");
        Num(d, "z2", st.Z2, v => v >= 0 ? null : "не отрицательно.", (r, v) => S(r).Z2 = (int)Math.Round(v), emptyMeans: "подобрать");
        Num(d, "Ширина колеса b2, мм", st.Width, v => v >= 0 ? null : "не отрицательна.", (r, v) => S(r).Width = v, emptyMeans: "ψba·aw");
        Num(d, "Смещение x1", st.X1, _ => null, (r, v) => S(r).X1 = v);
        Num(d, "Смещение x2", st.X2, _ => null, (r, v) => S(r).X2 = v);
        d.Category("Размещение на валах");
        Num(d, $"Шестерня на валу {k + 1}, x, мм", st.PinionX, v => v >= 0 ? null : "не отрицательно.", (r, v) => S(r).PinionX = v, scale: mm);
        Num(d, $"Колесо на валу {k + 2}, x, мм", st.WheelX, v => v >= 0 ? null : "не отрицательно.", (r, v) => S(r).WheelX = v, scale: mm);
        if (_doc.Result?.Gears.ElementAtOrDefault(k) is { } g) GearSummary(d, g);
        d.Actions(("Подобрать геометрию заново", () => _doc.Edit(r => { S(r).Module = 0; S(r).Z1 = S(r).Z2 = 0; S(r).Width = 0; S(r).X1 = S(r).X2 = 0; })),
            ("Зафиксировать подобранную", () => { if (_doc.Result?.Gears.ElementAtOrDefault(k) is { } gg) _doc.Edit(r => { S(r).Module = gg.Module; S(r).Z1 = gg.Z1; S(r).Z2 = gg.Z2; S(r).Width = gg.B2; S(r).X1 = gg.X1; S(r).X2 = gg.X2; S(r).Beta = gg.Beta; }); }));
        return $"Ступень {k + 1}";
    }

    private static void GearSummary(DetailsGrid d, GearResult g)
    {
        d.Category("Результаты");
        d.Info("aw / m / z1 / z2", $"{g.Aw:0.##} мм / {g.Module} / {g.Z1} / {g.Z2}");
        if (g.Beta > 0) d.Info("β", $"{g.Beta:0.###}°");
        d.Info("d1 / d2, мм", $"{g.D1:0.##} / {g.D2:0.##}");
        d.Info("b1 / b2, мм", $"{g.B1:0} / {g.B2:0}");
        d.Info("Ft / Fr / Fa, Н", $"{g.Ft:0} / {g.Fr:0} / {g.Fa:0}");
        d.Info("σH / [σH], МПа", $"{g.SigmaH:0} / {g.AllowH:0}", !g.ContactOk);
        d.Info("σF1 / [σF1], МПа", $"{g.SigmaF1:0} / {g.AllowF1:0}", g.SigmaF1 > g.AllowF1);
        d.Info("σF2 / [σF2], МПа", $"{g.SigmaF2:0} / {g.AllowF2:0}", g.SigmaF2 > g.AllowF2);
        foreach (var n in g.Notes) d.Note(n);
    }

    private string GearResultDetails(DetailsGrid d, int k)
    {
        if (_doc.Result?.Gears.ElementAtOrDefault(k) is { } g)
        {
            var kin = _doc.Result.Kinematics;
            d.Category("Нагрузка");
            d.Info("T1 / n1", $"{kin[k].T:0.#} Н·м / {kin[k].N:0.#} об/мин");
            d.Info("v / степень точности", $"{g.V:0.00} м/с / {g.Accuracy}");
            GearSummary(d, g);
        }
        else d.Note(_doc.Error ?? "Расчёт не выполнен.", error: true);
        return $"Передача {k + 1}";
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
        d.Actions(("Открыть в модуле «Вал»…", () => OpenShaft(i)), ("Подобрать диаметры", () => DesignShaft(i)));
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
            r.Stages.Add(last with { U = 3.15, Module = 0, Z1 = 0, Z2 = 0, Width = 0, X1 = 0, X2 = 0 });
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
