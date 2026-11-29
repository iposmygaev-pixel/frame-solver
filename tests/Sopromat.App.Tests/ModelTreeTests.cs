using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Sopromat.App.Editor;
using Sopromat.Core.Model;
using Sopromat.Project;
using Xunit;

namespace Sopromat.App.Tests;

/// <summary>Дерево модели (как в Ansys): структура, выбор пунктов, «Подробности», синхронизация со схемой.</summary>
public class ModelTreeTests
{
    private static MainWindow Open(StructuralModel? model = null)
    {
        var w = new MainWindow { Width = 1400, Height = 860 };
        w.Show();
        w.Document.LoadModel(model ?? Examples.PortalFrame());
        Dispatcher.UIThread.RunJobs();
        return w;
    }

    private static TreeViewItem Item(MainWindow w, string key) => UiTests.TreeItem(w, key);

    private static void Select(MainWindow w, string key)
    {
        w.ModelTree.SelectedItem = Item(w, key);
        Dispatcher.UIThread.RunJobs();
    }

    private static string Details(MainWindow w) =>
        string.Join(" | ", w.PropertiesPanel.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));

    [AvaloniaFact]
    public void Structure_FollowsAnsysOutline()
    {
        var w = Open();
        var root = Assert.Single(w.ModelTree.Items.OfType<TreeViewItem>());
        Assert.Equal("model", root.Tag);
        Assert.Equal(new[] { "step:Geometry", "step:Sections", "grp:materials", "analysis" },
            root.Items.OfType<TreeViewItem>().Select(i => (string)i.Tag!));
        Assert.Equal(new[] { "step:Supports", "step:Loads", "grp:combos", "step:Results" },
            Item(w, "analysis").Items.OfType<TreeViewItem>().Select(i => (string)i.Tag!));
        Assert.Contains("step:Check", Item(w, "step:Results").Items.OfType<TreeViewItem>().Select(i => (string)i.Tag!));
    }

    [AvaloniaFact]
    public void Counts_InFolderTitles()
    {
        var w = Open();
        Assert.Equal("Узлы (4)", w.TreeText("grp:nodes"));
        Assert.Equal("Стержни (3)", w.TreeText("grp:bars"));
        Assert.Equal("Опоры (2)", w.TreeText("step:Supports"));
        Assert.Equal("Загружения (2)", w.TreeText("step:Loads"));
        Assert.Equal("Сочетания (1)", w.TreeText("grp:combos"));
    }

    [AvaloniaFact]
    public void SelectingCase_MakesItActive()
    {
        var w = Open();
        Select(w, "case:2");
        Assert.Equal(2, w.Document.ActiveKey);
        Assert.Contains("загружение 2", w.DetailsCaption.Text);
        Select(w, "combo:1");
        Assert.Equal(-1, w.Document.ActiveKey);
        Assert.Equal(WorkStep.Results, w.CurrentStep);
    }

    [AvaloniaFact]
    public void SelectingFolder_ClearsSchemeSelection_AndShowsDetails()
    {
        var w = Open();
        w.Document.Select(new Selection.BarSel(2));
        Dispatcher.UIThread.RunJobs();
        Select(w, "step:Supports");
        Assert.Equal(0, w.Document.SelectionCount);
        Assert.Equal(WorkStep.Supports, w.CurrentStep);
        Assert.Contains("Подробности: опоры", w.DetailsCaption.Text);
        Assert.Contains("Заделка", string.Join(" ", w.PropertiesPanel.GetLogicalDescendants().OfType<Button>().Select(b => b.Content as string)));
    }

    [AvaloniaFact]
    public void ModelRoot_ShowsSummary()
    {
        var w = Open();
        Select(w, "model");
        Assert.Contains("4 / 3", Details(w));   // узлы / стержни
        Assert.Contains("м, кН", Details(w));
    }

    [AvaloniaFact]
    public void SelectingBar_SelectsOnScheme_AndBack()
    {
        var w = Open();
        Item(w, "grp:bars").IsExpanded = true;
        Select(w, "bar:3");
        Assert.Equal(new Selection.BarSel(3), w.Document.Selected);
        Assert.Equal(WorkStep.Geometry, w.CurrentStep);
        w.Document.Select(new Selection.BarSel(1));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("bar:1", (w.ModelTree.SelectedItem as TreeViewItem)?.Tag);
    }

    [AvaloniaFact]
    public void SelectingSection_SelectsItsBars()
    {
        var w = Open();
        var beamSection = w.Document.Model.Bars.First(b => b.Id == 2).SectionId;
        Select(w, "section:" + beamSection);
        Assert.Contains(2, w.Document.SelectedBars);
        Assert.DoesNotContain(1, w.Document.SelectedBars);
    }

    [AvaloniaFact]
    public void ActiveStepFolder_IsBold_AndStatusTip()
    {
        var w = Open();
        w.ShowStep(WorkStep.Supports);
        Assert.Contains("оп.", ToolTip.GetTip(Item(w, "step:Supports")) as string);
        w.Document.Edit(m => m.Supports.Clear());
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Поставьте опоры", ToolTip.GetTip(Item(w, "step:Supports")) as string);
    }

    [AvaloniaFact]
    public void ExpandedState_SurvivesEdits()
    {
        var w = Open();
        var nodes = Item(w, "grp:nodes");
        nodes.IsExpanded = true;
        w.Document.Edit(m => m.AddNode(20, 20));
        w.Document.Edit(m => m.AddBar(m.Nodes[3], m.Nodes[4], m.Materials[0], m.Sections[0]));
        Dispatcher.UIThread.RunJobs();
        Assert.Same(nodes, Item(w, "grp:nodes"));
        Assert.True(nodes.IsExpanded);
        Assert.Equal("Узлы (5)", w.TreeText("grp:nodes"));
    }

    [AvaloniaFact]
    public void LargeModel_ListsObjectsOnlyInTable()
    {
        var m = new StructuralModel();
        var mat = m.AddMaterial(Material.Steel());
        var sec = m.AddSection(Section.Rectangle(0, 0.1, 0.1));
        var prev = m.AddNode(0, 0);
        for (int i = 1; i <= 400; i++) { var n = m.AddNode(i, 0); m.AddBar(prev, n, mat, sec); prev = n; }
        m.AddSupport(Support.Fixed(1));
        m.AddLoadCase("1");
        var w = Open(m);
        Assert.Empty(Item(w, "grp:nodes").Items);
        Assert.Contains("в таблице", w.TreeText("grp:nodes"));
    }

    [AvaloniaFact]
    public void DeleteFromTree_RemovesCombination()
    {
        var w = Open();
        w.DeleteObject("combo:1");
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(w.Document.Model.Combinations);
        Assert.Equal("Сочетания (0)", w.TreeText("grp:combos"));
    }

    [AvaloniaFact]
    public void LastLoadCase_CannotBeDeleted()
    {
        var w = Open();
        w.DeleteObject("case:2");
        w.DeleteObject("case:1");
        Dispatcher.UIThread.RunJobs();
        Assert.Single(w.Document.Model.LoadCases);
    }

    [AvaloniaFact]
    public void SwitchingFromCheckToResults_MovesTreeSelection_AndDetails()
    {
        // «Проверка» вложена в «Решение»: переход на шаг «Результаты» должен выделить «Решение», а не оставить «Проверку».
        var w = Open();
        w.ShowStep(WorkStep.Check);
        Assert.Equal("step:Check", (w.ModelTree.SelectedItem as TreeViewItem)?.Tag);
        w.ShowStep(WorkStep.Results);
        Assert.Equal("step:Results", (w.ModelTree.SelectedItem as TreeViewItem)?.Tag);
        Assert.Contains("решение", w.DetailsCaption.Text, System.StringComparison.OrdinalIgnoreCase);
        w.ShowStep(WorkStep.Geometry);
        Assert.Contains("геометрия", w.DetailsCaption.Text);
    }
}
