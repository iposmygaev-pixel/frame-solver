using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Sopromat.App.Reducers;
using Sopromat.App.Report;
using Sopromat.Core.Reducers;
using Xunit;

namespace Sopromat.App.Tests;

/// <summary>Модуль «Редуктор»: дерево, правка в «Подробностях», связь с модулем «Вал», пояснительная записка.</summary>
public class ReducerUiTests
{

    private static ReducerWindow Open(int stages = 1)
    {
        var w = new ReducerWindow(ReducerAnalysis.Example(stages)) { Width = 1400, Height = 900 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        return w;
    }

    private static Control Details(ReducerWindow w) => (Control)w.DetailsPanel.Content!;

    [AvaloniaFact]
    public void Tree_AndScheme()
    {
        var w = Open(2);
        Assert.Null(w.Document.Error);
        Assert.True(w.Document.Result!.AllOk);
        Assert.Equal(new[] { "input", "stage:0", "stage:1", "shaft:0", "shaft:1", "shaft:2", "solution" }, UiTestsTree.Children(w.ModelTree, "reducer"));
        Assert.Equal(Sopromat.App.Outline.OutlineStatus.Ok, w.Outline.Status("solution"));
        Assert.True(w.Scheme.IsVisible);
        TestShots.Shot(w, "reducer-scheme");

        w.Outline.Select("shaft:1", silent: false);
        Dispatcher.UIThread.RunJobs();
        Assert.True(w.ShaftView.IsVisible);                    // для вала — его чертёж с эпюрами
        Assert.Contains("Вал 2", w.DetailsCaption.Text);
        TestShots.Shot(w, "reducer-shaft");

        w.Outline.Select("stage:0", silent: false);
        Assert.True(w.Scheme.IsVisible);
        Assert.Equal("stage:0", w.Scheme.Selected);
        TestShots.Shot(w, "reducer-stage");
    }

    [AvaloniaFact]
    public void Details_ChangeInputTorque_RecalculatesEverything()
    {
        var w = Open();
        double aw = w.Document.Result!.Gears[0].Aw;
        w.Outline.Select("input", silent: false);
        ModelTreeTests.TypeIn(Details(w), "Момент T1, Н·м", "300");
        Assert.Equal(300, w.Document.Reducer.T1);
        Assert.True(w.Document.Result!.Gears[0].Aw > aw);       // передача подобрана заново
        w.Document.Undo();
        Assert.Equal(aw, w.Document.Result!.Gears[0].Aw);
    }

    [AvaloniaFact]
    public void Stage_FixGeometry_ThenEditModule()
    {
        var w = Open();
        w.Outline.Select("stage:0", silent: false);
        var g = w.Document.Result!.Gears[0];
        var fix = Details(w).GetLogicalDescendantsOfButtons().First(b => (string)b.Content! == "Зафиксировать подобранную");
        fix.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(g.Module, w.Document.Reducer.Stages[0].Module);
        Assert.False(w.Document.Result!.Gears[0].Designed);
        Assert.Equal(g.Aw, w.Document.Result.Gears[0].Aw, 6);
    }

    [AvaloniaFact]
    public void ShaftModule_EditsComeBack()
    {
        var w = Open();
        var sw = w.OpenShaftForTest(0);
        int steps = w.Document.Reducer.Shafts[0].Steps.Count;
        sw.Document.Edit(s => s.Steps[0].FilletRight = 0.003);
        Assert.Equal(0.003, w.Document.Reducer.Shafts[0].Steps[0].FilletRight, 9);
        Assert.Equal(steps, w.Document.Reducer.Shafts[0].Steps.Count);
        Assert.DoesNotContain(w.Document.Reducer.Shafts[0].Loads, l => l.Note.StartsWith(ReducerAnalysis.AutoTag));
    }

    [AvaloniaFact]
    public void AddAndRemoveStage()
    {
        var w = Open();
        w.AddStageForTest();
        Assert.Equal(2, w.Document.Reducer.Stages.Count);
        Assert.Equal(3, w.Document.Reducer.Shafts.Count);
        Assert.Null(w.Document.Error);
        w.Document.Undo();
        Assert.Single(w.Document.Reducer.Stages);
    }

    [AvaloniaFact]
    public void ExplanatoryNote_IsGenerated()
    {
        var w = Open(2);
        var stamp = new PdfStamp { Designation = "РМ.00.00.000", Title = "Редуктор", Developer = "Иванов", Checker = "Петров", Organization = "ООО «Завод»" };
        using var pdf = new MemoryStream();
        ReducerNote.Write(pdf, w.Document, stamp);
        Assert.True(pdf.Length > 100_000, $"{pdf.Length} байт");
        var dir = Environment.GetEnvironmentVariable("SOPROMAT_SCREENSHOTS");
        if (!string.IsNullOrEmpty(dir)) { Directory.CreateDirectory(dir); File.WriteAllBytes(Path.Combine(dir, "reducer-note.pdf"), pdf.ToArray()); }
        using var plain = new MemoryStream();
        ReducerNote.Write(plain, w.Document);
        Assert.True(plain.Length > 50_000);
    }
}

public class ReducerKindsUiTests
{
    [AvaloniaTheory]
    [InlineData(StageKind.Bevel)] [InlineData(StageKind.Worm)]
    public void KindReducer_TreeAndNote(StageKind kind)
    {
        var w = new ReducerWindow(ReducerAnalysis.Example(kind)) { Width = 1400, Height = 900 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.True(w.Document.Result!.AllOk);
        Assert.Contains(kind == StageKind.Bevel ? "коническая" : "червячная", w.TreeText("stage:0"));
        Assert.Contains("torsion", UiTestsTree.Children(w.ModelTree, "solution"));
        w.Outline.Select("torsion", silent: false);
        Assert.Contains("Крутильные колебания", w.DetailsCaption.Text);
        w.Outline.Select("stage:0", silent: false);
        var dir = Environment.GetEnvironmentVariable("SOPROMAT_SCREENSHOTS");
        using var pdf = new MemoryStream();
        ReducerNote.Write(pdf, w.Document, new PdfStamp { Designation = "РМ.01" });
        Assert.True(pdf.Length > 60_000);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, $"reducer-note-{kind}.pdf"), pdf.ToArray());
            var frame = Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w);
            frame?.Save(Path.Combine(dir, $"reducer-{kind}.png"));
        }
    }

    [AvaloniaTheory]
    [InlineData(StageKind.Cylindrical)] [InlineData(StageKind.Bevel)] [InlineData(StageKind.Worm)]
    public void EveryTreeNode_OpensDetails_AndFixKeepsGeometry(StageKind kind)
    {
        var w = new ReducerWindow(ReducerAnalysis.Example(kind)) { Width = 1400, Height = 900 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var keys = UiTestsTree.All(w.ModelTree.Items).Select(i => (string)i.Tag!).ToList();
        Assert.Contains("torsion", keys);
        foreach (var key in keys)
        {
            w.Outline.Select(key, silent: false);
            Dispatcher.UIThread.RunJobs();
            Assert.False(string.IsNullOrWhiteSpace(w.DetailsCaption.Text), key);
            Assert.NotNull(w.DetailsPanel.Content);
        }
        // Вал редуктора — действие «Эскиз DXF…» в подробностях.
        w.Outline.Select("shaft:0", silent: false);
        Assert.Contains(((Control)w.DetailsPanel.Content!).GetLogicalDescendantsOfButtons(), b => (string)b.Content! == "Эскиз DXF…");

        // Фиксация подобранной геометрии не меняет передачу (у червячной — вместе со смещением x).
        var g = w.Document.Result!.Gears[0];
        w.Outline.Select("stage:0", silent: false);
        var fix = ((Control)w.DetailsPanel.Content!).GetLogicalDescendantsOfButtons().First(b => (string)b.Content! == "Зафиксировать подобранную");
        fix.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        var f = w.Document.Result!.Gears[0];
        Assert.False(f.Designed);
        Assert.Equal(g.Aw, f.Aw, 6);
        Assert.Equal(g.D2, f.D2, 6);
        Assert.Equal(g.Ok, f.Ok);
        Assert.Null(w.Document.Error);
    }

    [AvaloniaFact]
    public void StageKind_CyclesThroughAllKinds_WithoutErrors()
    {
        var w = new ReducerWindow(ReducerAnalysis.Example(2)) { Width = 1400, Height = 900 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        foreach (int kind in new[] { 1, 2, 0, 2, 1, 0 })
        {
            w.Outline.Select("stage:0", silent: false);
            ModelTreeTests.ChooseIn((Control)w.DetailsPanel.Content!, "Вид передачи", kind);
            Assert.Equal((StageKind)kind, w.Document.Reducer.Stages[0].Kind);
            Assert.Null(w.Document.Error);
            Assert.NotNull(w.Document.Result!.Torsion);
        }
        w.Document.Undo();
        Assert.Equal(StageKind.Bevel, w.Document.Reducer.Stages[0].Kind);
    }

    [AvaloniaFact]
    public void DriveSelection_FromDetails_SetsMotorAndRebuilds()
    {
        var w = new ReducerWindow(ReducerAnalysis.Example(2)) { Width = 1400, Height = 900 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        w.Outline.Select("input", silent: false);
        ModelTreeTests.TypeIn((Control)w.DetailsPanel.Content!, "Мощность на выходе, кВт", "3");
        ModelTreeTests.TypeIn((Control)w.DetailsPanel.Content!, "Частота выходного вала, об/мин", "60");
        Assert.Equal(3000, w.Document.Reducer.OutputPower, 9);
        var pick = ((Control)w.DetailsPanel.Content!).GetLogicalDescendantsOfButtons().First(b => (string)b.Content! == "Подобрать двигатель и u ступеней");
        pick.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        var r = w.Document.Reducer;
        Assert.Equal("АИР100L4", r.Motor);
        Assert.Equal(1410, r.N1, 9);
        Assert.Null(w.Document.Error);
        Assert.InRange(w.Document.Result!.Kinematics[^1].N, 60 * 0.92, 60 * 1.08);
        Assert.Contains(Sopromat.App.Outline.DetailsGrid.Texts((Control)w.DetailsPanel.Content!), t => t.Contains("АИР100L4"));
        using var pdf = new MemoryStream();
        ReducerNote.Write(pdf, w.Document);
        Assert.True(pdf.Length > 60_000);
        // Вместе с двигателем подобраны муфты; выходную — на зубчатую.
        Assert.StartsWith("МУВП", w.Document.Reducer.InputCouplingName);
        ModelTreeTests.ChooseIn((Control)w.DetailsPanel.Content!, "Выход: вид муфты", 1);
        Assert.StartsWith("Зубчатая", w.Document.Reducer.OutputCouplingName);
        ModelTreeTests.TypeIn((Control)w.DetailsPanel.Content!, "Жёсткость выходной муфты, Н·м/рад", "50000");
        Assert.Equal("", w.Document.Reducer.OutputCouplingName);   // ручная жёсткость — типоразмер не указан
        w.Document.Undo();
        // Ручной ввод n1 отменяет подобранный двигатель.
        ModelTreeTests.TypeIn((Control)w.DetailsPanel.Content!, "Частота n1, об/мин", "1000");
        Assert.Equal("", w.Document.Reducer.Motor);
        w.Document.Undo();
        Assert.Equal("АИР100L4", w.Document.Reducer.Motor);
    }

    [AvaloniaFact]
    public void ChangingStageKind_RebuildsShafts()
    {
        var w = new ReducerWindow(ReducerAnalysis.Example(1)) { Width = 1400, Height = 900 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        w.Outline.Select("stage:0", silent: false);
        ModelTreeTests.ChooseIn((Control)w.DetailsPanel.Content!, "Вид передачи", 2);
        Assert.Equal(StageKind.Worm, w.Document.Reducer.Stages[0].Kind);
        Assert.True(w.Document.Reducer.Stages[0].U >= 8);
        Assert.Null(w.Document.Error);
        Assert.All(w.Document.Reducer.Shafts[0].Bearings, b => Assert.Equal(Sopromat.Core.Shafts.BearingKind.TaperedRoller, b.Kind));
    }
}

internal static class LogicalHelpers
{
    public static IEnumerable<Button> GetLogicalDescendantsOfButtons(this Control c) =>
        Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(c).OfType<Button>();
}
