using Avalonia.Controls;
using Avalonia.Platform;

namespace Sopromat.App;

/// <summary>Значок программы для окон (заголовок, панель задач).</summary>
internal static class AppIcon
{
    private static WindowIcon? _icon;

    public static void Apply(Window w)
    {
        try
        {
            _icon ??= new WindowIcon(AssetLoader.Open(new Uri("avares://Sopromat/Assets/sopromat.ico")));
            w.Icon = _icon;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or FileNotFoundException) { /* без значка — не страшно */ }
    }
}
