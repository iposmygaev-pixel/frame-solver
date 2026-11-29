using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Sopromat.App.Machine;
using Xunit;

namespace Sopromat.App.Tests;

public class MachineUiTests
{

    [AvaloniaFact]
    public void MachineParts_AllTabsCalculate()
    {
        var w = new MachineWindow { Width = 1300, Height = 860 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(w.BoltResult);
        Assert.Equal("M12", w.BoltResult!.Thread.Name);       // 4 болта, сдвиг 8 кН, класс 8.8
        TestShots.Shot(w, "machine-bolts");

        w.Tabs.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(w.WeldResult);
        Assert.True(w.WeldResult!.Moment > 0);                 // сила с плечом даёт момент
        TestShots.Shot(w, "machine-welds");

        w.Tabs.SelectedIndex = 2;
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(w.SpringResult);
        Assert.Equal(0.004, w.SpringResult!.Spring.WireD, 12);
        TestShots.Shot(w, "machine-spring");

        w.Tabs.SelectedIndex = 3;
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(w.GearResult);
        Assert.True(w.GearResult!.Designed && w.GearResult.Ok);
        Assert.Equal(180, w.GearResult.Aw, 9);                 // T1 = 120 Н·м, u = 4, HB 280/250, прямозубая: наименьшее прошедшее проверку
        TestShots.Shot(w, "machine-gears");

        w.Tabs.SelectedIndex = 4;
        Dispatcher.UIThread.RunJobs();
        Assert.True(w.BevelResult is { Ok: true, Designed: true });
        TestShots.Shot(w, "machine-bevel");

        w.Tabs.SelectedIndex = 5;
        Dispatcher.UIThread.RunJobs();
        Assert.True(w.WormResult is { Ok: true, Designed: true });
        TestShots.Shot(w, "machine-worm");

        // Неверный ввод — сообщение, а не падение.
        w.BoltRows[0].X1 = "abc";
        w.Tabs.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
    }
}
