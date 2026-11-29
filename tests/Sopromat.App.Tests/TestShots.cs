using Avalonia.Controls;
using Avalonia.Threading;

namespace Sopromat.App.Tests;

/// <summary>Скриншоты окон в каталог из переменной SOPROMAT_SCREENSHOTS (если она задана) — для просмотра интерфейса.</summary>
internal static class TestShots
{
    public static string? Directory => Environment.GetEnvironmentVariable("SOPROMAT_SCREENSHOTS") is { Length: > 0 } d ? d : null;

    public static void Shot(Window w, string name)
    {
        Dispatcher.UIThread.RunJobs();
        var frame = Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w);
        if (frame is null || Directory is not { } dir) return;
        System.IO.Directory.CreateDirectory(dir);
        frame.Save(Path.Combine(dir, name + ".png"));
    }
}
