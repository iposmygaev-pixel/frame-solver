using Sopromat.Core.Editing;
using Sopromat.Core.Model;
using Sopromat.Project;
using Xunit;

namespace Sopromat.Core.Tests;

public class ModelHistoryTests
{
    /// <summary>Набор правок разного рода: перенос, вставка в середину списка, удаление, нагрузки, параметры.</summary>
    private static readonly Action<StructuralModel>[] Edits =
    {
        m => m.Nodes[1].X += 0.5,
        m => m.SplitBar(m.Bars[0].Id, 2.0),
        m => m.LoadCases[0].Loads.Add(new NodalLoad(m.Nodes[^1].Id, fy: -7e3)),
        m => m.Sections[0].W *= 1.1,
        m => m.Bars[1].EndHinge = !m.Bars[1].EndHinge,
        m => m.DeleteBar(m.Bars[^1].Id),
        m => m.Design.SafetyFactor = 2.0,
        m => m.AddLoadCase("Новое").Add(new BarPointLoad(m.Bars[0].Id, 1, fy: -1e3)),
        m => m.Combinations.Clear(),
        m => m.Supports.RemoveAt(0),
    };

    [Fact]
    public void UndoRedo_ReproducesEveryState()
    {
        var model = Examples.ContinuousBeam();
        var history = new ModelHistory(model);
        var states = new List<string> { ProjectFile.Serialize(model) };
        foreach (var edit in Edits)
        {
            edit(model);
            Assert.True(history.Commit(model));
            states.Add(ProjectFile.Serialize(model));
        }

        for (int i = states.Count - 2; i >= 0; i--)
            Assert.Equal(states[i], ProjectFile.Serialize(history.Undo()));
        Assert.False(history.CanUndo);
        for (int i = 1; i < states.Count; i++)
            Assert.Equal(states[i], ProjectFile.Serialize(history.Redo()));
        Assert.False(history.CanRedo);
    }

    [Fact]
    public void NoChange_CreatesNoStep_AndCurrentRestoresLastCommit()
    {
        var model = Examples.PortalFrame();
        var history = new ModelHistory(model);
        Assert.False(history.Commit(model));
        string committed = ProjectFile.Serialize(model);
        model.Nodes.Clear();                       // незафиксированная (неудачная) правка
        Assert.Equal(committed, ProjectFile.Serialize(history.Current()));
    }

    [Fact]
    public void SmallEdit_StoresOnlyChangedObjects()
    {
        // Большая модель: 21×31 узлов. Перенос одного узла не должен хранить всю модель.
        var m = new StructuralModel();
        var mat = m.AddMaterial(Material.Steel());
        var sec = m.AddSection(Section.Rectangle(0, 0.1, 0.2));
        var n = new Node[21, 31];
        for (int i = 0; i < 21; i++) for (int j = 0; j < 31; j++) n[i, j] = m.AddNode(i, j);
        for (int i = 0; i < 21; i++) for (int j = 0; j < 30; j++) m.AddBar(n[i, j], n[i, j + 1], mat, sec);
        m.AddLoadCase("1");
        long full = ProjectFile.Serialize(m).Length;

        var history = new ModelHistory(m);
        m.Nodes[100].X += 0.25;
        history.Commit(m);
        Assert.True(history.StoredChars < 200, $"Шаг занимает {history.StoredChars} символов при модели {full}");
    }

    [Fact]
    public void DuplicateIds_AreNotLost()
    {
        var m = Examples.ContinuousBeam();
        m.Nodes.Add(new Node(m.Nodes[0].Id, 99, 99));   // ошибочная модель с повтором номера
        var history = new ModelHistory(m);
        m.Nodes[0].Y = 1;
        history.Commit(m);
        Assert.Equal(ProjectFile.Serialize(m), ProjectFile.Serialize(history.Current()));
    }
}
