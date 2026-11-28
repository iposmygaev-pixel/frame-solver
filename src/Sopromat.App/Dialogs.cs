using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Sopromat.App;

/// <summary>Простые модальные окна: вопрос, ввод строки, сообщение.</summary>
public static class Dialogs
{
    /// <summary>Возвращает номер нажатой кнопки или −1, если окно закрыто.</summary>
    public static async Task<int> Ask(Window owner, string title, string text, params string[] buttons)
    {
        int result = -1;
        var dlg = Make(title);
        var panel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 6 };
        for (int i = 0; i < buttons.Length; i++)
        {
            int k = i;
            var b = new Button { Content = buttons[i], MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = i == 0, IsCancel = i == buttons.Length - 1 };
            b.Click += (_, _) => { result = k; dlg.Close(); };
            panel.Children.Add(b);
        }
        dlg.Content = Body(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, panel);
        await dlg.ShowDialog(owner);
        return result;
    }

    public static async Task<string?> Prompt(Window owner, string title, string text, string initial)
    {
        string? result = null;
        var dlg = Make(title);
        var box = new TextBox { Text = initial };
        var ok = new Button { Content = "OK", MinWidth = 80, IsDefault = true, HorizontalContentAlignment = HorizontalAlignment.Center };
        var cancel = new Button { Content = "Отмена", MinWidth = 80, IsCancel = true, HorizontalContentAlignment = HorizontalAlignment.Center };
        ok.Click += (_, _) => { result = box.Text; dlg.Close(); };
        cancel.Click += (_, _) => dlg.Close();
        dlg.Content = Body(new StackPanel { Spacing = 6, Children = { new TextBlock { Text = text }, box } },
            new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 6, Children = { ok, cancel } });
        dlg.Opened += (_, _) => { box.Focus(); box.SelectAll(); };
        await dlg.ShowDialog(owner);
        return result;
    }

    public sealed record FormField(string Label, string Value);
    public sealed record FormChoice(string Label, string[] Options, int Index);
    public sealed record FormCheck(string Label, bool Value);
    public sealed record FormResult(string[] Values, int[] Choices, bool[] Checks);

    /// <summary>Форма параметров: числовые поля, выпадающие списки, флажки. null — отмена.</summary>
    public static async Task<FormResult?> Form(Window owner, string title, string? note,
        FormField[] fields, FormChoice[]? choices = null, FormCheck[]? checks = null)
    {
        choices ??= System.Array.Empty<FormChoice>();
        checks ??= System.Array.Empty<FormCheck>();
        FormResult? result = null;
        var dlg = Make(title);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,160"), RowSpacing = 6, ColumnSpacing = 10 };
        int row = 0;
        void Row(string label, Control editor)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var t = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(t, row); Grid.SetRow(editor, row); Grid.SetColumn(editor, 1);
            grid.Children.Add(t); grid.Children.Add(editor);
            row++;
        }
        var choiceBoxes = choices.Select(c => { var b = new ComboBox { ItemsSource = c.Options, SelectedIndex = c.Index, HorizontalAlignment = HorizontalAlignment.Stretch }; Row(c.Label, b); return b; }).ToList();
        var boxes = fields.Select(f => { var b = new TextBox { Text = f.Value }; Row(f.Label, b); return b; }).ToList();
        var checkBoxes = checks.Select(c =>
        {
            var b = new CheckBox { Content = c.Label, IsChecked = c.Value };
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Grid.SetRow(b, row); Grid.SetColumnSpan(b, 2);
            grid.Children.Add(b);
            row++;
            return b;
        }).ToList();

        var ok = new Button { Content = "OK", MinWidth = 80, IsDefault = true, HorizontalContentAlignment = HorizontalAlignment.Center };
        var cancel = new Button { Content = "Отмена", MinWidth = 80, IsCancel = true, HorizontalContentAlignment = HorizontalAlignment.Center };
        ok.Click += (_, _) =>
        {
            result = new FormResult(boxes.Select(b => b.Text ?? "").ToArray(), choiceBoxes.Select(b => b.SelectedIndex).ToArray(),
                checkBoxes.Select(b => b.IsChecked == true).ToArray());
            dlg.Close();
        };
        cancel.Click += (_, _) => dlg.Close();
        var body = new StackPanel { Spacing = 10 };
        if (note is not null) body.Children.Add(new TextBlock { Text = note, TextWrapping = TextWrapping.Wrap, MaxWidth = 420, Foreground = Palette.TextDim });
        body.Children.Add(grid);
        dlg.Content = Body(body, new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 6, Children = { ok, cancel } });
        dlg.Opened += (_, _) => { if (boxes.Count > 0) { boxes[0].Focus(); boxes[0].SelectAll(); } };
        await dlg.ShowDialog(owner);
        return result;
    }

    /// <summary>Выбор из списка; возвращает индекс или −1.</summary>
    public static async Task<int> Choose(Window owner, string title, string text, IReadOnlyList<string> items, int selected = 0)
    {
        int result = -1;
        var dlg = Make(title);
        dlg.SizeToContent = SizeToContent.Width;
        dlg.Height = Math.Min(560, 150 + 26 * items.Count);
        var list = new ListBox { ItemsSource = items, SelectedIndex = Math.Clamp(selected, -1, items.Count - 1), FontSize = 12 };
        var ok = new Button { Content = "Выбрать", MinWidth = 90, IsDefault = true, HorizontalContentAlignment = HorizontalAlignment.Center };
        var cancel = new Button { Content = "Отмена", MinWidth = 90, IsCancel = true, HorizontalContentAlignment = HorizontalAlignment.Center };
        ok.Click += (_, _) => { result = list.SelectedIndex; dlg.Close(); };
        cancel.Click += (_, _) => dlg.Close();
        list.DoubleTapped += (_, _) => { result = list.SelectedIndex; dlg.Close(); };
        var head = new TextBlock { Text = text, Margin = new Thickness(0, 0, 0, 6) };
        DockPanel.SetDock(head, Dock.Top);
        dlg.Content = Body(new DockPanel { Children = { head, list } },
            new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 6, Children = { ok, cancel } });
        await dlg.ShowDialog(owner);
        return result;
    }

    public static async Task Info(Window owner, string title, string text)
    {
        var dlg = Make(title);
        var ok = new Button { Content = "Закрыть", MinWidth = 90, IsDefault = true, IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right };
        ok.Click += (_, _) => dlg.Close();
        dlg.Content = Body(new SelectableTextBlock { Text = text, FontFamily = new FontFamily("Consolas,DejaVu Sans Mono,monospace"), FontSize = 12 }, ok);
        await dlg.ShowDialog(owner);
    }

    private static Window Make(string title) => new()
    {
        Title = title,
        SizeToContent = SizeToContent.WidthAndHeight,
        MinWidth = 360,
        MaxWidth = 900,
        CanResize = false,
        ShowInTaskbar = false,
        WindowStartupLocation = WindowStartupLocation.CenterOwner,
    };

    private static Control Body(Control content, Control buttons)
    {
        DockPanel.SetDock(buttons, Dock.Bottom);
        buttons.Margin = new Thickness(0, 12, 0, 0);
        return new DockPanel { Margin = new Thickness(14), Children = { buttons, content } };
    }
}
