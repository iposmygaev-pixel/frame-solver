using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Sopromat.App.Editor;

namespace Sopromat.App;

/// <summary>
/// Построители ленты в стиле офисных приложений: вкладки, группы с подписью внизу, крупные кнопки с иконкой.
/// Общие для главного окна и модуля «Вал».
/// </summary>
internal static class RibbonKit
{
    /// <summary>Модификатор команд: Ctrl на Windows/Linux, ⌘ (Cmd) на macOS.</summary>
    public static KeyModifiers CommandModifier =>
        Application.Current?.PlatformSettings?.HotkeyConfiguration.CommandModifiers ?? KeyModifiers.Control;


    /// <summary>Вкладка ленты; tag — шаг работы, который она открывает (таблицы и вид), или null.</summary>
    public static TabItem Tab(string header, object? tag, params Control[] groups)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var g in groups) panel.Children.Add(g);
        return new TabItem { Header = header, Content = panel, Tag = tag };
    }

    public static Control Group(string caption, params Control[] items)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(3, 3, 3, 0) };
        foreach (var i in items) row.Children.Add(i);
        var text = new TextBlock { Text = caption, Classes = { "ribbon-caption" } };
        Grid.SetRow(text, 1);
        return new Border
        {
            Classes = { "ribbon-group" },
            Child = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), Children = { row, text } },
        };
    }

    public static object ButtonContent(string text, IconLayer[] icon) => new StackPanel
    {
        Spacing = 2,
        Children =
        {
            Center(Icons.Make(icon, 28)),
            new TextBlock { Text = text, Classes = { "ribbon-label" } },
        },
    };

    public static Control Center(Control c)
    {
        c.HorizontalAlignment = HorizontalAlignment.Center;
        return c;
    }

    /// <summary>Подсказка с клавишей; на macOS вместо Ctrl показывается ⌘.</summary>
    public static string Tip(string text, string? shortcut)
    {
        if (shortcut is null) return text;
        if (CommandModifier == KeyModifiers.Meta) shortcut = shortcut.Replace("Ctrl+", "⌘").Replace("Shift+", "⇧");
        return $"{text} ({shortcut})";
    }

    public static Button Large(string text, IconLayer[] icon, Action action, string? shortcut = null, string? tip = null)
    {
        var b = new Button { Content = ButtonContent(text, icon), Classes = { "ribbon" } };
        ToolTip.SetTip(b, Tip(tip ?? text, shortcut));
        b.Click += (_, _) => action();
        return b;
    }

}
