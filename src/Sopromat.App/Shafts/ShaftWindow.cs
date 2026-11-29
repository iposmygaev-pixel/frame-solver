using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Sopromat.App.Tables;
using Sopromat.Core.Catalogs;
using Sopromat.Core.Shafts;
using Sopromat.Project;
using static Sopromat.App.Editor.Units;
using static Sopromat.App.RibbonKit;

namespace Sopromat.App.Shafts;

/// <summary>
/// Модуль «Вал»: вал «как на чертеже» с эпюрами под ним, таблицы ступеней, соединений, опор и нагрузок,
/// проверка расчётных сечений на статическую прочность и выносливость с учётом концентраторов.
/// </summary>
public sealed class ShaftWindow : Window
{
    private const double mm = 1e-3;
    private readonly ShaftDocument _doc;
    internal ShaftView View { get; } = new();
    internal TabControl Ribbon { get; } = new() { Classes = { "ribbon" } };
    internal TabControl Tables { get; } = new() { Classes = { "tables" } };
    private readonly ScrollViewer _summary = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly List<Action> _sync = new();
    private bool _updating;

    private readonly ObservableCollection<StepRow> _steps = new();
    private readonly ObservableCollection<JointRow> _joints = new();
    private readonly ObservableCollection<BearingRow> _bearings = new();
    private readonly ObservableCollection<LoadRow> _loads = new();
    internal ObservableCollection<SectionCheckRow> Checks { get; } = new();
    private readonly ObservableCollection<BearingCheckRow> _bearingChecks = new();
    private readonly ObservableCollection<JointCheckRow> _jointChecks = new();
    private readonly ObservableCollection<StiffnessRow> _stiffness = new();
    internal DataGrid StepsGrid { get; private set; } = null!;
    private DataGrid _jointsGrid = null!, _bearingsGrid = null!, _loadsGrid = null!;
    internal DataGrid ChecksGrid { get; private set; } = null!;
    private StackPanel _material = null!;
    private Button _undo = null!, _redo = null!;

    public ShaftDocument Document => _doc;

    // Порядок вкладок таблиц внизу.
    private const int TabSteps = 0, TabJoints = 1, TabBearings = 2, TabLoads = 3, TabChecks = 5;

    public ShaftWindow(Shaft? shaft = null, string? path = null)
    {
        _doc = new ShaftDocument(shaft);
        if (path is not null && shaft is not null) _doc.Replace(shaft, path);
        Title = "Вал — Sopromat";
        Width = 1400; Height = 880; MinWidth = 900; MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        View.Document = _doc;
        View.Clicked += SelectNearestSection;

        BuildRibbon();
        BuildTables();
        Content = Layout();
        _doc.Changed += Refresh;
        _doc.Failed += m => ShowMessage(m, error: true);
        Refresh();
    }

    // ================= Раскладка =================

    private Control Layout()
    {
        var ribbonBorder = new Border
        {
            Child = Ribbon, BorderThickness = new Thickness(0, 0, 0, 1),
            [!Border.BackgroundProperty] = this.GetResourceObservable("ToolbarBackground").ToBinding(),
            [!Border.BorderBrushProperty] = this.GetResourceObservable("FrameBorder").ToBinding(),
        };
        DockPanel.SetDock(ribbonBorder, Dock.Top);
        var status = new Border
        {
            Padding = new Thickness(6, 2), BorderThickness = new Thickness(0, 1, 0, 0), Child = _status, MinHeight = 22,
            [!Border.BackgroundProperty] = this.GetResourceObservable("StatusBackground").ToBinding(),
            [!Border.BorderBrushProperty] = this.GetResourceObservable("FrameBorder").ToBinding(),
        };
        DockPanel.SetDock(status, Dock.Bottom);

        var left = new DockPanel { [!Panel.BackgroundProperty] = this.GetResourceObservable("PanelBackground").ToBinding() };
        var cap = new Border { Classes = { "caption" }, Child = new TextBlock { Text = "Итоги расчёта" } };
        DockPanel.SetDock(cap, Dock.Top);
        left.Children.Add(cap);
        left.Children.Add(_summary);

        var work = new Grid { RowDefinitions = new RowDefinitions("*,5,230") };
        work.Children.Add(new Border { Child = View, BorderThickness = new Thickness(1, 0, 0, 0), [!Border.BorderBrushProperty] = this.GetResourceObservable("FrameBorder").ToBinding() });
        var split = new GridSplitter { ResizeDirection = GridResizeDirection.Rows, [!TemplatedControl.BackgroundProperty] = this.GetResourceObservable("FrameBorder").ToBinding() };
        Grid.SetRow(split, 1); work.Children.Add(split);
        Tables.Background = (IBrush?)this.FindResource("PanelBackground");
        Grid.SetRow(Tables, 2); work.Children.Add(Tables);

        var main = new Grid { ColumnDefinitions = new ColumnDefinitions("290,5,*") };
        main.Children.Add(left);
        var vsplit = new GridSplitter { ResizeDirection = GridResizeDirection.Columns, [!TemplatedControl.BackgroundProperty] = this.GetResourceObservable("FrameBorder").ToBinding() };
        Grid.SetColumn(vsplit, 1); main.Children.Add(vsplit);
        Grid.SetColumn(work, 2); main.Children.Add(work);

        return new DockPanel { Children = { ribbonBorder, status, main } };
    }

    // ================= Лента =================

    private void BuildRibbon()
    {
        Ribbon.ItemsSource = new[]
        {
            Tab("Файл", null,
                Group("Вал",
                    Large("Новый", Icons.New, () => _ = NewShaft(), "Ctrl+N", "Новый вал"),
                    Large("Открыть", Icons.Open, () => _ = OpenShaft(), "Ctrl+O", "Открыть вал (*.shaft.json)"),
                    Large("Сохранить", Icons.Save, () => _ = SaveShaft(false), "Ctrl+S"),
                    Large("Сохранить как", Icons.SaveAs, () => _ = SaveShaft(true))),
                Group("Пример",
                    Large("Вал редуктора", Icons.ShaftModule, () => _ = LoadExample(), tip: "Тихоходный вал цилиндрического редуктора: полумуфта, колесо, подшипники")),
                Group("Отчёт",
                    Large("Отчёт PDF", Icons.Report, () => _ = ExportPdf(), tip: "Отчёт: геометрия, нагрузки, эпюры, проверка сечений")),
                Group("Окно",
                    Large("Закрыть", Icons.Exit, Close))),

            Tab("Вал", null,
                Group("Правка",
                    _undo = Large("Отменить", Icons.Undo, _doc.Undo, "Ctrl+Z"),
                    _redo = Large("Повторить", Icons.Redo, _doc.Redo, "Ctrl+Y")),
                Group("Геометрия",
                    Large("Ступень", Icons.ShaftStep, AddStep, tip: "Добавить ступень после выбранной в таблице (или в конец)"),
                    Large("Удалить", Icons.Delete, DeleteSelected, "Del", "Удалить выбранные строки текущей таблицы")),
                Group("Соединения и ослабления",
                    Large("Шпонка", Icons.Keyway, () => _ = AddJoint(JointKind.Keyway), tip: "Шпоночный паз под призматическую шпонку (размеры по ГОСТ 23360 подставляются по диаметру)"),
                    Large("Шлицы", Icons.Spline, () => _ = AddJoint(JointKind.StraightSpline), tip: "Шлицевой участок (прямобочные или эвольвентные)"),
                    Large("Посадка", Icons.PressFit, () => _ = AddJoint(JointKind.PressFit), tip: "Посадка с натягом: колесо, полумуфта, кольцо подшипника"),
                    Large("Канавка", Icons.RingGroove, () => _ = AddJoint(JointKind.RingGroove), tip: "Канавка под стопорное кольцо")),
                Group("Опоры",
                    Large("Подшипник", Icons.Bearing, AddBearing, tip: "Опора вала; осевую силу воспринимает одна — отметьте её в таблице")),
                Group("Нагрузки",
                    Large("Колесо", Icons.Gear, () => _ = AddGear(), tip: "Силы в зацеплении по моменту и диаметру: Ft, Fr, Fa и момент Fa·d/2"),
                    Large("Нагрузка", Icons.ShaftLoad, AddLoad, tip: "Силы, моменты и крутящий момент в сечении — значения в таблице")),
                Group("Материал",
                    Large("Справочник", Icons.Material, () => _ = PickMaterial(), tip: "Материал вала из справочника (σт, σв)"))),

            Tab("Эпюры", null,
                Group("Изгиб",
                    DiagramToggle("Mв", Icons.DiagramM, ShaftDiagram.Mv, "Изгибающий момент в вертикальной плоскости"),
                    DiagramToggle("Mг", Icons.DiagramM, ShaftDiagram.Mh, "Изгибающий момент в горизонтальной плоскости"),
                    DiagramToggle("M сумм.", Icons.DiagramM, ShaftDiagram.M, "Суммарный изгибающий момент √(Mв² + Mг²)")),
                Group("Кручение и напряжения",
                    DiagramToggle("T", Icons.DiagramQ, ShaftDiagram.T, "Крутящий момент"),
                    DiagramToggle("σэкв", Icons.Strength, ShaftDiagram.Stress, "Эквивалентное напряжение по III теории (номинальное, по диаметру ступени)"),
                    DiagramToggle("Прогиб", Icons.Deformed, ShaftDiagram.Deflection, "Суммарный прогиб √(fв² + fг²)"),
                    DiagramToggle("Закручивание", Icons.Buckling, ShaftDiagram.Twist, "Угол закручивания сечений относительно левого торца, °"))),

            Tab("Справка", null,
                Group("Справка",
                    Large("Расчёт вала", Icons.Help, () => _ = Help(), "F1", "Порядок работы и методика расчёта"))),
        };
        Ribbon.SelectedIndex = 1;
    }

    private ToggleButton DiagramToggle(string text, IconLayer[] icon, ShaftDiagram d, string tip)
    {
        var b = new ToggleButton { Content = ButtonContent(text, icon), Classes = { "ribbon" } };
        ToolTip.SetTip(b, tip);
        b.Click += (_, _) =>
        {
            if (!View.Diagrams.Remove(d)) View.Diagrams.Add(d);
            View.InvalidateVisual();
            Sync();
        };
        _sync.Add(() => b.IsChecked = View.Diagrams.Contains(d));
        return b;
    }

    private void Sync()
    {
        foreach (var s in _sync) s();
        _undo.IsEnabled = _doc.CanUndo;
        _redo.IsEnabled = _doc.CanRedo;
    }

    // ================= Таблицы =================

    private void BuildTables()
    {
        StepsGrid = GridFactory.Grid(_steps).Text("№", nameof(StepRow.No), true, 36).Text("от x, мм", nameof(StepRow.Start), true, 60)
            .Text("Длина, мм", nameof(StepRow.Length), width: 70).Text("⌀, мм", nameof(StepRow.Diameter), width: 60)
            .Text("⌀ отв., мм", nameof(StepRow.Bore), width: 70)
            .Text("Галтель r → след., мм", nameof(StepRow.Fillet), width: 140)
            .Text("Фаска слева, мм", nameof(StepRow.ChamferLeft), width: 100).Text("Фаска справа, мм", nameof(StepRow.ChamferRight), width: 100);
        _jointsGrid = GridFactory.Grid(_joints).Text("№", nameof(JointRow.No), true, 36)
            .Combo("Вид", nameof(JointRow.Kind), () => JointRow.Kinds, 160)
            .Text("от x, мм", nameof(JointRow.Start), width: 60).Text("Длина, мм", nameof(JointRow.Length), width: 70)
            .Text("Ширина b, мм", nameof(JointRow.Width), width: 80).Text("Глубина t, мм", nameof(JointRow.Depth), width: 80)
            .Combo("Паз выполнен", nameof(JointRow.Cutter), () => JointRow.Cutters, 120)
            .Text("h шпонки, мм", nameof(JointRow.KeyHeight), width: 80).Text("z шлицев", nameof(JointRow.Teeth), width: 60)
            .Text("⌀ ступицы, мм", nameof(JointRow.HubDiameter), width: 90)
            .Text("Примечание", nameof(JointRow.Note), width: 160);
        _bearingsGrid = GridFactory.Grid(_bearings).Text("Опора", nameof(BearingRow.Name), true, 50)
            .Text("x, мм", nameof(BearingRow.X), width: 70).Check("Осевая (фикс.)", nameof(BearingRow.Axial), 100)
            .Combo("Подшипник (каталог)", nameof(BearingRow.Designation), BearingRow.Catalog, 120)
            .Combo("Тип", nameof(BearingRow.Kind), () => BearingRow.Kinds, 170)
            .Text("C, кН", nameof(BearingRow.C), width: 60).Text("C0, кН", nameof(BearingRow.C0), width: 60)
            .Text("Примечание", nameof(BearingRow.Note), width: 160);
        _loadsGrid = GridFactory.Grid(_loads).Text("№", nameof(LoadRow.No), true, 36).Text("x, мм", nameof(LoadRow.X), width: 60)
            .Text("Fв, Н", nameof(LoadRow.Fv), width: 70).Text("Fг, Н", nameof(LoadRow.Fh), width: 70).Text("Fa, Н", nameof(LoadRow.Fa), width: 70)
            .Text("Mв, Н·м", nameof(LoadRow.Mv), width: 70).Text("Mг, Н·м", nameof(LoadRow.Mh), width: 70)
            .Text("T, Н·м", nameof(LoadRow.T), width: 70).Text("Масса, кг", nameof(LoadRow.Mass), width: 70)
            .Text("Модуль m, мм", nameof(LoadRow.Module), width: 80).Text("Примечание", nameof(LoadRow.Note), width: 160);
        ChecksGrid = GridFactory.Grid(Checks, readOnly: true).Text("x, мм", "X", true, 54).Text("Сечение", "Name", true, 200)
            .Text("⌀, мм", "D", true, 50).Text("M, Н·м", "M", true, 60).Text("T, Н·м", "T", true, 60)
            .Text("σэкв, МПа", "SigmaEq", true, 70).Text("nт", "StaticSafety", true, 44)
            .Text("Kσ", "KSigma", true, 44).Text("Kτ", "KTau", true, 44).Text("KσD", "KSigmaD", true, 48).Text("KτD", "KTauD", true, 48)
            .Text("Sσ", "SSigma", true, 48).Text("Sτ", "STau", true, 48).Text("S", "S", true, 48).Text("Итог", "Status", true, 110);
        ChecksGrid.LoadingRow += (_, e) => e.Row.Background = (e.Row.DataContext as SectionCheckRow)?.Bad == true ? Palette.RowExceeded : Brushes.Transparent;
        ChecksGrid.SelectionChanged += (_, _) =>
        {
            if (_updating) return;
            View.SelectedX = (ChecksGrid.SelectedItem as SectionCheckRow)?.XValue;
            View.InvalidateVisual();
            RefreshSummary();
        };
        var jointsCheckGrid = GridFactory.Grid(_jointChecks, readOnly: true).Text("Соединение", "Name", true, 220).Text("T, Н·м", "T", true, 60)
            .Text("lp, мм", "Length", true, 50).Text("σсм, МПа", "Crush", true, 70).Text("[σ]см", "AllowCrush", true, 54)
            .Text("τср, МПа", "Shear", true, 70).Text("[τ]ср", "AllowShear", true, 54)
            .Text("p треб., МПа", "Pressure", true, 80).Text("Натяг ≥, мкм", "Interference", true, 80)
            .Text("Итог", "Status", true, 70).Text("Пояснение", "Detail", true, 400);
        var bearingsCheckGrid = GridFactory.Grid(_bearingChecks, readOnly: true).Text("Опора", "Name", true, 70).Text("x, мм", "X", true, 54)
            .Text("Rв, Н", "Rv", true, 60).Text("Rг, Н", "Rh", true, 60).Text("Fr, Н", "Fr", true, 60).Text("Fa, Н", "Fa", true, 54)
            .Text("X / Y", "XY", true, 70).Text("P, Н", "P", true, 60).Text("C, кН", "C", true, 54)
            .Text("Lh, ч", "Lh", true, 70).Text("[Lh], ч", "RequiredLh", true, 60)
            .Text("θ, мрад", "Slope", true, 60).Text("[θ], мрад", "AllowSlope", true, 66).Text("Итог", "Status", true, 70)
            .Text("Примечание", "Note", true, 200);
        var stiffnessGrid = GridFactory.Grid(_stiffness, readOnly: true).Text("Проверка", "Name", true, 300)
            .Text("Значение", "Value", true, 120).Text("Допускаемое", "Allowable", true, 120).Text("Итог", "Status", true, 80);
        foreach (var g in new[] { jointsCheckGrid, bearingsCheckGrid, stiffnessGrid })
            g.LoadingRow += (_, e) => e.Row.Background = e.Row.DataContext switch
            {
                JointCheckRow { Bad: true } or BearingCheckRow { Bad: true } or StiffnessRow { Bad: true } => Palette.RowExceeded,
                _ => Brushes.Transparent,
            };

        _material = new StackPanel { Spacing = 4, Margin = new Thickness(6) };
        Tables.ItemsSource = new[]
        {
            TableTab("Ступени", StepsGrid, "Ступени слева направо. Галтель — радиус перехода к следующей ступени; фаски — на торцах."),
            TableTab("Соединения", _jointsGrid, "Шпонки, шлицы, посадки, канавки: снижают выносливость (концентрация напряжений), пазы — и момент сопротивления."),
            TableTab("Опоры", _bearingsGrid, "Подшипники. Осевую силу воспринимает одна опора — отметьте её."),
            TableTab("Нагрузки", _loadsGrid, "Fв — в вертикальной плоскости (вниз — минус), Fг — в горизонтальной, Fa — осевая. T: подводимый — плюс, снимаемый — минус; сумма T = 0."),
            new TabItem { Header = "Материал и запасы", Content = new ScrollViewer { Content = _material } },
            TableTab("Проверка сечений", ChecksGrid, "Статика: σэкв = √(σ² + 4τ²) ≤ [σ] = σт/n. Выносливость: S = Sσ·Sτ/√(Sσ² + Sτ²) ≥ [S]. Щелчок по строке — сечение на схеме и подробности слева."),
            TableTab("Шпонки и посадки", jointsCheckGrid,
                "Шпонка: σсм = 2T/(d·lp·(h − t1)) ≤ [σ]см, τср = 2T/(d·b·lp) ≤ [τ]ср. Шлицы: σсм = 2T/(0.75·z·h·l·dср). Посадка: требуемые давление и натяг (Ляме)."),
            TableTab("Подшипники", bearingsCheckGrid,
                "Реакции и ресурс: P = (X·Fr + Y·Fa)·Kб, L10 = (C/P)^p (p = 3 — шарики, 10/3 — ролики), Lh = 10⁶·L10/(60·n). Угол поворота ≤ [θ]."),
            TableTab("Жёсткость", stiffnessGrid,
                "Прогиб в пролёте ≤ [f]/l·l, под колесом ≤ 0.01·m; закручивание φ0 ≤ [φ0]; рабочая частота вне 0.7…1.3 критической (метод Рэлея, опоры жёсткие)."),
        };
        Tables.SelectedIndex = 0;
    }

    private static TabItem TableTab(string header, DataGrid grid, string note)
    {
        var text = new TextBlock { Text = note, Foreground = Palette.TextDim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 2, 2, 4) };
        DockPanel.SetDock(text, Dock.Top);
        return new TabItem { Header = header, Content = new DockPanel { Children = { text, grid } } };
    }

    // ================= Обновление =================

    private void Refresh()
    {
        _updating = true;
        try
        {
            Title = $"{_doc.Title} — модуль «Вал» — Sopromat";
            var s = _doc.Shaft;
            ShaftRow.Sync(_steps, s.Steps.Count, i => new StepRow(_doc, i));
            ShaftRow.Sync(_joints, s.Joints.Count, i => new JointRow(_doc, i));
            ShaftRow.Sync(_bearings, s.Bearings.Count, i => new BearingRow(_doc, i));
            ShaftRow.Sync(_loads, s.Loads.Count, i => new LoadRow(_doc, i));
            RefreshResults();
            RefreshMaterial();
            Sync();
        }
        finally { _updating = false; }
        RefreshSummary();
        var r = _doc.Result;
        _status.Text = _doc.Error is { } e ? "⚠ " + e
            : r is null ? "" : $"Расчёт выполнен: сечений {r.Sections.Count}, соединений {r.Joints.Count}, опор {r.Bearings.Count}. " +
                               (r.AllOk ? "Все проверки пройдены." : "Не пройдено: " + string.Join(", ", Failed(r)) + ".");
        _status.Foreground = _doc.Error is not null || r is { AllOk: false } ? Palette.Error : Palette.Ok;
        View.InvalidateVisual();
    }

    private static string F(double v, string fmt) => double.IsFinite(v) ? v.ToString(fmt, Culture) : "∞";

    /// <summary>Какие группы проверок не пройдены — для строки состояния и итогов.</summary>
    private static IEnumerable<string> Failed(ShaftResult r)
    {
        if (!r.StaticOk) yield return "статическая прочность";
        if (!r.FatigueOk) yield return "выносливость";
        if (!r.JointsOk) yield return "шпонки и посадки";
        if (!r.BearingsOk) yield return "подшипники";
        if (r.Stiffness is { } s && !(s.DeflectionOk && s.TwistOk)) yield return "жёсткость";
        if (r.Stiffness is { CriticalOk: false }) yield return "резонанс";
    }

    private void RefreshResults()
    {
        var r = _doc.Result;
        double? selected = (ChecksGrid.SelectedItem as SectionCheckRow)?.XValue;
        Checks.Clear(); _bearingChecks.Clear(); _jointChecks.Clear(); _stiffness.Clear();
        if (r is null) return;
        foreach (var c in r.Sections)
        {
            bool sBad = c.S < r.RequiredFatigueSafety, tBad = c.SigmaEq > r.AllowableStress;
            string status = tBad ? "текучесть!" : sBad ? "выносливость!" : "OK";
            Checks.Add(new SectionCheckRow(c.X, (c.X / mm).ToString("0.#", Culture), c.Name, (c.D / mm).ToString("0.#", Culture),
                F(c.M, "0.0"), F(c.T, "0.0"), F(c.SigmaEq / 1e6, "0.0"), F(c.StaticSafety, "0.0"),
                F(c.KSigma, "0.00") + (c.KIncludesSize ? "*" : ""), F(c.KTau, "0.00") + (c.KIncludesSize ? "*" : ""),
                F(c.KSigmaD, "0.00"), F(c.KTauD, "0.00"), F(c.SSigma, "0.0"), F(c.STau, "0.0"), F(c.S, "0.00"), status, sBad || tBad));
        }
        foreach (var j in r.Joints)
        {
            bool fit = j.Kind == JointKind.PressFit;
            _jointChecks.Add(new JointCheckRow(j.Name, F(j.Torque, "0"), (j.WorkingLength / mm).ToString("0.#", Culture),
                fit ? "—" : F(j.Crush / 1e6, "0.0"), fit ? "—" : F(j.AllowableCrush / 1e6, "0"),
                j.Kind == JointKind.Keyway ? F(j.Shear / 1e6, "0.0") : "—", j.Kind == JointKind.Keyway ? F(j.AllowableShear / 1e6, "0") : "—",
                fit ? F(j.Pressure / 1e6, "0.0") : "—", fit ? F(j.MeasuredInterference * 1e6, "0") : "—",
                j.Ok ? "OK" : "не проходит", j.Detail, !j.Ok));
        }
        foreach (var b in r.Bearings)
        {
            var re = r.Reactions[b.Index];
            bool bad = !b.LifeOk || !b.SlopeOk;
            _bearingChecks.Add(new BearingCheckRow(b.Name, (re.X / mm).ToString("0.#", Culture), F(re.Rv, "0"), F(re.Rh, "0"), F(b.Fr, "0"), F(b.Fa, "0"),
                $"{b.X:0.##} / {b.Y:0.##}", F(b.P, "0"), b.C > 0 ? F(b.C / 1e3, "0.#") : "—",
                double.IsNaN(b.Lh) ? "—" : F(b.Lh, "0"), F(b.RequiredLh, "0"), F(b.Slope * 1e3, "0.00"), F(b.AllowableSlope * 1e3, "0.0"),
                !b.LifeOk ? "ресурс!" : !b.SlopeOk ? "перекос!" : "OK", b.Note, bad));
        }
        if (r.Stiffness is { } st)
        {
            foreach (var d in st.Deflections)
                _stiffness.Add(new StiffnessRow($"Прогиб: {d.Name}", $"{d.F / mm:0.0000} мм", $"{d.Allowable / mm:0.0000} мм", d.Ok ? "OK" : "не проходит", !d.Ok));
            const double deg = 180 / Math.PI;
            _stiffness.Add(new StiffnessRow("Относительный угол закручивания φ0", $"{st.TwistRate * deg:0.000} °/м", $"{st.AllowableTwist * deg:0.##} °/м",
                st.TwistOk ? "OK" : "не проходит", !st.TwistOk));
            _stiffness.Add(new StiffnessRow("Полный угол закручивания вала", $"{st.TotalTwist * deg:0.000}°", "—", "", false));
            _stiffness.Add(new StiffnessRow("Критическая частота вращения nкр (Рэлей)",
                st.CriticalSpeed is { } nc ? $"{nc:0} об/мин" : "— (нет плотности)",
                st.Speed > 0 ? $"n = {st.Speed:0} вне {(st.CriticalSpeed is { } c ? $"{0.7 * c:0}…{1.3 * c:0}" : "—")}" : "n не задана",
                st.CriticalOk ? (st.Speed > 0 ? "OK" : "") : "резонанс!", !st.CriticalOk));
        }
        if (selected is { } sx) ChecksGrid.SelectedItem = Checks.FirstOrDefault(c => Math.Abs(c.XValue - sx) < 1e-7);
    }

    private void SelectNearestSection(double x)
    {
        if (Checks.Count == 0) return;
        var row = Checks.MinBy(c => Math.Abs(c.XValue - x));
        Tables.SelectedIndex = TabChecks;
        ChecksGrid.SelectedItem = row;
        ChecksGrid.ScrollIntoView(row, null);
    }

    // ---- Итоги слева ----

    private void RefreshSummary()
    {
        var p = new StackPanel { Spacing = 3, Margin = new Thickness(8, 6) };
        _summary.Content = p;
        var s = _doc.Shaft; var r = _doc.Result;
        void Head(string t) => p.Children.Add(new TextBlock { Text = t, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 2) });
        void Line(string t, IBrush? brush = null) => p.Children.Add(new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Foreground = brush ?? Palette.Text });

        Head(s.Name);
        Line($"L = {s.Length / mm:0.#} мм, ступеней {s.Steps.Count}, ⌀{s.Steps.Min(x => x.Diameter) / mm:0.#}…{s.Steps.Max(x => x.Diameter) / mm:0.#}");
        Line($"{s.Material.Name}: σт = {s.Material.YieldStrength / 1e6:0} МПа, σв = {s.Material.UltimateStrength / 1e6:0} МПа", Palette.TextDim);
        if (r is null)
        {
            Head("Расчёт не выполнен");
            Line(_doc.Error ?? "", Palette.Error);
            return;
        }
        Head("Статическая прочность");
        var worstStatic = r.Sections.MaxBy(c => c.SigmaEq);
        Line(worstStatic is null ? "—" : $"σэкв max = {worstStatic.SigmaEq / 1e6:0.0} МПа ({worstStatic.Name}), [σ] = {r.AllowableStress / 1e6:0} МПа",
            r.StaticOk ? Palette.Ok : Palette.Error);
        Head("Выносливость");
        var crit = r.Critical;
        Line(crit is null ? "—" : $"S min = {crit.S:0.00} при [S] = {r.RequiredFatigueSafety:0.0#}\n{crit.Name}, x = {crit.X / mm:0.#} мм",
            r.FatigueOk ? Palette.Ok : Palette.Error);
        Line($"σ−1 = {r.SigmaMinus1 / 1e6:0} МПа, τ−1 = {r.TauMinus1 / 1e6:0} МПа", Palette.TextDim);
        if (r.Joints.Count > 0)
        {
            Head("Шпонки и посадки");
            foreach (var j in r.Joints)
                Line(j.Kind == JointKind.PressFit
                        ? $"{j.Name}: натяг ≥ {j.MeasuredInterference * 1e6:0} мкм (p = {j.Pressure / 1e6:0.0} МПа)"
                        : $"{j.Name}: σсм = {j.Crush / 1e6:0} МПа ≤ {j.AllowableCrush / 1e6:0}",
                    j.Ok ? Palette.Ok : Palette.Error);
        }
        Head("Подшипники");
        foreach (var b in r.Bearings)
            Line($"{b.Name}: Fr = {b.Fr:0} Н" + (b.Fa > 0.5 ? $", Fa = {b.Fa:0} Н" : "") +
                 (double.IsNaN(b.Lh) ? "" : $", Lh = {b.Lh:0} ч") + $", θ = {b.Slope * 1e3:0.00} мрад",
                b.LifeOk && b.SlopeOk ? Palette.Ok : Palette.Error);
        if (r.Stiffness is { } st)
        {
            Head("Жёсткость и колебания");
            var fmax = r.MaxDeflection;
            Line($"Прогиб max {fmax.W / mm:0.0000} мм (x = {fmax.X / mm:0} мм)", st.DeflectionOk ? Palette.Ok : Palette.Error);
            Line($"φ0 = {st.TwistRate * 180 / Math.PI:0.00} °/м ≤ {st.AllowableTwist * 180 / Math.PI:0.##}", st.TwistOk ? Palette.Ok : Palette.Error);
            if (st.CriticalSpeed is { } nc)
                Line($"nкр = {nc:0} об/мин" + (st.Speed > 0 ? $", n = {st.Speed:0}" : ""), st.CriticalOk ? Palette.Ok : Palette.Error);
        }
        foreach (var w in r.Warnings) Line("⚠ " + w, new SolidColorBrush(Palette.StressHigh));

        // Подробности выбранного сечения.
        if (ChecksGrid.SelectedItem is SectionCheckRow row && r.Sections.FirstOrDefault(c => Math.Abs(c.X - row.XValue) < 1e-7 && c.Name == row.Name) is { } c)
        {
            Head("Сечение: " + c.Name);
            Line($"x = {c.X / mm:0.#} мм, ⌀{c.D / mm:0.#} мм, W = {c.W / 1e-9:0} мм³, Wp = {c.Wp / 1e-9:0} мм³");
            static double Z(double v) => Math.Abs(v) < 0.05 ? 0 : v;   // без «−0»
            Line($"M = {Z(c.M):0.0} Н·м, T = {Z(c.T):0.0} Н·м, N = {Z(c.N):0} Н");
            Line($"σи = {c.SigmaBend / 1e6:0.0} МПа, τ = {c.Tau / 1e6:0.0} МПа, σэкв = {c.SigmaEq / 1e6:0.0} МПа, nт = {F(c.StaticSafety, "0.0")}");
            Line(c.Basis, Palette.TextDim);
            if (c.AlphaSigma is { } a) Line($"Теоретический ασ = {a:0.00}; эффективный Kσ = {c.KSigma:0.00}, Kτ = {c.KTau:0.00}");
            Line(c.KIncludesSize
                ? $"Kσ/Kd = {c.KSigma:0.00}, Kτ/Kd = {c.KTau:0.00} (масштаб учтён)"
                : $"Масштабный фактор Kd = {c.Kd:0.00}");
            Line($"Шероховатость KFσ = {c.KFSigma:0.00}, KFτ = {c.KFTau:0.00}; упрочнение Kv = {s.Design.Hardening:0.0#}");
            Line($"KσD = {c.KSigmaD:0.00}, KτD = {c.KTauD:0.00}");
            Line($"Sσ = {F(c.SSigma, "0.00")}, Sτ = {F(c.STau, "0.00")}, S = {F(c.S, "0.00")}", c.S < r.RequiredFatigueSafety ? Palette.Error : Palette.Ok);
            if (c.Kind == ShaftSectionKind.Fillet)
                Line("Чтобы снизить концентрацию: увеличьте радиус галтели, уменьшите перепад диаметров или сделайте поднутрение.", Palette.TextDim);
        }
    }

    // ---- Материал и параметры ----

    private void RefreshMaterial()
    {
        // Не перестраиваем панель, пока в ней идёт ввод.
        if (_material.Children.Count > 0 && (FocusManager?.GetFocusedElement() as Visual)?.GetVisualAncestors().Contains(_material) == true) return;
        _material.Children.Clear();
        var s = _doc.Shaft; var m = s.Material; var d = s.Design;
        void Field(string label, string value, string note, Action<double> set)
        {
            var box = new TextBox { Text = value, Width = 90 };
            void Commit() { if (TryParse(box.Text, out double v) && v >= 0) set(v); else box.Text = value; }
            box.LostFocus += (_, _) => { if (box.Text != value) Commit(); };
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Commit(); e.Handled = true; } };
            _material.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8,
                Children =
                {
                    new TextBlock { Text = label, Width = 230, VerticalAlignment = VerticalAlignment.Center },
                    box,
                    new TextBlock { Text = note, Foreground = Palette.TextDim, VerticalAlignment = VerticalAlignment.Center },
                },
            });
        }
        void Section(string title) => _material.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 2) });
        _material.Children.Add(new TextBlock { Text = m.Name, FontWeight = FontWeight.SemiBold });
        Field("E, МПа", (m.E / 1e6).ToString("0", Culture), "", v => _doc.Edit(x => x.Material.E = v * 1e6));
        Field("σт, МПа", (m.YieldStrength / 1e6).ToString("0", Culture), "предел текучести", v => _doc.Edit(x => x.Material.YieldStrength = v * 1e6));
        Field("σв, МПа", (m.UltimateStrength / 1e6).ToString("0", Culture), "временное сопротивление", v => _doc.Edit(x => x.Material.UltimateStrength = v * 1e6));
        Field("σ−1, МПа", d.SigmaMinus1 > 0 ? (d.SigmaMinus1 / 1e6).ToString("0", Culture) : "0", "0 — принять 0.43·σв", v => _doc.Edit(x => x.Design.SigmaMinus1 = v * 1e6));
        Field("τ−1, МПа", d.TauMinus1 > 0 ? (d.TauMinus1 / 1e6).ToString("0", Culture) : "0", "0 — принять 0.58·σ−1", v => _doc.Edit(x => x.Design.TauMinus1 = v * 1e6));
        Field("Запас по текучести n", d.StaticSafety.ToString("0.##", Culture), "[σ] = σт / n", v => { if (v > 0) _doc.Edit(x => x.Design.StaticSafety = v); });
        Field("Требуемый запас выносливости [S]", d.FatigueSafety.ToString("0.##", Culture), "обычно 1.5…2.5", v => { if (v > 0) _doc.Edit(x => x.Design.FatigueSafety = v); });
        Field("Упрочнение Kv", d.Hardening.ToString("0.##", Culture), "1 — нет; ТВЧ, накатка роликами — 1.3…2.5", v => { if (v > 0) _doc.Edit(x => x.Design.Hardening = v); });
        Section("Работа вала и подшипники");
        Field("Частота вращения n, об/мин", d.Speed.ToString("0.#", Culture), "для ресурса подшипников и резонанса", v => _doc.Edit(x => x.Design.Speed = v));
        Field("Требуемый ресурс [Lh], ч", d.RequiredLife.ToString("0", Culture), "редукторы общего назначения — 10 000…25 000", v => { if (v > 0) _doc.Edit(x => x.Design.RequiredLife = v); });
        Field("Коэффициент нагрузки Kб", d.BearingLoadFactor.ToString("0.##", Culture), "спокойная 1.0…1.2, умеренные толчки 1.3…1.8", v => { if (v > 0) _doc.Edit(x => x.Design.BearingLoadFactor = v); });
        Section("Соединения");
        Field("[σ]см, МПа", (d.AllowableCrush / 1e6).ToString("0", Culture), "стальная ступица 100…150, чугунная 60…80", v => { if (v > 0) _doc.Edit(x => x.Design.AllowableCrush = v * 1e6); });
        Field("[τ]ср шпонки, МПа", (d.AllowableKeyShear / 1e6).ToString("0", Culture), "шпонки из стали 45 — 60…90", v => { if (v > 0) _doc.Edit(x => x.Design.AllowableKeyShear = v * 1e6); });
        Field("Трение в посадке f", d.FitFriction.ToString("0.###", Culture), "сборка прессованием 0.08, нагревом 0.14", v => { if (v > 0) _doc.Edit(x => x.Design.FitFriction = v); });
        Field("Запас сцепления посадки K", d.FitSafety.ToString("0.##", Culture), "1.5…3", v => { if (v > 0) _doc.Edit(x => x.Design.FitSafety = v); });
        Section("Жёсткость");
        Field("[f] / l между опорами", d.DeflectionRatio.ToString("0.#####", Culture), "0.0002…0.0003", v => { if (v > 0) _doc.Edit(x => x.Design.DeflectionRatio = v); });
        Field("[φ0], °/м", (d.AllowableTwist * 180 / Math.PI).ToString("0.##", Culture), "0.5…1 °/м", v => { if (v > 0) _doc.Edit(x => x.Design.AllowableTwist = v * Math.PI / 180); });
        var finishes = new[] { "полирование Ra 0.4", "шлифование Ra 0.8", "чистовое точение Ra 1.6", "точение Ra 3.2", "черновое точение Ra 6.3" };
        var finish = new ComboBox { ItemsSource = finishes, SelectedIndex = (int)d.Finish, Width = 200 };
        finish.SelectionChanged += (_, _) => { if (!_updating && finish.SelectedIndex >= 0) _doc.Edit(x => x.Design.Finish = (SurfaceFinish)finish.SelectedIndex); };
        _material.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { new TextBlock { Text = "Шероховатость поверхности", Width = 230, VerticalAlignment = VerticalAlignment.Center }, finish },
        });
    }

    // ================= Команды =================

    private DataGrid? CurrentGrid => (Tables.SelectedItem as TabItem)?.Content is DockPanel dp ? dp.Children.OfType<DataGrid>().FirstOrDefault() : null;

    private void AddStep()
    {
        int after = StepsGrid.SelectedItem is StepRow r ? r.Index : _doc.Shaft.Steps.Count - 1;
        _doc.Edit(s =>
        {
            var last = s.Steps[Math.Max(after, 0)];
            s.Steps.Insert(after + 1, new ShaftStep(Math.Max(20 * mm, last.Length / 2), last.Diameter) { FilletRight = last.FilletRight });
        });
        Tables.SelectedIndex = TabSteps;
        StepsGrid.SelectedItem = _steps.ElementAtOrDefault(after + 1);
        ShowMessage("Ступень добавлена — задайте длину и диаметр в таблице.");
    }

    private void DeleteSelected()
    {
        var grid = CurrentGrid;
        if (grid is null) return;
        var idx = grid.SelectedItems.OfType<ShaftRow>().Select(r => r.Index).OrderByDescending(i => i).ToList();
        if (idx.Count == 0) { ShowMessage("Выберите строки в таблице.", error: true); return; }
        if (grid == StepsGrid && idx.Count >= _doc.Shaft.Steps.Count) { ShowMessage("У вала должна остаться хотя бы одна ступень.", error: true); return; }
        _doc.Edit(s =>
        {
            foreach (int i in idx)
            {
                if (grid == StepsGrid) s.Steps.RemoveAt(i);
                else if (grid == _jointsGrid) s.Joints.RemoveAt(i);
                else if (grid == _bearingsGrid) s.Bearings.RemoveAt(i);
                else if (grid == _loadsGrid) s.Loads.RemoveAt(i);
            }
        });
    }

    private async Task AddJoint(JointKind kind)
    {
        var s = _doc.Shaft;
        var steps = s.Steps.Select((st, i) => $"Ступень {i + 1}: ⌀{st.Diameter / mm:0.#} × {st.Length / mm:0.#} мм (x = {s.StepStart(i) / mm:0.#})").ToList();
        int pre = StepsGrid.SelectedItem is StepRow r ? r.Index : s.Steps.IndexOf(s.Steps.MaxBy(x => x.Length)!);
        int k = await Dialogs.Choose(this, ShaftAnalysis.JointName(kind), "На какой ступени:", steps, pre);
        if (k < 0) return;
        var step = s.Steps[k];
        double a = s.StepStart(k), d = step.Diameter / mm, len = step.Length;
        var j = new ShaftJoint { Kind = kind };
        switch (kind)
        {
            case JointKind.Keyway:
                var (b, _, t1) = ShaftStandards.Key(d);
                j.Width = b * mm; j.Depth = t1 * mm;
                j.Length = Math.Max(len - 10 * mm, len * 0.7); j.Start = a + (len - j.Length) / 2;
                break;
            case JointKind.StraightSpline or JointKind.InvoluteSpline:
                j.Depth = Math.Round(d * 0.06 * 2) / 2 * mm; j.Start = a; j.Length = len;
                break;
            case JointKind.PressFit:
                j.Start = a; j.Length = len;
                break;
            default:
                j.Width = (d < 30 ? 1.3 : d < 50 ? 1.9 : 2.2) * mm; j.Depth = Math.Max(0.5, Math.Round(d * 0.035 * 10) / 10) * mm;
                j.Start = Math.Max(a, a + len - j.Width - 2 * mm);   // у правого края ступени, но в её пределах
                break;
        }
        _doc.Edit(x => x.Joints.Add(j));
        Tables.SelectedIndex = TabJoints;
        _jointsGrid.SelectedItem = _joints.LastOrDefault();
        ShowMessage($"{ShaftAnalysis.JointName(kind)} добавлен(а) на ступень {k + 1}" +
                    (kind == JointKind.Keyway ? $": {j.Width / mm:0.#}×{j.Depth / mm:0.#} мм по ГОСТ 23360." : ".") + " Размеры и положение — в таблице «Соединения».");
    }

    private async void AddBearing()
    {
        var items = BearingRow.Catalog().Prepend("— без каталога (задать C, C0 в таблице) —").ToList();
        int k = await Dialogs.Choose(this, "Подшипник", "Шариковый радиальный (ГОСТ 8338), серии 200 и 300; уточняйте C, C0 по каталогу:", items);
        if (k < 0) return;
        var size = k == 0 ? null : ShaftStandards.Bearings.OrderBy(b => b.D).ThenBy(b => b.Designation).ElementAt(k - 1);
        // Опору ставим на ступень с диаметром подшипника, если такая есть.
        var s0 = _doc.Shaft;
        int stepIdx = size is null ? -1 : s0.Steps.FindIndex(st => Math.Abs(st.Diameter - size.D * mm) < 1e-6);
        double x = stepIdx >= 0 ? s0.StepStart(stepIdx) + s0.Steps[stepIdx].Length / 2 : s0.Length / 2;
        _doc.Edit(s => s.Bearings.Add(new ShaftBearing
        {
            X = x, Axial = s.Bearings.Count == 0, Designation = size?.Designation ?? "",
            Kind = size?.Kind ?? BearingKind.BallRadial, C = size?.C ?? 0, C0 = size?.C0 ?? 0,
        }));
        Tables.SelectedIndex = TabBearings;
        _bearingsGrid.SelectedItem = _bearings.LastOrDefault();
        ShowMessage("Опора добавлена — уточните x в таблице «Опоры».");
    }

    private void AddLoad()
    {
        _doc.Edit(s => s.Loads.Add(new ShaftLoad { X = s.Length / 2 }));
        Tables.SelectedIndex = TabLoads;
        _loadsGrid.SelectedItem = _loads.LastOrDefault();
        ShowMessage("Нагрузка добавлена — задайте x и значения в таблице «Нагрузки».");
    }

    /// <summary>Силы в зацеплении цилиндрической передачи по моменту и делительному диаметру.</summary>
    private async Task AddGear()
    {
        var r = await Dialogs.Form(this, "Зубчатое колесо",
            "Ft = 2T/d, Fr = Ft·tg α / cos β, Fa = Ft·tg β, момент от осевой силы Fa·d/2 — в плоскости Fr. Окружная сила — в горизонтальной плоскости, радиальная — к оси вала.",
            new[]
            {
                new Dialogs.FormField("Положение x, мм", (_doc.Shaft.Length / 2 / mm).ToString("0", Culture)),
                new Dialogs.FormField("Делительный диаметр d, мм", "200"),
                new Dialogs.FormField("Крутящий момент T, Н·м", "300"),
                new Dialogs.FormField("Угол наклона зуба β, °", "0"),
                new Dialogs.FormField("Угол зацепления α, °", "20"),
                new Dialogs.FormField("Модуль m, мм (для прогиба под колесом)", "2.5"),
                new Dialogs.FormField("Масса колеса, кг (для резонанса)", "0"),
            },
            new[]
            {
                new Dialogs.FormChoice("Колесо", new[] { "ведомое — момент подводится к валу", "ведущее — момент снимается с вала" }, 0),
                new Dialogs.FormChoice("Зацепление", new[] { "сверху (Fr вниз)", "снизу (Fr вверх)" }, 0),
            });
        if (r is null) return;
        var v = new double[7];
        for (int i = 0; i < 7; i++)
            if (!TryParse(r.Values[i], out v[i])) { ShowMessage("Неверные параметры колеса.", error: true); return; }
        double x = v[0] * mm, d = v[1] * mm, T = v[2], beta = v[3] * Math.PI / 180, alpha = v[4] * Math.PI / 180;
        if (!(d > 0) || !(T > 0)) { ShowMessage("Диаметр и момент должны быть положительными.", error: true); return; }
        double ft = 2 * T / d, fr = ft * Math.Tan(alpha) / Math.Cos(beta), fa = ft * Math.Tan(beta);
        int up = r.Choices[1] == 0 ? -1 : 1;
        var load = new ShaftLoad
        {
            X = x, Fh = ft, Fv = up * fr, Fa = fa, Mv = fa * d / 2 * -up, T = r.Choices[0] == 0 ? T : -T,
            Module = Math.Max(v[5], 0) * mm, Mass = Math.Max(v[6], 0),
            Note = $"колесо d = {v[1]:0}",
        };
        _doc.Edit(s => s.Loads.Add(load));
        Tables.SelectedIndex = TabLoads;
        _loadsGrid.SelectedItem = _loads.LastOrDefault();
        ShowMessage($"Колесо: Ft = {ft:0} Н, Fr = {fr:0} Н, Fa = {fa:0} Н, T = {T:0} Н·м. Не забудьте противоположный момент (муфта, шкив) — сумма T должна быть 0.");
    }

    private async Task PickMaterial()
    {
        var items = Catalog.Materials.Select(x => $"{x.Name}   σт = {x.YieldStrength / 1e6:0} МПа, σв = {x.UltimateStrength / 1e6:0} МПа").ToList();
        int k = await Dialogs.Choose(this, "Материал вала", "Типовые значения; уточняйте по сертификату:", items);
        if (k < 0) return;
        _doc.Edit(s => s.Material = Catalog.Materials[k].Clone());
    }

    // ---- Файлы ----

    private static readonly FilePickerFileType ShaftType = new("Вал Sopromat") { Patterns = new[] { "*" + ShaftFile.Extension } };

    private async Task<bool> ConfirmDiscard()
    {
        if (!_doc.IsDirty) return true;
        int k = await Dialogs.Ask(this, "Вал изменён", "Сохранить изменения?", "Сохранить", "Не сохранять", "Отмена");
        return k switch { 0 => await SaveShaft(false), 1 => true, _ => false };
    }

    private async Task NewShaft()
    {
        if (await ConfirmDiscard()) _doc.Replace(ShaftDocument.Empty(), null);
    }

    private async Task LoadExample()
    {
        if (await ConfirmDiscard()) _doc.Replace(ShaftFile.GearboxShaft(), null);
    }

    private async Task OpenShaft()
    {
        if (!await ConfirmDiscard()) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Открыть вал", FileTypeFilter = new[] { ShaftType } });
        if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path) return;
        try { _doc.Open(path); }
        catch (Exception ex) when (ex is ProjectFormatException or IOException or UnauthorizedAccessException) { ShowMessage(ex.Message, error: true); }
    }

    private async Task<bool> SaveShaft(bool ask)
    {
        string? path = ask ? null : _doc.FilePath;
        if (path is null)
        {
            var f = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Сохранить вал", DefaultExtension = "shaft.json", SuggestedFileName = "Вал" + ShaftFile.Extension, FileTypeChoices = new[] { ShaftType },
            });
            path = f?.TryGetLocalPath();
            if (path is null) return false;
        }
        try { _doc.Save(path); ShowMessage("Сохранено: " + path); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowMessage("Не удалось сохранить: " + ex.Message, error: true); return false; }
    }

    private async Task ExportPdf()
    {
        if (_doc.Result is null) { ShowMessage("Нет результатов: " + _doc.Error, error: true); return; }
        var f = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Отчёт PDF", DefaultExtension = "pdf", SuggestedFileName = _doc.Shaft.Name + ".pdf",
            FileTypeChoices = new[] { new FilePickerFileType("PDF") { Patterns = new[] { "*.pdf" } } },
        });
        if (f?.TryGetLocalPath() is not { } path) return;
        try
        {
            using (var stream = File.Create(path)) ShaftReport.Write(stream, _doc);
            ShowMessage("Отчёт сохранён: " + path);
        }
        catch (Exception ex) { ShowMessage("Не удалось сохранить отчёт: " + ex.Message, error: true); }
    }

    private async Task Help() => await Dialogs.Info(this, "Модуль «Вал»", """
        Порядок работы
        1. Ступени — таблица «Ступени»: длина, диаметр, отверстие; галтель — радиус перехода к следующей ступени,
           фаски — на торцах. Кнопка «Ступень» добавляет ступень после выбранной.
        2. Соединения — «Шпонка», «Шлицы», «Посадка», «Канавка»: выберите ступень, размеры подставятся
           (шпонка — по ГОСТ 23360), уточните в таблице «Соединения».
        3. Опоры — подшипники; одна опора воспринимает осевую силу (отметка «Осевая»).
        4. Нагрузки — «Колесо» считает силы в зацеплении; остальное — строкой в таблице «Нагрузки».
           Fв — вертикальная плоскость (вниз — минус), Fг — горизонтальная, Fa — осевая;
           T — крутящий момент: подводимый «+», снимаемый «−», сумма должна быть равна 0.
        5. Материал и запасы — σт, σв, пределы выносливости, [S], шероховатость, упрочнение.

        Расчёт
        Изгиб в двух плоскостях — методом перемещений, M = √(Mв² + Mг²); кручение — по равновесию.
        Статика: σэкв = √(σ² + 4τ²) по III теории (номинальные напряжения) ≤ [σ] = σт / n.
        Выносливость (ГОСТ 25.504): изгиб — симметричный цикл, кручение — отнулевой;
          KσD = (Kσ/Kd + 1/KF − 1)/Kv,  Sσ = σ−1 / (KσD·σa + ψσ·σm),  Sτ = τ−1 / (KτD·τa + ψτ·τm),
          S = Sσ·Sτ / √(Sσ² + Sτ²) ≥ [S].
        Концентраторы: галтель — ασ, ατ по Петерсону и K = 1 + q(α − 1);
          шпоночный паз, шлицы — табличные Kσ, Kτ (Дунаев, Леликов) по σв, паз уменьшает W и Wp;
          посадка с натягом — Kσ/Kd по диаметру и σв (масштаб учтён, отмечено «*»);
          канавка под стопорное кольцо — Kσ = 5, Kτ = 3 (оценка сверху).
        В каждом сечении берётся свой концентратор; если их несколько в одном месте — проверяется каждый.

        Соединения: шпонка — σсм = 2T/(d·lp·(h − t1)) и τср = 2T/(d·b·lp), lp = l − b для паза концевой фрезой;
          шлицы — σсм = 2T/(0.75·z·h·l·dср); посадка — p = K·√(Ft² + Fa²)/(π·d·l·f), натяг по Ляме + поправка на шероховатость.
        Подшипники: P = (X·Fr + Y·Fa)·Kб, X, Y — по Fa/C0 и e; L10 = (C/P)^p, Lh = 10⁶·L10/(60·n); угол поворота ≤ [θ].
        Жёсткость: прогиб в пролёте ≤ [f]/l·l, под колесом ≤ 0.01·m; φ0 = T/(G·Ip) ≤ [φ0].
        Колебания: первая критическая частота по Рэлею (прогиб от веса вала и масс деталей, опоры жёсткие);
          рабочая частота должна быть вне 0.7…1.3·nкр.

        Схема: курсор показывает значения в сечении; щелчок — выбор расчётного сечения.
        """);

    // ================= Прочее =================

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        bool inText = FocusManager?.GetFocusedElement() is TextBox;
        if (e.KeyModifiers.HasFlag(CommandModifier))
        {
            switch (e.Key)
            {
                case Key.Z when !inText: _doc.Undo(); break;
                case Key.Y when !inText: _doc.Redo(); break;
                case Key.S: _ = SaveShaft(false); break;
                case Key.O: _ = OpenShaft(); break;
                case Key.N: _ = NewShaft(); break;
                default: return;
            }
            e.Handled = true;
        }
        else if (e.Key == Key.F1) { _ = Help(); e.Handled = true; }
        else if (e.Key is Key.Delete or Key.Back && !inText && FocusManager?.GetFocusedElement() is Visual v && v.FindAncestorOfType<DataGrid>(includeSelf: true) is not null)
        {
            DeleteSelected();
            e.Handled = true;
        }
    }

    private bool _forceClose;

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_forceClose || !_doc.IsDirty) return;
        e.Cancel = true;
        if (await ConfirmDiscard()) { _forceClose = true; Close(); }
    }

    private void ShowMessage(string text, bool error = false)
    {
        _status.Text = text;
        _status.Foreground = error ? Palette.Error : Palette.Text;
    }
}
