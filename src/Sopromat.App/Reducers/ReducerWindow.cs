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
public sealed partial class ReducerWindow : Window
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
        StagePrefix = "stage:", ShaftPrefix = "shaft:", GearResultPrefix = "gearres:", ShaftResultPrefix = "shaftres:", KeyTorsion = "torsion", KeyLubrication = "lubrication";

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

    private static int Index(string key, string prefix) => Fmt.KeyIndex(key, prefix);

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
        sol.Add(new(KeyLubrication, "Смазка и тепловой режим", Icons.TreeInfo,
            Status: res?.Lubrication is { } lb ? (lb.Ok ? ok : OutlineStatus.Error) : Res(false)));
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
