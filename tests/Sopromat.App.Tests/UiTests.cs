using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Sopromat.App;
using Sopromat.App.Editor;
using Sopromat.Core.Results;
using Sopromat.Project;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(Sopromat.App.Tests.TestApp))]

namespace Sopromat.App.Tests;

public class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public class UiTests
{
    private static MainWindow Open()
    {
        var w = new MainWindow { Width = 1400, Height = 860 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        return w;
    }

    /// <summary>Скриншот в каталог из переменной SOPROMAT_SCREENSHOTS (если задана).</summary>
    private static void Shot(MainWindow w, string name)
    {
        Dispatcher.UIThread.RunJobs();
        var frame = w.CaptureRenderedFrame();
        var dir = Environment.GetEnvironmentVariable("SOPROMAT_SCREENSHOTS");
        if (frame is not null && !string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
            frame.Save(Path.Combine(dir, name + ".png"));
        }
    }

    private static void Click(MainWindow w, double x, double y, MouseButton button = MouseButton.Left)
    {
        var p = w.SchemeControl.TranslatePoint(w.SchemeControl.WorldToView(x, y), w)!.Value;
        w.MouseMove(p);
        w.MouseDown(p, button);
        w.MouseUp(p, button);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void DrawBeamWithMouse_AndGetResults()
    {
        // Новый проект — машиностроительные единицы (мм, Н): вал 200 мм, сетка 10 мм.
        var w = Open();
        Assert.Equal(Sopromat.Core.Model.UnitPreset.Mechanical, w.Document.Model.Units);
        w.SelectTool(Tool.Bar);
        Click(w, 0, 0);
        Click(w, 0.2, 0);
        Click(w, 0.2, 0, MouseButton.Right);

        w.SelectTool(Tool.Support);
        w.Settings.SupportKind = SupportKind.Pinned;
        Click(w, 0, 0);
        w.Settings.SupportKind = SupportKind.Roller;
        Click(w, 0.2, 0);

        w.SelectTool(Tool.DistributedLoad);
        w.Settings.Q1 = w.Settings.Q2 = -10_000;   // 10 Н/мм
        Click(w, 0.1, 0);

        var doc = w.Document;
        Assert.Equal(2, doc.Model.Nodes.Count);
        Assert.Single(doc.Model.Bars);
        Assert.Null(doc.Error);
        var bar = doc.ActiveResult!.Bars.Values.Single();
        Assert.Equal(10_000 * 0.2 * 0.2 / 8, bar.Extremes(Quantity.M).Max, 6);   // qL²/8 = 50 Н·м

        // Узел в середине пролёта делит стержень; нагрузка переносится, результат тот же.
        w.SelectTool(Tool.Node);
        Click(w, 0.1, 0);
        Assert.Equal(2, doc.Model.Bars.Count);
        Assert.Equal(50, doc.ActiveResult!.Bars.Values.Max(b => b.Extremes(Quantity.M).Max), 6);

        doc.Undo();
        Assert.Single(doc.Model.Bars);
        Shot(w, "01-beam-drawn");
    }

    [AvaloniaFact]
    public void UnitSystem_SwitchesLabelsAndIsUndoable()
    {
        var w = Open();
        var doc = w.Document;
        doc.LoadModel(Examples.Shaft());
        Assert.Equal("Н", Sopromat.App.Editor.Units.F.Label);
        Assert.Equal("X, мм", (string)w.NodesGrid.Columns[1].Header!);
        Assert.Equal("60", new Sopromat.App.Tables.NodeRow(doc, 2).X);          // 0.06 м → 60 мм
        Assert.Equal("4000", Sopromat.App.Editor.Units.Short(4000));             // нули целой части не отрезаются
        Assert.Equal("120", Sopromat.App.Editor.Units.Short(120));
        Assert.Equal("2.5", Sopromat.App.Editor.Units.Short(2.5));
        // Вал 380 мм вписывается в окно по ширине, а не теряется в «метровом» масштабе.
        var left = w.SchemeControl.WorldToView(0, 0); var right = w.SchemeControl.WorldToView(0.38, 0);
        Assert.True(right.X - left.X > 0.6 * w.SchemeControl.Bounds.Width, $"Ширина вала на экране: {right.X - left.X:F0} px");
        Shot(w, "shaft-mm");

        doc.Edit(m => m.Units = Sopromat.Core.Model.UnitPreset.Structural);
        Assert.Equal("кН", Sopromat.App.Editor.Units.F.Label);
        Assert.Equal("X, м", (string)w.NodesGrid.Columns[1].Header!);
        Assert.Equal("0.06", new Sopromat.App.Tables.NodeRow(doc, 2).X);

        doc.Undo();
        Assert.Equal(Sopromat.Core.Model.UnitPreset.Mechanical, doc.Model.Units);
        Assert.Equal("X, мм", (string)w.NodesGrid.Columns[1].Header!);

        // Ввод в таблице — в единицах проекта.
        new Sopromat.App.Tables.NodeRow(doc, 5).X = "400";
        Assert.Equal(0.4, doc.Model.Nodes.Single(n => n.Id == 5).X, 12);
    }

    [AvaloniaFact]
    public void Ribbon_AllTabsHaveCommandsAndTogglesFollowState()
    {
        var w = Open();
        w.Document.LoadModel(Examples.PortalFrame());
        var tabs = w.Ribbon.Items.OfType<Avalonia.Controls.TabItem>().ToList();
        Assert.Equal(new[] { "Файл", "Геометрия", "Сечения", "Опоры", "Нагрузки", "Результаты", "Проверка", "Вид", "Справка" },
            tabs.Select(t => (string)t.Header!));
        for (int i = 0; i < tabs.Count; i++)
        {
            w.Ribbon.SelectedIndex = i;
            Dispatcher.UIThread.RunJobs();
            Assert.NotEmpty(((Avalonia.Controls.StackPanel)tabs[i].Content!).Children);
            if (tabs[i].Tag is WorkStep step) Assert.Equal(step, w.CurrentStep);   // вкладка-шаг задаёт таблицы и вид
            Shot(w, $"ribbon-{i}-{tabs[i].Header}");
        }

        // Переключатели ленты отражают состояние, изменённое не из ленты (клавишей, деревом и т. п.)
        w.SelectTool(Tool.DistributedLoad);
        Assert.Equal(WorkStep.Loads, w.CurrentStep);                     // инструмент нагрузки открывает шаг «Нагрузки»
        Assert.Same(tabs[4], w.Ribbon.SelectedItem);
        var loadsTab = (Avalonia.Controls.StackPanel)tabs[4].Content!;
        var toggles = loadsTab.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().ToList();
        Assert.Single(toggles, t => t.IsChecked == true);
    }

    private static void Drag(MainWindow w, (double x, double y) from, (double x, double y) to, RawInputModifiers mods = RawInputModifiers.None)
    {
        var a = w.SchemeControl.TranslatePoint(w.SchemeControl.WorldToView(from.x, from.y), w)!.Value;
        var b = w.SchemeControl.TranslatePoint(w.SchemeControl.WorldToView(to.x, to.y), w)!.Value;
        w.MouseMove(a, mods);
        w.MouseDown(a, MouseButton.Left, mods);
        w.MouseMove(new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2), mods);
        w.MouseMove(b, mods);
        w.MouseUp(b, MouseButton.Left, mods);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void BoxSelection_WindowCrossingShiftAndGroupDelete()
    {
        var w = Open();
        var doc = w.Document;
        doc.LoadModel(Examples.PortalFrame());          // узлы (0,0) (0,5) (12,5) (12,0); стержни 1–3
        Dispatcher.UIThread.RunJobs();
        w.SelectTool(Tool.Select);

        Drag(w, (-1, 6), (13, -1));                       // слева направо вокруг всего — окно
        Assert.Equal(4, doc.SelectedNodes.Count);
        Assert.Equal(3, doc.SelectedBars.Count);
        Assert.Contains("Выделено", ((Avalonia.Controls.StackPanel)w.PropertiesPanel.Content!).Children.OfType<Avalonia.Controls.TextBlock>().First().Text);
        Shot(w, "group-selected");

        Drag(w, (7, 5.5), (5, 4.5));                      // справа налево поперёк ригеля — пересечение
        Assert.Empty(doc.SelectedNodes);
        Assert.Equal(new[] { 2 }, doc.SelectedBars.ToArray());
        Assert.NotNull(w.PropertiesPanel.Content);         // свойства одного стержня

        Click(w, 0, 2.5);                                 // обычный щелчок по стойке — заменяет выделение
        Assert.Equal(new[] { 1 }, doc.SelectedBars.ToArray());
        var p = w.SchemeControl.TranslatePoint(w.SchemeControl.WorldToView(12, 2.5), w)!.Value;
        w.MouseMove(p, RawInputModifiers.Shift);
        w.MouseDown(p, MouseButton.Left, RawInputModifiers.Shift);
        w.MouseUp(p, MouseButton.Left, RawInputModifiers.Shift);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new[] { 1, 3 }, doc.SelectedBars.OrderBy(x => x).ToArray());

        doc.DeleteSelected();
        Assert.Single(doc.Model.Bars);
        doc.Undo();
        Assert.Equal(3, doc.Model.Bars.Count);
    }

    [AvaloniaFact]
    public void PdfReport_IsGenerated()
    {
        var w = Open();
        var doc = w.Document;
        doc.LoadModel(Examples.PortalFrame());
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (doc.IsStabilityCalculating && sw.ElapsedMilliseconds < 20000) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(5); }

        var dir = Environment.GetEnvironmentVariable("SOPROMAT_SCREENSHOTS");
        var path = Path.Combine(string.IsNullOrEmpty(dir) ? Path.GetTempPath() : dir, "report.pdf");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var stream = File.Create(path))
            Sopromat.App.Report.PdfReport.Write(stream, doc, "Пример: рама");

        var bytes = File.ReadAllBytes(path);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.True(bytes.Length > 50_000, $"Отчёт слишком мал: {bytes.Length} байт");
        int pages = System.Text.RegularExpressions.Regex.Matches(System.Text.Encoding.Latin1.GetString(bytes), @"/Type\s*/Page\b").Count;
        Assert.True(pages >= 4, $"Страниц: {pages}");
        Assert.Null(doc.Error);   // формирование отчёта не меняет документ
    }

    [AvaloniaFact]
    public void Envelope_RendersForAllCases()
    {
        var w = Open();
        w.Document.LoadModel(Examples.PortalFrame());
        w.SchemeControl.ShowEnvelope = true;
        w.SelectView(ResultView.M);
        Shot(w, "envelope-M");
        w.SelectView(ResultView.N);
        Shot(w, "envelope-N");
        w.SchemeControl.ShowEnvelope = false;
    }

    [AvaloniaFact]
    public void Stability_ComputedInBackground_AndShown()
    {
        var w = Open();
        var doc = w.Document;
        doc.LoadModel(Examples.PortalFrame());
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (doc.IsStabilityCalculating && sw.ElapsedMilliseconds < 20000) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(5); }
        Assert.False(doc.IsStabilityCalculating);
        Assert.Null(doc.StabilityError);
        Assert.Equal(3, doc.Stability.Count);                       // 2 загружения + сочетание
        Assert.NotNull(doc.ActiveStability!.CriticalFactor);         // «Снег» сжимает стойки
        Assert.Equal(3, doc.Buckling.Count);
        Assert.All(doc.Buckling.Where(b => b.Status != Sopromat.Core.Design.BucklingStatus.NotCompressed),
            b => Assert.NotNull(b.MuFromFrame));
        w.SelectView(ResultView.Buckling);
        w.ShowPanel(MainWindow.PanelKey.Stability);
        Shot(w, "stability");

        // μ правится в таблице устойчивости и меняет гибкость
        double before = doc.BucklingOf(1)!.Slenderness;
        new Sopromat.App.Tables.BucklingRow(doc, 1).Mu = "2";
        Assert.Equal(2 * before, doc.BucklingOf(1)!.Slenderness, 6);
    }

    [AvaloniaFact]
    public void Workflow_StepsOpenTheirTablesAndLoadCases()
    {
        var w = Open();
        Assert.Equal(WorkStep.Geometry, w.CurrentStep);
        Shot(w, "step-empty");
        w.Document.LoadModel(Examples.PortalFrame());
        Dispatcher.UIThread.RunJobs();
        var tree = w.ModelTree;
        var loads = tree.Items.OfType<Avalonia.Controls.TreeViewItem>().Single(i => (string)i.Tag! == "step:Loads");
        var wind = loads.Items.OfType<Avalonia.Controls.TreeViewItem>().Single(i => (string)i.Tag! == "case:2");
        Assert.Contains("Ветер", (string)wind.Header!);

        tree.SelectedItem = wind;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, w.Document.ActiveKey);
        Assert.Equal(WorkStep.Loads, w.CurrentStep);
        Assert.Equal(MainWindow.PanelKey.Loads, w.CurrentPanel);
        Assert.Equal(new[] { "loads", "cases", "combos" }, w.TableTabs.Items.OfType<Avalonia.Controls.TabItem>().Select(t => (string)t.Tag!));

        // Щелчок по узлу на схеме не перескакивает на другой шаг
        w.Document.Select(new Selection.NodeSel(2));
        Assert.Equal(WorkStep.Loads, w.CurrentStep);

        // Шаг «Геометрия»: узлы и стержни, выделенный узел подсвечен в таблице
        var geometry = tree.Items.OfType<Avalonia.Controls.TreeViewItem>().Single(i => (string)i.Tag! == "step:Geometry");
        tree.SelectedItem = geometry;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(MainWindow.PanelKey.Nodes, w.CurrentPanel);
        Assert.Equal(ResultView.None, w.SchemeControl.View);
        Shot(w, "step-geometry");

        w.ShowPanel(MainWindow.PanelKey.Sections);
        Assert.Equal(WorkStep.Sections, w.CurrentStep);
        Assert.Equal(ResultView.Sections, w.SchemeControl.View);
        Shot(w, "step-sections");

        w.ShowPanel(MainWindow.PanelKey.Strength);
        Assert.Equal(WorkStep.Check, w.CurrentStep);
        Shot(w, "step-check");
    }

    [AvaloniaFact]
    public void InvalidTableInput_IsRejectedAndDoesNotCrash()
    {
        var w = Open();
        var doc = w.Document;
        doc.LoadModel(Examples.ContinuousBeam());
        var row = new Sopromat.App.Tables.BarRow(doc, 1);
        row.Start = "999";                       // несуществующий узел
        row.Start = doc.Model.Bars[0].EndNodeId.ToString(); // тот же узел, что и конец
        Assert.Equal(1, doc.Model.Bars[0].StartNodeId);
        Assert.False(doc.CanUndo);

        // Узлы стержня совмещены через таблицу: расчёт сообщает об ошибке, отрисовка не падает.
        new Sopromat.App.Tables.NodeRow(doc, 2).X = "0";
        Assert.NotNull(doc.Error);
        Shot(w, "zero-length-bar");

        // Ошибка внутри изменения откатывает модель целиком.
        string before = ProjectFile.Serialize(doc.Model);
        doc.Edit(m => { m.Nodes.Clear(); throw new InvalidOperationException("тест"); });
        Assert.Equal(before, ProjectFile.Serialize(doc.Model));
    }

    [AvaloniaFact]
    public void Examples_RenderAllViews()
    {
        var w = Open();
        foreach (var (name, create) in Examples.All)
        {
            w.Document.LoadModel(create());
            w.SchemeControl.FitAll();
            Assert.Null(w.Document.Error);
            foreach (var view in new[] { ResultView.M, ResultView.Q, ResultView.N, ResultView.Deformed, ResultView.Stress })
            {
                w.SelectView(view);
                Shot(w, $"{name}-{view}");
            }
        }
        // Сочетание в примере рамы
        w.Document.LoadModel(Examples.PortalFrame());
        w.Document.SetActive(-1);
        w.SelectView(ResultView.M);
        Assert.True(w.Document.ActiveResult!.IsCombination);
        w.ShowPanel(MainWindow.PanelKey.Forces);
        Shot(w, "frame-combination-M-results");
        w.Document.SetActive(1);
        w.ShowPanel(MainWindow.PanelKey.Loads);
        Shot(w, "frame-loads-table");
        w.ShowPanel(MainWindow.PanelKey.Strength);
        w.SelectView(ResultView.Stress);
        Assert.Equal(3, w.Document.Strength.Count);
        Shot(w, "frame-strength");
        w.ShowPanel(MainWindow.PanelKey.Sections);
        Shot(w, "frame-sections");
    }
}
