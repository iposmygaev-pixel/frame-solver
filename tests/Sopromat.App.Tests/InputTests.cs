using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Sopromat.App.Editor;
using Sopromat.Project;
using Xunit;

namespace Sopromat.App.Tests;

/// <summary>Ввод дробных чисел с клавиатуры: точка и запятая должны набираться.</summary>
public class InputTests
{
    private static void Type(Window w, string text)
    {
        foreach (char c in text)
        {
            w.KeyTextInput(c.ToString());
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaTheory]
    [InlineData("2.5")]
    [InlineData("2,5")]
    public void TableCell_AcceptsDecimalSeparator(string typed)
    {
        var w = new MainWindow { Width = 1400, Height = 860 };
        w.Show();
        w.Document.LoadModel(Examples.ContinuousBeam());
        Dispatcher.UIThread.RunJobs();

        var grid = w.NodesGrid;
        w.ShowNodesTable();
        Dispatcher.UIThread.RunJobs();
        grid.SelectedIndex = 1;
        grid.CurrentColumn = grid.Columns[1];
        Assert.True(grid.BeginEdit());
        Dispatcher.UIThread.RunJobs();
        var box = grid.GetVisualDescendants().OfType<TextBox>().First(t => t.IsVisible);
        box.Focus();
        box.SelectAll();
        Type(w, typed);
        Assert.Equal(typed, box.Text);
        w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2.5, w.Document.Model.Nodes[1].X, 9);
    }

    [AvaloniaTheory]
    [InlineData("-12.5")]
    [InlineData("-12,5")]
    public void ToolField_AcceptsDecimalSeparator(string typed)
    {
        var w = new MainWindow { Width = 1400, Height = 860 };
        w.Show();
        w.SelectTool(Tool.NodalLoad);
        Dispatcher.UIThread.RunJobs();
        var box = w.ParamsPanel.Children.OfType<TextBox>().ElementAt(1); // Fy
        box.Focus();
        box.SelectAll();
        Type(w, typed);
        Assert.Equal(typed, box.Text);
        Assert.Equal(-12.5, w.Settings.Fy, 9);
    }
}
