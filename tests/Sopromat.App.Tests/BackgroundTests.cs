using System.Diagnostics;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Sopromat.App.Editor;
using Sopromat.Core.Model;
using Sopromat.Core.Results;
using Sopromat.Project;
using Xunit;

namespace Sopromat.App.Tests;

/// <summary>Фоновый расчёт больших моделей и история изменений в документе.</summary>
public class BackgroundTests
{
    private static void WaitForCalculation(EditorDocument doc)
    {
        var sw = Stopwatch.StartNew();
        while (doc.IsCalculating && sw.ElapsedMilliseconds < 20000)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
        Assert.False(doc.IsCalculating, "Фоновый расчёт не завершился");
    }

    [AvaloniaFact]
    public void BackgroundCalculation_DeliversResultsLater()
    {
        var w = new MainWindow { Width = 1400, Height = 860 };
        w.Show();
        var doc = w.Document;
        doc.BackgroundThresholdDof = 0;            // любой размер — в фон
        doc.LoadModel(Examples.PortalFrame());

        Assert.True(doc.IsCalculating);
        Assert.Null(doc.Result);
        Dispatcher.UIThread.RunJobs();             // интерфейс работает во время расчёта
        WaitForCalculation(doc);

        Assert.NotNull(doc.Result);
        Assert.Equal(3, doc.Strength.Count);
        Assert.Equal(3, doc.SummaryFor(doc.ActiveResult!).Count);
    }

    [AvaloniaFact]
    public void StaleResult_IsDiscarded()
    {
        var w = new MainWindow { Width = 1400, Height = 860 };
        w.Show();
        var doc = w.Document;
        doc.BackgroundThresholdDof = 0;
        doc.LoadModel(Examples.ContinuousBeam());
        // Сразу, не дожидаясь первого расчёта, меняем нагрузку: применён должен быть только расчёт новой модели.
        doc.Edit(m => m.LoadCases[1].Loads.Clear());
        WaitForCalculation(doc);
        var live = doc.Result!.LoadCases.Single(c => c.Id == 2);
        Assert.All(live.Reactions, r => Assert.True(Math.Abs(r.Ry) < 1e-6));
    }

    [AvaloniaFact]
    public void History_UndoRedoThroughDocument()
    {
        var w = new MainWindow { Width = 1400, Height = 860 };
        w.Show();
        var doc = w.Document;
        doc.LoadModel(Examples.Truss());
        var states = new List<string> { ProjectFile.Serialize(doc.Model) };
        doc.Edit(m => m.Nodes[3].Y += 0.5); states.Add(ProjectFile.Serialize(doc.Model));
        doc.Edit(m => m.Bars.RemoveAt(4)); states.Add(ProjectFile.Serialize(doc.Model));
        doc.Edit(m => m.Design.SafetyFactor = 2); states.Add(ProjectFile.Serialize(doc.Model));
        doc.Edit(_ => { });                         // пустая правка не создаёт шаг
        for (int i = states.Count - 2; i >= 0; i--) { doc.Undo(); Assert.Equal(states[i], ProjectFile.Serialize(doc.Model)); }
        Assert.False(doc.CanUndo);
        for (int i = 1; i < states.Count; i++) { doc.Redo(); Assert.Equal(states[i], ProjectFile.Serialize(doc.Model)); }
        // Без стержня 5 ферма изменяема — вместо результата сообщение; после отмены расчёт снова есть.
        Assert.Null(doc.Result);
        Assert.Contains("изменяема", doc.Error);
        doc.Undo(); doc.Undo();
        Assert.NotNull(doc.Result);
    }
}
