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

/// <summary>Главное окно: таблицы ввода и результатов, команды над сечениями, материалами, загружениями.</summary>
public partial class MainWindow
{
    // ================= Таблицы =================

    private void BuildPanels()
    {
        IEnumerable<string> Sections() => _doc.Model.Sections.Select(s => $"{s.Id}: {s.Name}");
        IEnumerable<string> Materials() => _doc.Model.Materials.Select(s => $"{s.Id}: {s.Name}");

        _nodesGrid = GridFactory.Grid(_nodes).Text("№", nameof(NodeRow.Id), true, 50)
            .Text("X, {L}", nameof(NodeRow.X)).Text("Y, {L}", nameof(NodeRow.Y)).Text("Опора", nameof(NodeRow.Support), true, 170);
        Register(_nodesGrid, rows => _doc.Edit(m => { foreach (NodeRow r in rows) m.DeleteNode(r.Id); }));

        _barsGrid = GridFactory.Grid(_bars).Text("№", nameof(BarRow.Id), true, 54)
            .Text("Нач.", nameof(BarRow.Start), width: 50).Text("Кон.", nameof(BarRow.End), width: 50)
            .Text("L, {L}", nameof(BarRow.Length), true, 60)
            .Combo("Сечение", nameof(BarRow.Section), Sections, 170)
            .Combo("Материал", nameof(BarRow.Material), Materials, 120)
            .Check("Шарн. н.", nameof(BarRow.StartHinge)).Check("Шарн. к.", nameof(BarRow.EndHinge))
            .Text("μ", nameof(BarRow.Mu), width: 50);
        Register(_barsGrid, rows => _doc.Edit(m => { foreach (BarRow r in rows) m.DeleteBar(r.Id); }));

        var supportsGrid = _supportsGrid = GridFactory.Grid(_supports).Text("Узел", nameof(SupportRow.Node), true, 54)
            .Combo("Тип", nameof(SupportRow.Kind), () => SupportRow.Kinds, 170)
            .Check("X", nameof(SupportRow.FixX), 36).Check("Y", nameof(SupportRow.FixY), 36).Check("φ", nameof(SupportRow.FixRz), 36)
            .Text("Угол, °", nameof(SupportRow.Angle), width: 60)
            .Text("kx, {K}", nameof(SupportRow.SpringX)).Text("ky, {K}", nameof(SupportRow.SpringY))
            .Text("kφ, {KR}", nameof(SupportRow.SpringRz), width: 90);
        Register(supportsGrid, rows => _doc.Edit(m => { foreach (SupportRow r in rows) m.Supports.RemoveAll(s => s.NodeId == r.Node); }));

        _nodalGrid = GridFactory.Grid(_nodalLoads).Text("Узел", nameof(NodalLoadRow.Node), width: 50)
            .Text("Fx, {F}", nameof(NodalLoadRow.Fx)).Text("Fy, {F}", nameof(NodalLoadRow.Fy)).Text("M, {M}", nameof(NodalLoadRow.Mz));
        _pointGrid = GridFactory.Grid(_pointLoads).Text("Стерж.", nameof(PointLoadRow.Bar), width: 50)
            .Text("a, {L}", nameof(PointLoadRow.Position), width: 60)
            .Text("Fx, {F}", nameof(PointLoadRow.Fx)).Text("Fy, {F}", nameof(PointLoadRow.Fy)).Text("M, {M}", nameof(PointLoadRow.Mz))
            .Check("Местн. оси", nameof(PointLoadRow.Local), 80);
        _distGrid = GridFactory.Grid(_distLoads).Text("Стерж.", nameof(DistributedLoadRow.Bar), width: 50)
            .Text("от, {L}", nameof(DistributedLoadRow.Start), width: 55).Text("до, {L}", nameof(DistributedLoadRow.End), width: 55)
            .Text("q1, {Q}", nameof(DistributedLoadRow.Q1)).Text("q2, {Q}", nameof(DistributedLoadRow.Q2))
            .Combo("Направл.", nameof(DistributedLoadRow.Direction), () => DistributedLoadRow.Directions, 90)
            .Check("Проекц.", nameof(DistributedLoadRow.Projected), 65);
        _tempGrid = GridFactory.Grid(_tempLoads).Text("Стерж.", nameof(TemperatureRow.Bar), width: 50)
            .Text("ΔT, °C", nameof(TemperatureRow.DeltaT), width: 60).Text("ΔTy = T(+y) − T(−y), °C", nameof(TemperatureRow.Gradient), width: 150);
        _settleGrid = GridFactory.Grid(_settlements).Text("Узел", nameof(SettlementRow.Node), width: 50)
            .Text("Δx, мм", nameof(SettlementRow.Dx), width: 60).Text("Δy, мм", nameof(SettlementRow.Dy), width: 60)
            .Text("φ, мрад", nameof(SettlementRow.Rz), width: 60);
        foreach (var g in new[] { _nodalGrid, _pointGrid, _distGrid, _tempGrid, _settleGrid })
            Register(g, rows => DeleteLoads(rows.Cast<object>()));

        var sectionsGrid = _sectionsGrid = GridFactory.Grid(_sections).Text("№", nameof(SectionRow.Id), true, 48)
            .Text("Название", nameof(SectionRow.Name), width: 200)
            .Text("A, {A}", nameof(SectionRow.A)).Text("I, {I}", nameof(SectionRow.I), width: 80)
            .Text("W, {W}", nameof(SectionRow.W), width: 76)
            .Text("Imin, {I}", nameof(SectionRow.IMin), width: 80)
            .Text("Стержней", nameof(SectionRow.Used), true, 70);
        Register(sectionsGrid, rows => DeleteUsed(rows.Cast<SectionRow>().Select(r => r.Id), isSection: true));

        var materialsGrid = GridFactory.Grid(_materials).Text("№", nameof(MaterialRow.Id), true, 48)
            .Text("Название", nameof(MaterialRow.Name), width: 220).Text("E, МПа", nameof(MaterialRow.E), width: 90)
            .Text("σт, МПа", nameof(MaterialRow.Yield), width: 76).Text("σв, МПа", nameof(MaterialRow.Ultimate), width: 76)
            .Text("ρ, кг/м³", nameof(MaterialRow.Density), width: 80)
            .Text("σпц, МПа", nameof(MaterialRow.ProportionalLimit), width: 80)
            .Text("α·10⁶, 1/°C", nameof(MaterialRow.Alpha), width: 80);
        Register(materialsGrid, rows => DeleteUsed(rows.Cast<MaterialRow>().Select(r => r.Id), isSection: false));

        var casesGrid = GridFactory.Grid(_cases).Text("№", nameof(LoadCaseRow.Id), true, 48)
            .Text("Загружение", nameof(LoadCaseRow.Name), width: 240).Text("Нагрузок", nameof(LoadCaseRow.Count), true, 70)
            .Check("Собств. вес", nameof(LoadCaseRow.SelfWeight), 90);
        Register(casesGrid, rows => _doc.Edit(m => { foreach (LoadCaseRow r in rows) m.DeleteLoadCase(r.Id); }));
        var combosGrid = GridFactory.Grid(_combos).Text("№", nameof(CombinationRow.Id), true, 48)
            .Text("Сочетание", nameof(CombinationRow.Name), width: 170).Text("Формула (k*№ + …)", nameof(CombinationRow.Formula), width: 230);
        Register(combosGrid, rows => _doc.Edit(m => { foreach (CombinationRow r in rows) m.Combinations.RemoveAll(c => c.Id == r.Id); }));

        var reactionsGrid = GridFactory.Grid(_reactions, readOnly: true).Text("Узел", "Node", true, 60)
            .Text("Rx, {F}", "Rx", true, 90).Text("Ry, {F}", "Ry", true, 90).Text("M, {M}", "Mz", true, 90);
        var dispGrid = GridFactory.Grid(_displacements, readOnly: true).Text("Узел", "Node", true, 60)
            .Text("ux, мм", "Ux", true, 90).Text("uy, мм", "Uy", true, 90).Text("φ, мрад", "Rz", true, 90);
        // В заголовках — единицы: «н.» — начало стержня, «к.» — конец.
        var forcesGrid = GridFactory.Grid(_forces, readOnly: true).Text("Ст.", "Bar", true, 40).Text("L, {L}", "L", true, 50)
            .Text("N н., {F}", "N1", true, 60).Text("N к., {F}", "N2", true, 60).Text("Q н., {F}", "Q1", true, 60).Text("Q к., {F}", "Q2", true, 60)
            .Text("M н., {M}", "M1", true, 60).Text("M к., {M}", "M2", true, 60)
            .Text("M max, {M}", "MMax", true, 60).Text("x, {L}", "XMax", true, 44).Text("M min, {M}", "MMin", true, 60).Text("x, {L}", "XMin", true, 44)
            .Text("|w| max, мм", "WMax", true, 60);

        var strengthGrid = _strengthGrid = GridFactory.Grid(_strength, readOnly: true).Text("Ст.", "Bar", true, 48)
            .Text("Статус", "Status", true, 150)
            .Text("K = σ/[σ]", "K", true, 90).Text("n факт", "Safety", true, 80)
            .Text("σmax, МПа", "Sigma", true, 110).Text("[σ], МПа", "Allowable", true, 90)
            .Text("x, {L}", "X", true, 64).Text("Загружение", "Case", true, 150)
            .Text("Сечение", "Section", true, 170).Text("Материал", "Material", true, 170);
        strengthGrid.LoadingRow += (_, e) =>
        {
            e.Row.Background = (e.Row.DataContext as StrengthRow)?.State switch
            {
                StrengthStatus.Exceeded => Palette.RowExceeded,
                StrengthStatus.NoData => Palette.RowNoData,
                _ => Brushes.Transparent,
            };
        };
        _strengthSummary = new TextBlock { Margin = new Thickness(2, 4), TextWrapping = TextWrapping.Wrap };
        _safetyBox = new TextBox { Width = 60 };
        _safetyBox.LostFocus += (_, _) => ApplySafety();
        _safetyBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { ApplySafety(); e.Handled = true; } };
        var strengthHeader = new StackPanel
        {
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children =
                    {
                        new TextBlock { Text = "Коэффициент запаса n =", Classes = { "label" }, Margin = new Thickness(2, 0, 4, 0) },
                        _safetyBox,
                        new TextBlock { Text = "[σ] = σт / n.  σ = |N|/A + |M|/W, по огибающей всех загружений и сочетаний.", Classes = { "label" }, Foreground = Palette.TextDim },
                    },
                },
                _strengthSummary,
            },
        };
        DockPanel.SetDock(strengthHeader, Dock.Top);

        _loadsCaption = new TextBlock { Foreground = Palette.Error, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0) };
        _panels[PanelKey.Nodes] = ("Узлы", Panel(_nodesGrid, ("Добавить узел", () => _doc.Edit(m => m.AddNode(0, 0)))));
        _panels[PanelKey.Bars] = ("Стержни", Panel(_barsGrid));
        _panels[PanelKey.Supports] = ("Опоры", Panel(supportsGrid));
        // Под таблицами — только действия, которых нет на ленте (добавление — на ленте шага, экспорт — «Файл»).
        _panels[PanelKey.Sections] = ("Сечения: добавляются на ленте «Сечения», назначаются стержням в таблице «Стержни»", Panel(sectionsGrid));
        _panels[PanelKey.Materials] = ("Материалы", Panel(materialsGrid,
            ("Новый материал (сталь, правьте значения)", () => _doc.Edit(m => m.AddMaterial(Material.Steel())))));
        _panels[PanelKey.Cases] = ("Загружения", Panel(casesGrid));
        _panels[PanelKey.Loads] = ("Нагрузки", LoadsPanel());
        _panels[PanelKey.Combos] = ("Сочетания: формула «k*№ + k*№», например 1.1*1 + 1.2*2", Panel(combosGrid));
        _panels[PanelKey.Reactions] = ("Реакции опор, {F} / {M}", Panel(reactionsGrid));
        _panels[PanelKey.Displacements] = ("Перемещения узлов", Panel(dispGrid));
        _panels[PanelKey.Forces] = ("Усилия в стержнях: начало / конец, экстремумы M", Panel(forcesGrid));
        _panels[PanelKey.Strength] = ("Проверка прочности по огибающей", new DockPanel { Children = { strengthHeader, strengthGrid } });
        _panels[PanelKey.Stability] = ("Устойчивость: рама в целом и сжатые стержни", StabilityPanel());

        foreach (var (grid, sel) in new (DataGrid, Func<object, Selection?>)[]
                 {
                     (_nodesGrid, o => new Selection.NodeSel(((NodeRow)o).Id)),
                     (_barsGrid, o => new Selection.BarSel(((BarRow)o).Id)),
                     (_nodalGrid, o => new Selection.LoadSel(((NodalLoadRow)o).CaseId, ((NodalLoadRow)o).Index)),
                     (_pointGrid, o => new Selection.LoadSel(((PointLoadRow)o).CaseId, ((PointLoadRow)o).Index)),
                     (_distGrid, o => new Selection.LoadSel(((DistributedLoadRow)o).CaseId, ((DistributedLoadRow)o).Index)),
                     (_tempGrid, o => new Selection.LoadSel(((TemperatureRow)o).CaseId, ((TemperatureRow)o).Index)),
                     (_settleGrid, o => new Selection.LoadSel(((SettlementRow)o).CaseId, ((SettlementRow)o).Index)),
                 })
        {
            grid.SelectionChanged += (_, _) =>
            {
                if (_updating || grid.SelectedItems.Count != 1 || grid.SelectedItem is null) return;
                _updating = true;
                try { _doc.Select(sel(grid.SelectedItem)); } finally { _updating = false; }
            };
        }
    }

    private Control LoadsPanel()
    {
        // Три таблицы рядом: узловые, сосредоточенные на стержнях, распределённые.
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("4*,6*,8*"), RowDefinitions = new RowDefinitions("Auto,*") };
        void Add(int col, string caption, DataGrid grid)
        {
            var t = new TextBlock { Text = caption, Margin = new Thickness(2, 2, 2, 2), Foreground = Palette.TextDim };
            grid.Margin = new Thickness(0, 0, col < 2 ? 4 : 0, 0);
            Grid.SetColumn(t, col); Grid.SetColumn(grid, col); Grid.SetRow(grid, 1);
            g.Children.Add(t); g.Children.Add(grid);
        }
        Add(0, "В узлах (глобальные оси)", _nodalGrid);
        Add(1, "Сосредоточенные на стержнях (a — от начала)", _pointGrid);
        Add(2, "Распределённые (пустое «до» — до конца стержня)", _distGrid);
        // Воздействия — на второй вкладке: температура стержней и смещения опор.
        var g2 = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), RowDefinitions = new RowDefinitions("Auto,*") };
        void Add2(int col, string caption, DataGrid grid)
        {
            var t = new TextBlock { Text = caption, Margin = new Thickness(2), Foreground = Palette.TextDim };
            grid.Margin = new Thickness(0, 0, col == 0 ? 4 : 0, 0);
            Grid.SetColumn(t, col); Grid.SetColumn(grid, col); Grid.SetRow(grid, 1);
            g2.Children.Add(t); g2.Children.Add(grid);
        }
        Add2(0, "Температура стержней (α — в таблице материалов, h = 2I/W)", _tempGrid);
        Add2(1, "Смещения опор (только по закреплённым направлениям)", _settleGrid);
        var top = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        top.Children.Add(_loadsCaption);   // видна, только если выбрано сочетание
        top.Children.Add(Buttons(("Удалить выбранные", () => DeleteLoads(
            new[] { _nodalGrid, _pointGrid, _distGrid, _tempGrid, _settleGrid }.SelectMany(x => x.SelectedItems.Cast<object>())))));
        DockPanel.SetDock(top, Dock.Top);
        _actionsTab = new TabItem { Header = "Температура и смещения опор", Content = g2 };
        _loadsInner = new TabControl
        {
            Classes = { "tables" },
            ItemsSource = new[] { new TabItem { Header = "Силы", Content = g }, _actionsTab },
            SelectedIndex = 0,
        };
        var inner = _loadsInner;
        return new DockPanel { Children = { top, inner } };
    }

    private void Register(DataGrid grid, Action<IList<object>> delete) => _deleteRows[grid] = delete;

    private Control Panel(DataGrid grid, params (string text, Action action)[] buttons)
    {
        var all = buttons.ToList();
        if (_deleteRows.TryGetValue(grid, out var del))
            all.Add(("Удалить выбранные", () => { var rows = grid.SelectedItems.Cast<object>().ToList(); if (rows.Count > 0) del(rows); }));
        var dock = new DockPanel();
        if (all.Count > 0) dock.Children.Add(Buttons(all.ToArray()));
        dock.Children.Add(grid);
        return dock;
    }

    private static Control Buttons(params (string text, Action action)[] buttons)
    {
        var sp = new WrapPanel { Margin = new Thickness(0, 0, 0, 3) };
        foreach (var (text, action) in buttons)
        {
            var b = new Button { Content = text, Padding = new Thickness(8, 2), Margin = new Thickness(0, 0, 4, 3) };
            b.Click += (_, _) => action();
            sp.Children.Add(b);
        }
        DockPanel.SetDock(sp, Dock.Top);
        return sp;
    }

    private void DeleteLoads(IEnumerable<object> rows)
    {
        var keys = rows.Select(r => r switch
        {
            NodalLoadRow n => (n.CaseId, n.Index),
            PointLoadRow p => (p.CaseId, p.Index),
            DistributedLoadRow d => (d.CaseId, d.Index),
            TemperatureRow t => (t.CaseId, t.Index),
            SettlementRow s => (s.CaseId, s.Index),
            _ => (-1, -1),
        }).Where(k => k.Item1 >= 0).OrderByDescending(k => k.Item2).ToList();
        if (keys.Count == 0) return;
        _doc.Edit(m =>
        {
            foreach (var (caseId, index) in keys) m.LoadCases.First(c => c.Id == caseId).Loads.RemoveAt(index);
        });
    }

    private void DeleteUsed(IEnumerable<int> ids, bool isSection)
    {
        var list = ids.ToList();
        var used = list.Where(id => _doc.Model.Bars.Any(b => (isSection ? b.SectionId : b.MaterialId) == id)).ToList();
        if (used.Count > 0)
        {
            ShowMessage($"{(isSection ? "Сечения" : "Материалы")} {string.Join(", ", used)} используются стержнями — сначала назначьте другие.", error: true);
            return;
        }
        _doc.Edit(m =>
        {
            if (isSection) m.Sections.RemoveAll(s => list.Contains(s.Id));
            else m.Materials.RemoveAll(s => list.Contains(s.Id));
        });
    }

    private void AddCombination()
    {
        if (_doc.Model.LoadCases.Count == 0) { ShowMessage("Сначала создайте загружения.", error: true); return; }
        _doc.Edit(m =>
        {
            var c = new LoadCombination(m.Combinations.Select(x => x.Id).DefaultIfEmpty(0).Max() + 1,
                $"Сочетание {m.Combinations.Count + 1}", m.LoadCases.Select(lc => (lc.Id, 1.0)).ToArray());
            m.Combinations.Add(c);
        });
    }

    private enum ShapeKind { Rectangle, Circle, Pipe, RectTube }

    private async void AddShapeSection(ShapeKind kind)
    {
        // Размеры сечения — всегда в мм (так их задают на чертеже), каждый в своём поле.
        var (title, note, fields) = kind switch
        {
            ShapeKind.Rectangle => ("Прямоугольное сечение", "h — высота в плоскости изгиба (по направлению нагрузки).",
                new[] { ("Ширина b, мм", "40"), ("Высота h, мм", "80") }),
            ShapeKind.Circle => ("Круглое сечение", "Сплошной круг (вал, ось).", new[] { ("Диаметр d, мм", "50") }),
            ShapeKind.Pipe => ("Труба круглая", "Толщина стенки — меньше половины диаметра.",
                new[] { ("Наружный диаметр D, мм", "57"), ("Толщина стенки t, мм", "3.5") }),
            _ => ("Труба прямоугольная", "h — высота в плоскости изгиба.",
                new[] { ("Ширина b, мм", "60"), ("Высота h, мм", "80"), ("Толщина стенки t, мм", "4") }),
        };
        var r = await Dialogs.Form(this, title, note, fields.Select(f => new Dialogs.FormField(f.Item1, f.Item2)).ToArray());
        if (r is null) return;
        var v = new double[r.Values.Length];
        bool ok = true;
        for (int i = 0; ok && i < v.Length; i++) ok = TryParse(r.Values[i], out v[i]) && v[i] > 0;
        if (ok && kind == ShapeKind.Pipe) ok = 2 * v[1] < v[0];
        if (ok && kind == ShapeKind.RectTube) ok = 2 * v[2] < Math.Min(v[0], v[1]);
        if (!ok) { ShowMessage("Неверные размеры сечения: нужны положительные числа, стенка тоньше половины размера.", error: true); return; }
        var section = kind switch
        {
            ShapeKind.Rectangle => Section.Rectangle(0, v[0] * mm, v[1] * mm),
            ShapeKind.Circle => Section.Circle(0, v[0] * mm),
            ShapeKind.Pipe => Section.Pipe(0, v[0] * mm, v[1] * mm),
            _ => Section.RectangularTube(0, v[0] * mm, v[1] * mm, v[2] * mm),
        };
        AddSectionAndOffer(section);
    }

    /// <summary>
    /// Добавить сечение и сразу предложить применить его: к выделенным стержням (если они есть)
    /// и как сечение для новых стержней.
    /// </summary>
    private void AddSectionAndOffer(Section section)
    {
        var bars = _doc.SelectedBars.ToList();
        int id = 0;
        _doc.Edit(m =>
        {
            id = m.AddSection(section).Id;
            foreach (var b in m.Bars.Where(b => bars.Contains(b.Id))) b.SectionId = id;
        });
        _settings.SectionId = id;
        ShowMessage(bars.Count > 0
            ? $"Сечение «{section.Name}» добавлено и назначено выделенным стержням ({bars.Count})."
            : $"Сечение «{section.Name}» добавлено; новые стержни будут с ним. Назначить существующим — выделите стержни и выберите сечение в «Свойствах».");
    }

    private async void AddCatalogSection()
    {
        var all = Catalog.Families.SelectMany(f => f.Profiles).ToList();
        var items = all.Select(p => $"{p.Name}   A = {Short(Ar.From(p.A))} {Ar.Label}, I = {Short(In.From(p.I))} {In.Label}, W = {Short(Wm.From(p.W))} {Wm.Label}").ToList();
        int k = await Dialogs.Choose(this, "Сортамент", "Профиль (изгиб в плоскости стенки):", items);
        if (k < 0) return;
        AddSectionAndOffer(all[k].Clone(0));
    }

    private async void AddCatalogMaterial()
    {
        var items = Catalog.Materials.Select(x =>
            $"{x.Name}   E = {Short(x.E / MPa)} МПа, σт = {Short(x.YieldStrength / MPa)} МПа, σв = {Short(x.UltimateStrength / MPa)} МПа").ToList();
        int k = await Dialogs.Choose(this, "Справочник материалов", "Типовые значения; уточняйте по сертификату на прокат:", items);
        if (k < 0) return;
        var bars = _doc.SelectedBars.ToList();
        _doc.Edit(m =>
        {
            int id = m.AddMaterial(Catalog.Materials[k].Clone()).Id;
            foreach (var b in m.Bars.Where(b => bars.Contains(b.Id))) b.MaterialId = id;
            _settings.MaterialId = id;
        });
        if (bars.Count > 0) ShowMessage($"Материал назначен выделенным стержням ({bars.Count}).");
    }

    /// <summary>
    /// Сечение для подбора: строка таблицы прочности или сечений, выделенный стержень;
    /// если ничего не выбрано — сечение самого нагруженного стержня.
    /// </summary>
    private int? ProfileTarget()
    {
        var m = _doc.Model;
        int? SectionOfBar(int barId) => _doc.Index.Bars.GetValueOrDefault(barId)?.SectionId;
        if (CurrentPanel == PanelKey.Strength && _strengthGrid.SelectedItem is StrengthRow sr) return SectionOfBar(sr.Bar);
        if (CurrentPanel == PanelKey.Sections && _sectionsGrid.SelectedItem is SectionRow row) return row.Id;
        if (_doc.Selected is Selection.BarSel bs) return SectionOfBar(bs.Id);
        var worst = _doc.Strength.Where(s => s.Status != StrengthStatus.NoData).MaxBy(s => s.Utilization);
        return worst?.SectionId ?? m.Bars.FirstOrDefault()?.SectionId;
    }

    /// <summary>Подбор наименьшего по массе профиля для сечения (все стержни с этим сечением).</summary>
    private async void SelectProfileForSection()
    {
        if (_doc.IsCalculating) { ShowMessage("Идёт расчёт — повторите подбор после его завершения.", error: true); return; }
        if (_doc.Result is null) { ShowMessage("Подбор невозможен: расчёт не выполнен. " + _doc.Error, error: true); return; }
        var used = _doc.Model.Sections.Where(s => _doc.Model.Bars.Any(b => b.SectionId == s.Id)).ToList();
        int target = ProfileTarget() ?? used[0].Id;
        int pick = await Dialogs.Choose(this, "Подбор профиля", "Какое сечение подобрать (меняется у всех стержней с этим сечением):",
            used.Select(s => $"{s.Id}: {s.Name}  — стержней: {_doc.Model.Bars.Count(b => b.SectionId == s.Id)}").ToList(),
            Math.Max(0, used.FindIndex(s => s.Id == target)));
        if (pick < 0) return;
        var section = used[pick];
        var families = Catalog.Families.ToList();
        int k = await Dialogs.Choose(this, "Подбор профиля", $"Подобрать «{section.Name}» из семейства:", families.Select(f => f.Name).ToList(),
            Math.Max(0, families.IndexOf(Catalog.FamilyOf(section) ?? families[0])));
        if (k < 0) return;
        var chosen = StrengthCheck.SelectProfile(_doc.Model, section.Id, families[k].Profiles);
        if (chosen is null)
        {
            ShowMessage($"В семействе «{families[k].Name}» нет профиля, удовлетворяющего условию прочности.", error: true);
            return;
        }
        _doc.Edit(m => m.Sections.First(x => x.Id == section.Id).CopyPropertiesFrom(chosen));
        ShowMessage($"Подобрано: {chosen.Name} (для всех стержней с этим сечением).");
    }

    private void ApplySafety()
    {
        if (TryParse(_safetyBox.Text, out double n) && n > 0) _doc.Edit(m => m.Design.SafetyFactor = n);
        else _safetyBox.Text = _doc.Model.Design.SafetyFactor.ToString("0.###", Culture);
    }

    // ================= Обновление таблиц =================

    private void RefreshResults()
    {
        var r = _doc.ActiveResult;
        if (r is null)
        {
            _reactions.Clear(); _displacements.Clear(); _forces.Clear();
            return;
        }
        // Одно число знаков на колонку одной величины: значения в колонке выровнены по точности.
        var sums = _doc.SummaryFor(r);
        static double Max(IEnumerable<double> v) => v.Select(Math.Abs).DefaultIfEmpty(0).Max();
        int dF = Decimals(F.From(Max(sums.SelectMany(b => new[] { b.Start.N, b.End.N, b.Start.Q, b.End.Q })
            .Concat(r.Reactions.SelectMany(x => new[] { x.Rx, x.Ry })))));
        int dM = Decimals(Mo.From(Max(sums.SelectMany(b => new[] { b.Start.M, b.End.M, b.M.Max, b.M.Min }).Concat(r.Reactions.Select(x => x.Mz)))));
        int dU = Decimals(Max(r.Displacements.Values.SelectMany(d => new[] { d.Ux, d.Uy }).Concat(sums.Select(b => b.MaxDeflection))) / mm);
        int dR = Decimals(Max(r.Displacements.Values.Select(d => d.Rz)) * 1e3);
        string Fo(double v) => Fixed(F.From(v), dF);
        string Mm(double v) => Fixed(Mo.From(v), dM);
        static string X(double v) => Current.FormatLength(v);

        GridFactory.Replace(_reactions, r.Reactions.Select(x => new ReactionRow(x.NodeId, Fo(x.Rx), Fo(x.Ry), Mm(x.Mz))));
        GridFactory.Replace(_displacements, r.Displacements.Values.Select(d =>
            new DisplacementRow(d.NodeId, Fixed(d.Ux / mm, dU), Fixed(d.Uy / mm, dU), Fixed(d.Rz * 1e3, dR))));
        // Сводки (экстремумы M и прогиба) считаются один раз — для больших моделей заранее, в фоне.
        GridFactory.Replace(_forces, sums.Select(b =>
        {
            var s = b.Start; var e = b.End; var mx = b.M;
            return new ForceRow(b.BarId, X(b.Length), Fo(s.N), Fo(e.N), Fo(s.Q), Fo(e.Q), Mm(s.M), Mm(e.M),
                Mm(mx.Max), X(mx.XMax), Mm(mx.Min), X(mx.XMin), Fixed(b.MaxDeflection / mm, dU));
        }));
    }

    private Control StabilityPanel()
    {
        var grid = GridFactory.Grid(_buckling).Text("Ст.", nameof(BucklingRow.Bar), true, 48)
            .ColoredText("Статус", nameof(BucklingRow.Status), nameof(BucklingRow.StatusBrush), 120)
            .Text("μ", nameof(BucklingRow.Mu), width: 50)
            .Text("μ по раме", nameof(BucklingRow.MuFrame), true, 76)
            .Text("L, {L}", nameof(BucklingRow.Length), true, 56)
            .Text("N сжатия, {F}", nameof(BucklingRow.N), true, 96)
            .Text("λ", nameof(BucklingRow.Lambda), true, 60)
            .Text("Область", nameof(BucklingRow.Range), true, 90)
            .Text("σкр, МПа", nameof(BucklingRow.SigmaCr), true, 80)
            .Text("Nкр, {F}", nameof(BucklingRow.Ncr), true, 80)
            .Text("nу", nameof(BucklingRow.Safety), true, 60)
            .Text("Загружение", nameof(BucklingRow.Case), true, 150);
        _stabilitySummary = new TextBlock { Margin = new Thickness(2, 4), TextWrapping = TextWrapping.Wrap };
        _stabilityFactorBox = new TextBox { Width = 60 };
        _stabilityFactorBox.LostFocus += (_, _) => ApplyStabilityFactor();
        _stabilityFactorBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { ApplyStabilityFactor(); e.Handled = true; } };
        var header = new StackPanel
        {
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children =
                    {
                        new TextBlock { Text = "Требуемый запас [nу] =", Classes = { "label" }, Margin = new Thickness(2, 0, 4, 0) },
                        _stabilityFactorBox,
                        new TextBlock
                        {
                            Text = "λ = μL/i по Imin; σкр: Эйлер при λ ≥ λпред = π√(E/σпц), линейно до σт при меньших λ; nу = σкр·A/|N|. μ можно править в таблице.",
                            Classes = { "label" }, Foreground = Palette.TextDim,
                        },
                    },
                },
                _stabilitySummary,
            },
        };
        DockPanel.SetDock(header, Dock.Top);
        return new DockPanel { Children = { header, grid } };
    }

    private void ApplyStabilityFactor()
    {
        if (TryParse(_stabilityFactorBox.Text, out double n) && n > 0) _doc.Edit(m => m.Design.StabilitySafetyFactor = n);
        else _stabilityFactorBox.Text = _doc.Model.Design.StabilitySafetyFactor.ToString("0.###", Culture);
    }

    private void RefreshStability()
    {
        var m = _doc.Model;
        if (!_stabilityFactorBox.IsFocused) _stabilityFactorBox.Text = m.Design.StabilitySafetyFactor.ToString("0.###", Culture);
        GridFactory.Sync(_buckling, m.Bars.Select(b => new BucklingRow(_doc, b.Id)).ToList());

        double required = m.Design.StabilitySafetyFactor;
        string frame;
        if (_doc.IsCalculating || _doc.IsStabilityCalculating) frame = "Рама: идёт расчёт устойчивости…";
        else if (_doc.StabilityError is { } err) frame = err;
        else if (_doc.Stability.Count == 0) frame = "Рама: нет результата (расчёт не выполнен).";
        else frame = "Рама, λкр: " + string.Join("; ", _doc.Stability.Select(s =>
            $"{s.Name} — {(s.CriticalFactor is { } l ? l.ToString("F2", Culture) + (l < required ? " (< [nу])" : "") : "нет сжатия")}"));
        int bad = _doc.Buckling.Count(b => b.Status == BucklingStatus.Insufficient);
        int compressed = _doc.Buckling.Count(b => b.Status != BucklingStatus.NotCompressed);
        bool frameBad = _doc.Stability.Any(s => s.CriticalFactor < required);
        _stabilitySummary.Text = frame + ".  Стержни: " +
            (compressed == 0 ? "сжатых нет." : bad == 0 ? $"сжатых {compressed}, устойчивость обеспечена." : $"не проходят {bad} из {compressed}.");
        _stabilitySummary.Foreground = bad > 0 || frameBad ? Palette.Error : Palette.Ok;
    }

    private void RefreshStrength()
    {
        var m = _doc.Model;
        if (!_safetyBox.IsFocused) _safetyBox.Text = m.Design.SafetyFactor.ToString("0.###", Culture);
        var list = _doc.Strength;
        if (list.Count == 0)
        {
            _strength.Clear();
            _strengthSummary.Text = "Проверка не выполнена: " + (_doc.Error ?? "нет результатов расчёта.");
            return;
        }
        GridFactory.Replace(_strength, list.Select(b =>
        {
            var sec = m.Sections.First(s => s.Id == b.SectionId);
            var mat = m.Materials.First(x => x.Id == b.MaterialId);
            string status = b.Status switch
            {
                StrengthStatus.Ok => "OK",
                StrengthStatus.Exceeded => "ПРЕВЫШЕНИЕ",
                _ => sec.W <= 0 ? "нет W сечения" : "нет σт",
            };
            bool data = b.Status != StrengthStatus.NoData;
            return new StrengthRow(b.BarId, sec.Name, mat.Name,
                (b.SigmaMax / MPa).ToString("F1", Culture),
                data ? (b.Allowable / MPa).ToString("F1", Culture) : "—",
                data ? b.Utilization.ToString("F2", Culture) : "—",
                data ? (b.SigmaMax > 0 ? b.ActualSafety(mat.YieldStrength).ToString("F2", Culture) : "∞") : "—",
                Current.FormatLength(b.X), b.CaseName, status, b.Status);
        }));
        var checkedBars = list.Where(b => b.Status != StrengthStatus.NoData).ToList();
        int bad = list.Count(b => b.Status == StrengthStatus.Exceeded), noData = list.Count(b => b.Status == StrengthStatus.NoData);
        string worst = checkedBars.Count == 0 ? "" :
            checkedBars.MaxBy(b => b.Utilization) is { } w ? $"Наибольший K = {w.Utilization:F2} (стержень {w.BarId}, «{w.CaseName}»). " : "";
        _strengthSummary.Text = worst + (bad == 0 ? "Прочность всех проверенных стержней обеспечена." : $"Не проходят: {bad} стерж.") +
                                (noData > 0 ? $" Без проверки (нет W или σт): {noData}." : "");
        _strengthSummary.Foreground = bad > 0 ? Palette.Error : Palette.Ok;
    }

    private void SyncSelectionToTables()
    {
        if (_updating) return;
        _updating = true;
        try
        {
            // Таблица меняется только внутри текущего шага: щелчок по схеме не перебрасывает в другой раздел.
            void Open(string key) { if (_tableTabs.TryGetValue(key, out var tab)) TableTabs.SelectedItem = tab; }
            switch (_doc.Selected)
            {
                case Selection.NodeSel n when _tableTabs.ContainsKey(PanelKey.Nodes):
                    Open(PanelKey.Nodes);
                    SelectRow(_nodesGrid, _nodes.FirstOrDefault(r => r.Id == n.Id));
                    break;
                case Selection.NodeSel n when _tableTabs.ContainsKey(PanelKey.Supports):
                    SelectRow(_supportsGrid, _supports.FirstOrDefault(r => r.Node == n.Id));
                    break;
                case Selection.BarSel b when _tableTabs.ContainsKey(PanelKey.Bars):
                    Open(PanelKey.Bars);
                    SelectRow(_barsGrid, _bars.FirstOrDefault(r => r.Id == b.Id));
                    break;
                case Selection.LoadSel l when _tableTabs.ContainsKey(PanelKey.Loads):
                    Open(PanelKey.Loads);
                    SelectRow(_nodalGrid, _nodalLoads.FirstOrDefault(r => r.Index == l.Index));
                    SelectRow(_pointGrid, _pointLoads.FirstOrDefault(r => r.Index == l.Index));
                    SelectRow(_distGrid, _distLoads.FirstOrDefault(r => r.Index == l.Index));
                    SelectRow(_tempGrid, _tempLoads.FirstOrDefault(r => r.Index == l.Index));
                    SelectRow(_settleGrid, _settlements.FirstOrDefault(r => r.Index == l.Index));
                    break;
            }
        }
        finally { _updating = false; }
    }

    private static void SelectRow(DataGrid grid, object? row)
    {
        grid.SelectedItem = row;
        if (row is not null) grid.ScrollIntoView(row, null);
    }
}
