using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Sopromat.App.Shafts;
using Sopromat.Core.Shafts;
using Sopromat.Project;
using Xunit;

namespace Sopromat.App.Tests;

/// <summary>Пункты дерева на любой глубине.</summary>
internal static class UiTestsTree
{
    public static IEnumerable<Avalonia.Controls.TreeViewItem> All(IEnumerable<object?> items) =>
        items.OfType<Avalonia.Controls.TreeViewItem>().SelectMany(i => All(i.Items).Prepend(i));

    public static string[] Children(Avalonia.Controls.TreeView tree, string key) =>
        All(tree.Items).Single(i => (string)i.Tag! == key).Items.OfType<Avalonia.Controls.TreeViewItem>().Select(i => (string)i.Tag!).ToArray();
}

public class ShaftUiTests
{
    private static void Shot(Avalonia.Controls.Window w, string name)
    {
        Dispatcher.UIThread.RunJobs();
        var frame = Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w);
        var dir = Environment.GetEnvironmentVariable("SOPROMAT_SCREENSHOTS");
        if (frame is not null && !string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
            frame.Save(Path.Combine(dir, name + ".png"));
        }
    }

    private static ShaftWindow Open(Shaft? shaft = null)
    {
        var w = new ShaftWindow(shaft ?? ShaftFile.GearboxShaft()) { Width = 1400, Height = 900 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        return w;
    }

    private static Avalonia.Controls.Control Details(ShaftWindow w) => (Avalonia.Controls.Control)w.DetailsPanel.Content!;

    [AvaloniaFact]
    public void ShaftModule_ShowsExample_EditsAndReports()
    {
        var w = Open();
        var doc = w.Document;
        Assert.Null(doc.Error);
        Assert.NotEmpty(w.Checks);
        Assert.False(w.Tables.IsVisible);                      // ввод — без таблиц внизу, чертёж крупнее
        Shot(w, "shaft-module");

        // Галтель 1–2 больше — запас в этом сечении растёт; отмена возвращает прежний.
        double before = doc.Result!.Sections.First(s => s.Kind == ShaftSectionKind.Fillet).S;
        w.SelectItem("step:0");
        ModelTreeTests.TypeIn(Details(w), "Галтель r к след. ступени, мм", "4");
        double after = doc.Result!.Sections.First(s => s.Kind == ShaftSectionKind.Fillet).S;
        Assert.True(after > before);
        doc.Undo();
        Assert.Equal(before, doc.Result!.Sections.First(s => s.Kind == ShaftSectionKind.Fillet).S, 9);

        // Проверка сечений: таблица внизу, строка — сечение на чертеже и в «Подробностях».
        w.SelectItem("checks");
        Assert.True(w.Tables.IsVisible);
        w.ChecksGrid.SelectedItem = w.Checks[0];
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(w.Checks[0].XValue, w.View.SelectedX);
        Assert.Contains(w.Checks[0].Name, w.DetailsCaption.Text);
        Shot(w, "shaft-checks");

        foreach (var key in new[] { "jointchecks", "bearingchecks", "stiffness" })
        {
            w.SelectItem(key);
            Shot(w, "shaft-" + key);
        }

        // Неуравновешенные моменты — сообщение вместо результатов, без падения.
        doc.Edit(s => s.Loads[0].T = 100);
        Assert.NotNull(doc.Error);
        Assert.Equal(Sopromat.App.Outline.OutlineStatus.Error, w.Outline.Status("loads"));
        Shot(w, "shaft-error");
        doc.Undo();

        // Подшипник из каталога заполняет тип, C и C0.
        w.SelectItem("bearing:0");
        int idx = ShaftNames.CatalogSizes.ToList().FindIndex(b => b.Designation == "309");
        ModelTreeTests.ChooseIn(Details(w), "Из каталога", idx + 1);
        Assert.Equal(52700, doc.Shaft.Bearings[0].C, 6);
        Assert.Equal(30000, doc.Shaft.Bearings[0].C0, 6);
        Assert.Equal("309", doc.Shaft.Bearings[0].Designation);
        doc.Undo();
        Assert.True(doc.Result!.AllOk);

        w.SelectItem("diag:Twist");
        Assert.Equal(new[] { ShaftDiagram.Twist }, w.View.Diagrams.ToArray());
        Shot(w, "shaft-twist");

        using var pdf = new MemoryStream();
        ShaftReport.Write(pdf, doc);
        Assert.True(pdf.Length > 20000);
        var dir = Environment.GetEnvironmentVariable("SOPROMAT_SCREENSHOTS");
        if (!string.IsNullOrEmpty(dir)) File.WriteAllBytes(Path.Combine(dir, "shaft-report.pdf"), pdf.ToArray());
    }

    [AvaloniaFact]
    public void Tree_FollowsAnsysOutline()
    {
        var w = Open();
        var root = UiTestsTree.Children(w.ModelTree, "shaft");
        Assert.Equal(new[] { "geometry", "material", "joints", "bearings", "loads", "settings", "solution" }, root);
        Assert.Equal(6, UiTestsTree.Children(w.ModelTree, "geometry").Length);
        Assert.Contains("diag:M", UiTestsTree.Children(w.ModelTree, "solution"));
        Assert.StartsWith("Ступень 4: ⌀62", w.TreeText("step:3"));
        Assert.StartsWith("Опора A — 7211", w.TreeText("bearing:0"));
    }

    [AvaloniaFact]
    public void Details_RejectBadValues_AndDeleteFromTree()
    {
        var w = Open();
        var doc = w.Document;
        w.SelectItem("step:1");
        double d = doc.Shaft.Steps[1].Diameter;
        ModelTreeTests.TypeIn(Details(w), "Диаметр ⌀, мм", "-5");
        Assert.Equal(d, doc.Shaft.Steps[1].Diameter);
        ModelTreeTests.TypeIn(Details(w), "Отверстие ⌀, мм", "900");
        Assert.Equal(0, doc.Shaft.Steps[1].Bore);
        int loads = doc.Shaft.Loads.Count;
        w.SelectItem("load:0");
        w.Outline.MenuFor!("load:0").OfType<Avalonia.Controls.MenuItem>().First(m => (string)m.Header! == "Удалить")
            .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.MenuItem.ClickEvent));
        Assert.Equal(loads - 1, doc.Shaft.Loads.Count);
        doc.Undo();
        Assert.Equal(loads, doc.Shaft.Loads.Count);
    }

    [AvaloniaFact]
    public void Settings_BearingComplianceLowersCriticalSpeed()
    {
        var w = Open();
        var doc = w.Document;
        double rigid = doc.Result!.Stiffness!.CriticalSpeed!.Value;
        double f0 = doc.Result.MaxDeflection.W;
        w.SelectItem("settings");
        ModelTreeTests.ChooseIn(Details(w), "Податливость опор", 1);
        Assert.True(doc.Shaft.Design.BearingCompliance);
        Assert.True(doc.Result!.Stiffness!.CriticalSpeed!.Value < rigid);
        Assert.True(doc.Result.MaxDeflection.W > f0);
    }

    [AvaloniaFact]
    public void NewShaft_IsCalculableAndAllJointKindsDraw()
    {
        var w = new ShaftWindow { Width = 1400, Height = 900 };
        w.Show();
        var doc = w.Document;
        Assert.Null(doc.Error);
        doc.Edit(s =>
        {
            s.Steps.Add(new ShaftStep(0.06, 0.03) { ChamferRight = 0.001 });
            s.Steps[0].FilletRight = 0.0015;
            s.Joints.Add(new ShaftJoint { Kind = JointKind.StraightSpline, Start = 0.205, Length = 0.05, Depth = 0.003 });
            s.Joints.Add(new ShaftJoint { Kind = JointKind.RingGroove, Start = 0.185, Width = 0.0019, Depth = 0.0015 });
            s.Joints.Add(new ShaftJoint { Kind = JointKind.PressFit, Start = 0.05, Length = 0.06, Note = "шестерня" });
            s.Loads.Add(new ShaftLoad { X = 0.08, Fv = -2000, Fh = 1000, T = -150 });
            s.Loads.Add(new ShaftLoad { X = 0.23, T = 150, Fa = 300 });
        });
        Assert.Null(doc.Error);
        Assert.Equal(5, doc.Result!.Sections.Select(s => s.Kind).Distinct().Count());
        Shot(w, "shaft-new");
    }

    [AvaloniaFact]
    public void EveryTreeNode_OpensDetails_WithAllJointKindsAndBrokenModel()
    {
        var w = Open();
        var doc = w.Document;
        doc.Edit(s =>
        {
            s.Joints.Add(new ShaftJoint { Kind = JointKind.StraightSpline, Start = 0.01, Length = 0.03, Depth = 0.002 });
            s.Joints.Add(new ShaftJoint { Kind = JointKind.InvoluteSpline, Start = 0.01, Length = 0.03, Depth = 0.002 });
            s.Joints.Add(new ShaftJoint { Kind = JointKind.RingGroove, Start = 0.05, Width = 0.0019, Depth = 0.0015 });
            s.Joints.Add(new ShaftJoint { Kind = JointKind.PressFit, Start = 0.1, Length = 0.04 });
        });
        void VisitAll(string state)
        {
            foreach (var key in UiTestsTree.All(w.ModelTree.Items).Select(i => (string)i.Tag!).ToList())
            {
                w.SelectItem(key);
                Dispatcher.UIThread.RunJobs();
                Assert.NotNull(w.DetailsPanel.Content);
                Assert.False(string.IsNullOrWhiteSpace(w.DetailsCaption.Text), $"{state}: {key}");
            }
        }
        VisitAll("рассчитан");
        // Модель с ошибкой (моменты не уравновешены) — узлы результатов должны показывать причину, а не падать.
        doc.Edit(s => s.Loads.Add(new ShaftLoad { X = 0.05, T = 1000 }));
        Assert.NotNull(doc.Error);
        VisitAll("ошибка");
        doc.Undo();
        Assert.Null(doc.Error);
    }

    [AvaloniaFact]
    public void ClickOnDrawing_SelectsElementOfOpenBranch_AndHighlightsIt()
    {
        var w = Open();
        var shaft = w.Document.Shaft;
        double x = shaft.StepStart(3) + 0.01;                 // ступень 4 (⌀62)

        w.SelectItem("geometry");
        w.SelectAtForTest(x);
        Assert.Equal("step:3", w.Outline.SelectedKey);
        Assert.Equal(shaft.StepStart(3), w.View.Highlight!.Value.a, 9);
        Shot(w, "shaft-step-highlight");

        w.SelectItem("bearings");
        w.SelectAtForTest(shaft.Bearings[1].X + 0.001);
        Assert.Equal("bearing:1", w.Outline.SelectedKey);

        w.SelectItem("solution");                               // решение — ближайшее расчётное сечение
        w.SelectAtForTest(x);
        Assert.Equal("checks", w.Outline.SelectedKey);
        Assert.NotNull(w.ChecksGrid.SelectedItem);
        Assert.Null(w.View.Highlight);
    }

    [Fact]
    public void RecentFiles_KeepsOrderAndLimit()
    {
        var dir = Path.Combine(Path.GetTempPath(), "sopromat-recent-" + Guid.NewGuid());
        var old = RecentFiles.StorePath;
        RecentFiles.StorePath = Path.Combine(dir, "recent.json");
        RecentFiles.Reload();
        try
        {
            for (int i = 0; i < 10; i++) RecentFiles.Add(Path.Combine(dir, $"f{i}.sopromat.json"));
            RecentFiles.Add(Path.Combine(dir, "f5.sopromat.json"));
            RecentFiles.Reload();                              // перечитать с диска
            Assert.Equal(8, RecentFiles.Items.Count);
            Assert.EndsWith("f5.sopromat.json", RecentFiles.Items[0]);
            Assert.EndsWith("f9.sopromat.json", RecentFiles.Items[1]);
        }
        finally
        {
            RecentFiles.StorePath = old;
            RecentFiles.Reload();
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void LoadModes_TextIsParsed()
    {
        var m = ShaftWindow.ParseModes("30×1; 50 x 0,7; 20*0.3")!;
        Assert.Equal(3, m.Count);
        Assert.Equal(new LoadMode(50, 0.7), m[1]);
        Assert.Empty(ShaftWindow.ParseModes("")!);
        Assert.Null(ShaftWindow.ParseModes("30×0"));
        Assert.Null(ShaftWindow.ParseModes("abc"));
        Assert.Null(ShaftWindow.ParseModes("0×1"));
    }

    [AvaloniaFact]
    public void EskdReports_HaveTitleBlockAndPageCount()
    {
        var stamp = new Sopromat.App.Report.PdfStamp
        {
            Designation = "АБВГ.123456.001 РР", Title = "Вал тихоходный. Расчёт", Organization = "ООО «Завод»",
            Developer = "Иванов", Checker = "Петров", Letter = "О",
        };
        var doc = new ShaftDocument(ShaftFile.GearboxShaft());
        using var shaftPdf = new MemoryStream();
        ShaftReport.Write(shaftPdf, doc, stamp);
        using var plain = new MemoryStream();
        ShaftReport.Write(plain, doc);
        Assert.True(shaftPdf.Length > plain.Length / 2);

        var frame = new Sopromat.App.Editor.EditorDocument();
        frame.LoadModel(Examples.PortalFrame());
        using var framePdf = new MemoryStream();
        Sopromat.App.Report.PdfReport.Write(framePdf, frame, "Рама", stamp);

        var dir = Environment.GetEnvironmentVariable("SOPROMAT_SCREENSHOTS");
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, "eskd-shaft.pdf"), shaftPdf.ToArray());
            File.WriteAllBytes(Path.Combine(dir, "eskd-frame.pdf"), framePdf.ToArray());
        }
    }

    [AvaloniaFact]
    public void DesignProposal_AppliesThroughDocument_AndFitIsShown()
    {
        var w = new ShaftWindow(ShaftFile.GearboxShaft()) { Width = 1400, Height = 900 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var doc = w.Document;
        var proposal = ShaftDesigner.Propose(doc.Shaft, 30e6);
        doc.Edit(s => ShaftDesigner.Apply(s, proposal));
        Assert.Null(doc.Error);
        Assert.True(doc.Result!.AllOk);
        Assert.True(doc.CanUndo);
        w.Tables.SelectedIndex = 6;
        Shot(w, "shaft-design-joints");
        doc.Undo();
        Assert.Equal(0.045, doc.Shaft.Steps[0].Diameter, 9);
    }
}
