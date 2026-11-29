using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Sopromat.App.Editor;
using Sopromat.Core.Model;
using Sopromat.Project;
using Xunit;

namespace Sopromat.App.Tests;

/// <summary>
/// Окна параметров объектов (двойной щелчок в дереве или на схеме): правка значений, отказ при неверном вводе,
/// «Отмена» ничего не меняет. Ответ окна подставляется через <see cref="Dialogs.TestAnswer"/>.
/// </summary>
[Collection("Dialogs")]
public class ObjectDialogTests : IDisposable
{
    public void Dispose() => Dialogs.TestAnswer = null;

    private static MainWindow Open()
    {
        var w = new MainWindow { Width = 1400, Height = 860 };
        w.Show();
        w.Document.LoadModel(Examples.PortalFrame());   // узлы (0,0) (0,5) (12,5) (12,0); единицы — м, кН
        Dispatcher.UIThread.RunJobs();
        return w;
    }

    /// <summary>Ответить на форму: изменить поля (по номеру), выбор и флажки.</summary>
    private static void Answer(Func<Dialogs.FormResult, Dialogs.FormResult?> change) =>
        Dialogs.TestAnswer = (_, initial) => change(initial);

    private static Dialogs.FormResult With(Dialogs.FormResult r, params (int i, string v)[] values)
    {
        var v = r.Values.ToArray();
        foreach (var (i, x) in values) v[i] = x;
        return r with { Values = v };
    }

    private static void Run(Task t) { Dispatcher.UIThread.RunJobs(); Assert.True(t.IsCompleted); }

    [AvaloniaFact]
    public void Cancel_ChangesNothing()
    {
        var w = Open();
        int version = w.Document.Model.GetHashCode();
        var before = ProjectFile.Serialize(w.Document.Model);
        Answer(_ => null);
        Run(w.EditObject("node:2"));
        Run(w.EditObject("bar:1"));
        Run(w.EditObject("load:1/0"));
        Assert.Equal(before, ProjectFile.Serialize(w.Document.Model));
        Assert.False(w.Document.CanUndo);
    }

    [AvaloniaFact]
    public void Node_MoveAndChangeSupport()
    {
        var w = Open();
        var m = w.Document.Model;
        bool structural = m.Units == UnitPreset.Structural;
        string x = structural ? "1.5" : "1500";
        // Поля: X, Y, угол, kx, ky, kφ; выбор: тип опоры (2 — шарнирно-подвижная).
        Answer(r => With(r, (0, x)) with { Choices = new[] { 2 } });
        Run(w.EditObject("node:2"));
        var node = w.Document.Model.Nodes.First(n => n.Id == 2);
        Assert.Equal(1.5, node.X, 9);
        var s = w.Document.Model.Supports.Single(q => q.NodeId == 2);
        Assert.False(s.FixX); Assert.True(s.FixY); Assert.False(s.FixRz);
    }

    [AvaloniaFact]
    public void Node_SpecialSupport_FromCheckboxes()
    {
        var w = Open();
        // Последний пункт — «особая»: только связь по x и запрет поворота.
        Answer(r => r with { Choices = new[] { 5 }, Checks = new[] { true, false, true } });
        Run(w.EditObject("support:1"));
        var s = w.Document.Model.Supports.Single(q => q.NodeId == 1);
        Assert.True(s.FixX); Assert.False(s.FixY); Assert.True(s.FixRz);
        Assert.Contains("Особая", w.TreeText("support:1"));
    }

    [AvaloniaFact]
    public void Node_SpecialSupport_WithoutAnyLink_IsRejected()
    {
        var w = Open();
        var before = ProjectFile.Serialize(w.Document.Model);
        Answer(r => r with { Choices = new[] { 5 }, Checks = new[] { false, false, false } });
        Run(w.EditObject("support:1"));
        Assert.Equal(before, ProjectFile.Serialize(w.Document.Model));
    }

    [AvaloniaTheory]
    [InlineData(0, "abc")]
    [InlineData(3, "-5")]
    public void Node_BadInput_IsRejected(int field, string value)
    {
        var w = Open();
        var before = ProjectFile.Serialize(w.Document.Model);
        Answer(r => With(r, (field, value)));
        Run(w.EditObject("node:2"));
        Assert.Equal(before, ProjectFile.Serialize(w.Document.Model));
    }

    [AvaloniaTheory]
    [InlineData("2.7", "3")]   // дробный номер узла
    [InlineData("99", "3")]    // нет такого узла
    [InlineData("3", "3")]     // начало = конец
    [InlineData("2", "3")]     // такой стержень уже есть (стержень 2: 2–3)
    public void Bar_BadNodes_AreRejected(string start, string end)
    {
        var w = Open();
        var before = ProjectFile.Serialize(w.Document.Model);
        Answer(r => With(r, (0, start), (1, end)));
        Run(w.EditObject("bar:1"));
        Assert.Equal(before, ProjectFile.Serialize(w.Document.Model));
    }

    [AvaloniaFact]
    public void Bar_HingesAndMu()
    {
        var w = Open();
        Answer(r => With(r, (2, "0.7")) with { Checks = new[] { true, false } });
        Run(w.EditObject("bar:2"));
        var bar = w.Document.Model.Bars.First(b => b.Id == 2);
        Assert.Equal(0.7, bar.BucklingFactor, 9);
        Assert.True(bar.StartHinge);
        Assert.False(bar.EndHinge);
    }

    [AvaloniaTheory]
    [InlineData(1, "0")]      // A = 0
    [InlineData(2, "-1")]     // I < 0
    [InlineData(3, "-1")]     // W < 0
    [InlineData(1, "x")]
    public void Section_BadValues_AreRejected(int field, string value)
    {
        var w = Open();
        var before = ProjectFile.Serialize(w.Document.Model);
        Answer(r => With(r, (field, value)));
        Run(w.EditObject("section:" + w.Document.Model.Sections[0].Id));
        Assert.Equal(before, ProjectFile.Serialize(w.Document.Model));
    }

    [AvaloniaFact]
    public void Section_BlankName_KeepsOldName()
    {
        var w = Open();
        var sec = w.Document.Model.Sections[0];
        string name = sec.Name;
        Answer(r => With(r, (0, "  "), (1, "100")));
        Run(w.EditObject("section:" + sec.Id));
        Assert.Equal(name, w.Document.Model.Sections[0].Name);
    }

    [AvaloniaTheory]
    [InlineData(1, "0")]       // E = 0
    [InlineData(2, "-245")]    // σт < 0
    [InlineData(3, "100")]     // σв < σт
    public void Material_BadValues_AreRejected(int field, string value)
    {
        var w = Open();
        var before = ProjectFile.Serialize(w.Document.Model);
        Answer(r => With(r, (field, value)));
        Run(w.EditObject("material:" + w.Document.Model.Materials[0].Id));
        Assert.Equal(before, ProjectFile.Serialize(w.Document.Model));
    }

    [AvaloniaFact]
    public void Load_DistributedPartial_AndRejectsOutsideBar()
    {
        var w = Open();
        var doc = w.Document;
        int caseId = doc.Model.LoadCases[1].Id;   // «Ветер»: распределённая на стержне 1 (длина 5 м)
        Assert.IsType<BarDistributedLoad>(doc.Model.LoadCases[1].Loads[0]);
        bool structural = doc.Model.Units == UnitPreset.Structural;
        string Len(double m) => (structural ? m : m * 1000).ToString(System.Globalization.CultureInfo.InvariantCulture);
        // Поля: стержень, начало, конец, q1, q2.
        Answer(r => With(r, (1, Len(1)), (2, Len(4))));
        Run(w.EditObject($"load:{caseId}/0"));
        var d = (BarDistributedLoad)doc.Model.LoadCases[1].Loads[0];
        Assert.Equal(1, d.Start, 9);
        Assert.Equal(4, d.End!.Value, 9);

        var before = ProjectFile.Serialize(doc.Model);
        Answer(r => With(r, (1, Len(3)), (2, Len(9))));   // конец за пределами стержня
        Run(w.EditObject($"load:{caseId}/0"));
        Assert.Equal(before, ProjectFile.Serialize(doc.Model));
    }

    [AvaloniaFact]
    public void Combination_FormulaWithMinus()
    {
        var w = Open();
        var combo = w.Document.Model.Combinations[0];
        Answer(r => With(r, (1, "1.2*1 − 0.5*2")));
        Run(w.EditObject("combo:" + combo.Id));
        var terms = w.Document.Model.Combinations[0].Terms;
        Assert.Equal(-0.5, terms.Single(t => t.LoadCaseId == 2).Factor, 9);
        Assert.Null(w.Document.Error);
    }

    [AvaloniaFact]
    public void Combination_UnknownCase_IsRejected()
    {
        var w = Open();
        var before = ProjectFile.Serialize(w.Document.Model);
        Answer(r => With(r, (1, "1*1 + 1*77")));
        Run(w.EditObject("combo:" + w.Document.Model.Combinations[0].Id));
        Assert.Equal(before, ProjectFile.Serialize(w.Document.Model));
    }

    [AvaloniaFact]
    public void Case_RenameAndSelfWeight_FromDetailsAndDialog()
    {
        var w = Open();
        Answer(r => With(r, (0, "Постоянная")) with { Checks = new[] { true } });
        Run(w.EditObject("case:1"));
        var lc = w.Document.Model.LoadCases[0];
        Assert.Equal("Постоянная", lc.Name);
        Assert.True(lc.SelfWeight);
        Assert.Contains("Постоянная", w.TreeText("case:1"));
    }

    [AvaloniaFact]
    public void DoubleClickOnScheme_OpensParameters()
    {
        var w = Open();
        string? title = null;
        Dialogs.TestAnswer = (t, _) => { title = t; return null; };
        w.SelectTool(Tool.Select);
        Run(w.EditSelection(new Selection.BarSel(2)));
        Assert.Equal("Стержень 2", title);
    }
}
