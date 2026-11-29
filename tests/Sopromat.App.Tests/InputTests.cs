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

/// <summary>Разбор чисел и формул сочетаний: то, что инженер реально набирает или копирует.</summary>
public class ParsingTests
{
    [Theory]
    [InlineData("12.5", 12.5)]
    [InlineData("12,5", 12.5)]
    [InlineData(" 7 ", 7)]
    [InlineData("1 000", 1000)]
    [InlineData("1 000,5", 1000.5)]
    [InlineData("−5", -5)]
    [InlineData("–5,25", -5.25)]
    [InlineData("1e3", 1000)]
    [InlineData("2.5E-3", 0.0025)]
    [InlineData("+3", 3)]
    [InlineData("-0", 0)]
    [InlineData(".5", 0.5)]
    public void Number_IsParsed(string text, double expected)
    {
        Assert.True(Units.TryParse(text, out double v), text);
        Assert.Equal(expected, v, 12);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("abc")]
    [InlineData("1..2")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("1e400")]
    [InlineData("12 кН")]
    [InlineData("1,2,3")]
    public void Garbage_IsRejected(string? text) => Assert.False(Units.TryParse(text, out _), text ?? "null");

    [Theory]
    [InlineData("1.1*1 + 1.2*2", new[] { 1, 2 }, new[] { 1.1, 1.2 })]
    [InlineData("1,1*1+1,2*2", new[] { 1, 2 }, new[] { 1.1, 1.2 })]
    [InlineData("2", new[] { 2 }, new[] { 1.0 })]
    [InlineData("1 + 2 + 3", new[] { 1, 2, 3 }, new[] { 1.0, 1.0, 1.0 })]
    [InlineData("1.1*1 - 0.9*2", new[] { 1, 2 }, new[] { 1.1, -0.9 })]
    [InlineData("1.1*1 − 0.9*2", new[] { 1, 2 }, new[] { 1.1, -0.9 })]
    [InlineData("-1*3", new[] { 3 }, new[] { -1.0 })]
    [InlineData("1.2×1 + 0.9·2", new[] { 1, 2 }, new[] { 1.2, 0.9 })]
    [InlineData("1e-1*1", new[] { 1 }, new[] { 0.1 })]
    [InlineData("1*1 + 0.5*1", new[] { 1 }, new[] { 1.5 })]
    [InlineData("1.35 * 1 + 1.5 * 2", new[] { 1, 2 }, new[] { 1.35, 1.5 })]
    public void Formula_IsParsed(string text, int[] ids, double[] factors)
    {
        var terms = Sopromat.App.Tables.CombinationRow.ParseFormula(text);
        Assert.NotNull(terms);
        Assert.Equal(ids, terms!.Select(t => t.LoadCaseId));
        Assert.Equal(factors, terms.Select(t => Math.Round(t.Factor, 12)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("+")]
    [InlineData("1.1*")]
    [InlineData("*2")]
    [InlineData("1.1*1.5")]
    [InlineData("a*1")]
    [InlineData("1.1*0")]
    [InlineData("1*1*2")]
    [InlineData("1.1*Снег")]
    public void BadFormula_IsRejected(string text) => Assert.Null(Sopromat.App.Tables.CombinationRow.ParseFormula(text));
}
