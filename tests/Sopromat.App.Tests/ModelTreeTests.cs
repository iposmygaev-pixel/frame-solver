using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Sopromat.App.Editor;
using Sopromat.App.Outline;
using Sopromat.Core.Model;
using Sopromat.Project;
using Xunit;

namespace Sopromat.App.Tests;

/// <summary>Дерево модели по устройству Ansys Mechanical: структура, состояния, выбор пунктов, «Подробности», правка в ячейках.</summary>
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
    private static string[] Children(MainWindow w, string key) => Item(w, key).Items.OfType<TreeViewItem>().Select(i => (string)i.Tag!).ToArray();

    private static void Select(MainWindow w, string key)
    {
        w.ModelTree.SelectedItem = Item(w, key);
        Dispatcher.UIThread.RunJobs();
    }

    private static string Details(MainWindow w) => string.Join(" | ", DetailsGrid.Texts((Control)w.PropertiesPanel.Content!));

    private static void Type(MainWindow w, string label, string value) => TypeIn((Control)w.PropertiesPanel.Content!, label, value);

    /// <summary>Ввести значение в ячейку панели «Подробности» по названию свойства и нажать Enter.</summary>
    internal static void TypeIn(Control panel, string label, string value)
    {
        var row = panel.GetLogicalDescendants().OfType<Grid>()
            .First(g => g.Children.OfType<Border>().FirstOrDefault()?.Child is TextBlock t && t.Text == label);
        var box = row.GetLogicalDescendants().OfType<TextBox>().Single();
        box.Text = value;
        box.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Enter });
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Выбрать пункт выпадающего списка в ячейке «Подробностей».</summary>
    internal static void ChooseIn(Control panel, string label, int index)
    {
        var row = panel.GetLogicalDescendants().OfType<Grid>()
            .First(g => g.Children.OfType<Border>().FirstOrDefault()?.Child is TextBlock t && t.Text == label);
        row.GetLogicalDescendants().OfType<ComboBox>().Single().SelectedIndex = index;
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Structure_FollowsAnsysOutline()
    {
        var w = Open();
        var root = Assert.Single(w.ModelTree.Items.OfType<TreeViewItem>());
        Assert.Equal("project", root.Tag);
        Assert.Equal(new[] { "model" }, Children(w, "project"));
        Assert.Equal(new[] { "step:Geometry", "grp:materials", "step:Sections", "analysis" }, Children(w, "model"));
        Assert.Equal(new[] { "settings", "support:1", "support:4", "case:1", "case:2", "combo:1", "step:Results" }, Children(w, "analysis"));
        Assert.Equal(new[] { "solinfo", "res:N", "res:Q", "res:M", "res:Deformed", "reactions", "displacements", "strength", "stability" },
            Children(w, "step:Results"));
        Assert.Equal(new[] { "bar:1", "bar:2", "bar:3" }, Children(w, "step:Geometry"));
    }

    [AvaloniaFact]
    public void Names_LikeAnsysObjects()
    {
        var w = Open();
        Assert.Equal("Статический прочностной расчёт", w.TreeText("analysis"));
        Assert.Equal("Настройки анализа", w.TreeText("settings"));
        Assert.Equal("Заделка — узел 1", w.TreeText("support:1"));
        Assert.Equal("Загружение «Ветер»", w.TreeText("case:2"));
        Assert.Equal("Распределённая — стержень 1", w.TreeText("load:2/0"));
    }

    [AvaloniaFact]
    public void Statuses_ShowProblems()
    {
        var w = Open();   // в примере прочность не обеспечена
        Assert.Equal(OutlineStatus.Ok, w.Outline.Status("step:Geometry"));
        Assert.Equal(OutlineStatus.Error, w.Outline.Status("strength"));
        Assert.Equal(OutlineStatus.Ok, w.Outline.Status("res:M"));
        w.Document.Edit(m => m.Supports.Clear());
        Dispatcher.UIThread.RunJobs();
        Assert.NotEqual(OutlineStatus.Ok, w.Outline.Status("analysis"));
        Assert.Equal(OutlineStatus.Undefined, w.Outline.Status("res:M"));
    }

    [AvaloniaFact]
    public void SelectingCase_MakesItActive()
    {
        var w = Open();
        Select(w, "case:2");
        Assert.Equal(2, w.Document.ActiveKey);
        Assert.Contains("Загружение «Ветер»", w.DetailsCaption.Text);
        Select(w, "combo:1");
        Assert.Equal(-1, w.Document.ActiveKey);
    }

    [AvaloniaFact]
    public void SelectingResult_SwitchesDiagram()
    {
        var w = Open();
        Select(w, "res:Q");
        Assert.Equal(ResultView.Q, w.SchemeControl.View);
        Assert.Equal(WorkStep.Results, w.CurrentStep);
        Select(w, "res:Deformed");
        Assert.Equal(ResultView.Deformed, w.SchemeControl.View);
        Select(w, "strength");
        Assert.Equal(WorkStep.Check, w.CurrentStep);
        Assert.Equal(ResultView.Stress, w.SchemeControl.View);
        Assert.Contains("Не проходят", Details(w));
    }

    [AvaloniaFact]
    public void SelectingFolder_ClearsSchemeSelection()
    {
        var w = Open();
        w.Document.Select(new Selection.BarSel(2));
        Dispatcher.UIThread.RunJobs();
        Select(w, "settings");
        Assert.Equal(0, w.Document.SelectionCount);
        Assert.Contains("Настройки анализа", w.DetailsCaption.Text);
    }

    [AvaloniaFact]
    public void SelectingBar_SelectsOnScheme_AndBack()
    {
        var w = Open();
        Select(w, "bar:3");
        Assert.Equal(new Selection.BarSel(3), w.Document.Selected);
        Assert.Equal(WorkStep.Geometry, w.CurrentStep);
        w.Document.Select(new Selection.BarSel(1));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("bar:1", w.Outline.SelectedKey);
        Assert.Contains("Стержень 1", w.DetailsCaption.Text);
    }

    [AvaloniaFact]
    public void SelectingSection_HighlightsItsBars()
    {
        var w = Open();
        var beamSection = w.Document.Model.Bars.First(b => b.Id == 2).SectionId;
        Select(w, "section:" + beamSection);
        Assert.Contains(2, w.Document.SelectedBars);
        Assert.DoesNotContain(1, w.Document.SelectedBars);
        Assert.Equal("section:" + beamSection, w.Outline.SelectedKey);   // выделение в дереве не перескочило на группу
    }

    [AvaloniaFact]
    public void Details_EditLoadInPlace()
    {
        var w = Open();
        Select(w, "load:2/0");
        Type(w, "q в начале, кН/м", "4");
        var q = (BarDistributedLoad)w.Document.Model.LoadCases[1].Loads[0];
        Assert.Equal(4e3, q.Q1, 6);
        Type(w, "Начало участка, м", "9");   // за пределами стержня 5 м — не принимается
        Assert.Equal(0, ((BarDistributedLoad)w.Document.Model.LoadCases[1].Loads[0]).Start);
    }

    [AvaloniaFact]
    public void Details_EditSupportSpringAndSettings()
    {
        var w = Open();
        Select(w, "support:4");
        Assert.Contains("Шарнирно-неподвижная — узел 4", w.DetailsCaption.Text);
        Type(w, "Угол осей, °", "15");
        Assert.Equal(15, w.Document.Model.Supports.First(s => s.NodeId == 4).Angle);
        Select(w, "settings");
        Type(w, "Коэффициент запаса n", "1.2");
        Assert.Equal(1.2, w.Document.Model.Design.SafetyFactor, 9);
        Type(w, "Коэффициент запаса n", "-1");
        Assert.Equal(1.2, w.Document.Model.Design.SafetyFactor, 9);
    }

    [AvaloniaFact]
    public void Details_MaterialAndSection_RejectBadValues()
    {
        var w = Open();
        var mat = w.Document.Model.Materials[0];
        Select(w, "material:" + mat.Id);
        Type(w, "Модуль упругости E, МПа", "0");
        Assert.Equal(mat.E, w.Document.Model.Materials[0].E);
        Type(w, "Предел текучести σт, МПа", "300");
        Assert.Equal(300e6, w.Document.Model.Materials[0].YieldStrength, 3);
        var sec = w.Document.Model.Sections[0];
        Select(w, "section:" + sec.Id);
        Type(w, "Площадь A, см²", "-5");
        Assert.Equal(sec.A, w.Document.Model.Sections[0].A);
    }

    [AvaloniaFact]
    public void ModelRoot_ShowsSummary_AndUnits()
    {
        var w = Open();
        Select(w, "model");
        Assert.Contains("м, кН, кН·м (строительство)", Details(w));
        Assert.Contains("Стержни | 3", Details(w));
    }

    [AvaloniaFact]
    public void StepSwitch_MovesSelectionToStepItem()
    {
        var w = Open();
        w.ShowStep(WorkStep.Check);
        Assert.Equal("strength", w.Outline.SelectedKey);
        w.ShowStep(WorkStep.Results);
        Assert.Equal("step:Results", w.Outline.SelectedKey);
        Assert.Contains("Решение", w.DetailsCaption.Text);
        w.ShowStep(WorkStep.Supports);
        Assert.Equal("analysis", w.Outline.SelectedKey);
        w.ShowStep(WorkStep.Geometry);
        Assert.Contains("Геометрия", w.DetailsCaption.Text);
    }

    [AvaloniaFact]
    public void ExpandedState_SurvivesEdits()
    {
        var w = Open();
        var geometry = Item(w, "step:Geometry");
        geometry.IsExpanded = false;
        w.Document.Edit(m => m.AddNode(20, 20));
        w.Document.Edit(m => m.AddBar(m.Nodes[3], m.Nodes[4], m.Materials[0], m.Sections[0]));
        Dispatcher.UIThread.RunJobs();
        Assert.Same(geometry, Item(w, "step:Geometry"));
        Assert.False(geometry.IsExpanded);
        Assert.Equal(4, Children(w, "step:Geometry").Length);
    }

    [AvaloniaFact]
    public void LargeModel_ListsBarsOnlyInTable()
    {
        var m = new StructuralModel();
        var mat = m.AddMaterial(Material.Steel());
        var sec = m.AddSection(Section.Rectangle(0, 0.1, 0.1));
        var prev = m.AddNode(0, 0);
        for (int i = 1; i <= 400; i++) { var n = m.AddNode(i, 0); m.AddBar(prev, n, mat, sec); prev = n; }
        m.AddSupport(Support.Fixed(1));
        m.AddLoadCase("1");
        var w = Open(m);
        Assert.Empty(Children(w, "step:Geometry"));
        Assert.Contains("в таблице", w.TreeText("step:Geometry"));
    }

    [AvaloniaFact]
    public void ContextMenu_InsertOnAnalysis()
    {
        var w = Open();
        var insert = w.Outline.MenuFor!("analysis").OfType<MenuItem>().First(i => (string)i.Header! == "Вставить");
        var force = insert.Items.OfType<MenuItem>().First(i => (string)i.Header! == "Сила в узле");
        force.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal(Tool.NodalLoad, w.Settings.Tool);
        // У объектов — «Параметры…», «Переименовать», «Удалить».
        var headers = w.Outline.MenuFor!("case:1").OfType<MenuItem>().Select(i => (string)i.Header!).ToList();
        Assert.Contains("Переименовать", headers);
        Assert.Contains("Удалить", headers);
    }

    [AvaloniaFact]
    public void DeleteKey_RemovesCombination()
    {
        var w = Open();
        Select(w, "combo:1");
        w.DeleteObject("combo:1");
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(w.Document.Model.Combinations);
        Assert.DoesNotContain("combo:1", Children(w, "analysis"));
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
}
