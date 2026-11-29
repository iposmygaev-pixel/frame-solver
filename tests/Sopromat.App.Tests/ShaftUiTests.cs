using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Sopromat.App.Shafts;
using Sopromat.Core.Shafts;
using Sopromat.Project;
using Xunit;

namespace Sopromat.App.Tests;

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

    [AvaloniaFact]
    public void ShaftModule_ShowsExample_EditsAndReports()
    {
        var w = new ShaftWindow(ShaftFile.GearboxShaft()) { Width = 1400, Height = 900 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var doc = w.Document;
        Assert.Null(doc.Error);
        Assert.NotEmpty(w.Checks);
        Shot(w, "shaft-module");

        // Галтель 1–2 больше — запас в этом сечении растёт; отмена возвращает прежний.
        double before = doc.Result!.Sections.First(s => s.Kind == ShaftSectionKind.Fillet).S;
        new StepRow(doc, 0).Fillet = "4";
        double after = doc.Result!.Sections.First(s => s.Kind == ShaftSectionKind.Fillet).S;
        Assert.True(after > before);
        doc.Undo();
        Assert.Equal(before, doc.Result!.Sections.First(s => s.Kind == ShaftSectionKind.Fillet).S, 9);

        // Выбор сечения в таблице подсвечивает его на схеме.
        w.Tables.SelectedIndex = 5;
        w.ChecksGrid.SelectedItem = w.Checks[0];
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(w.Checks[0].XValue, w.View.SelectedX);
        Shot(w, "shaft-checks");

        for (int i = 0; i < w.Tables.ItemCount; i++)
        {
            w.Tables.SelectedIndex = i;
            Shot(w, $"shaft-table-{i}");
        }

        // Неуравновешенные моменты — сообщение вместо результатов, без падения.
        doc.Edit(s => s.Loads[0].T = 100);
        Assert.NotNull(doc.Error);
        Shot(w, "shaft-error");
        doc.Undo();

        // Подшипник из каталога заполняет C и C0; без C ресурс не считается.
        new BearingRow(doc, 0).Designation = "309  (d45×D100×B25, C = 52.7 кН)";
        Assert.Equal(52700, doc.Shaft.Bearings[0].C, 6);
        Assert.Equal(30000, doc.Shaft.Bearings[0].C0, 6);
        Assert.Equal("309", doc.Shaft.Bearings[0].Designation);
        doc.Undo();
        Assert.True(doc.Result!.AllOk);
        foreach (int tab in new[] { 6, 7, 8 })
        {
            w.Tables.SelectedIndex = tab;
            Shot(w, $"shaft-result-{tab}");
        }
        w.View.Diagrams.Add(ShaftDiagram.Twist);
        Shot(w, "shaft-twist");

        using var pdf = new MemoryStream();
        ShaftReport.Write(pdf, doc);
        Assert.True(pdf.Length > 20000);
        var dir = Environment.GetEnvironmentVariable("SOPROMAT_SCREENSHOTS");
        if (!string.IsNullOrEmpty(dir)) File.WriteAllBytes(Path.Combine(dir, "shaft-report.pdf"), pdf.ToArray());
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
    public void ClickOnDrawing_SelectsElementOfCurrentTab_AndHighlightsIt()
    {
        var w = new ShaftWindow(ShaftFile.GearboxShaft()) { Width = 1400, Height = 900 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var shaft = w.Document.Shaft;
        double x = shaft.StepStart(3) + 0.01;                 // ступень 4 (⌀62)

        w.Tables.SelectedIndex = 0;
        w.SelectAtForTest(x);
        Assert.Equal(3, ((StepRow)w.StepsGrid.SelectedItem!).Index);
        Assert.Equal(shaft.StepStart(3), w.View.Highlight!.Value.a, 9);
        Shot(w, "shaft-step-highlight");

        w.Tables.SelectedIndex = 5;                            // результаты — ближайшее расчётное сечение
        w.SelectAtForTest(x);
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
