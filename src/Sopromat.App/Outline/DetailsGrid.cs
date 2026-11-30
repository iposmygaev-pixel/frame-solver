using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;

namespace Sopromat.App.Outline;

/// <summary>
/// Панель «Подробности» в стиле Ansys Mechanical: категории (⊟ Область, ⊟ Определение…) и строки «свойство — значение»
/// с сеткой. Значения правятся прямо в ячейке: Enter или уход фокуса — применить. Незаданное обязательное
/// значение подсвечено жёлтым, ошибка — красным.
/// </summary>
public sealed class DetailsGrid
{
    private static readonly IBrush LabelBack = new SolidColorBrush(Color.FromRgb(46, 50, 56));
    private static readonly IBrush ValueBack = new SolidColorBrush(Color.FromRgb(39, 42, 47));
    private static readonly IBrush CategoryBack = new SolidColorBrush(Color.FromRgb(58, 64, 72));
    private static readonly IBrush Line = new SolidColorBrush(Color.FromRgb(27, 30, 34));
    private static readonly IBrush MissingBack = new SolidColorBrush(Color.FromRgb(110, 96, 30));
    private static readonly IBrush ErrorBack = new SolidColorBrush(Color.FromRgb(110, 40, 40));

    private readonly StackPanel _root = new();
    private StackPanel _rows;

    public DetailsGrid() => _rows = _root;

    public Control Root => _root;

    /// <summary>Доля ширины под названия свойств.</summary>
    public double LabelShare { get; init; } = 0.47;

    /// <summary>Категория со сворачиванием по щелчку.</summary>
    public DetailsGrid Category(string title)
    {
        var rows = new StackPanel();
        var glyph = new TextBlock { Text = "⊟", Width = 14, Foreground = Palette.TextDim, VerticalAlignment = VerticalAlignment.Center };
        var head = new Border
        {
            Background = CategoryBack, BorderBrush = Line, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(3, 0),
            MinHeight = 20, Cursor = new Cursor(StandardCursorType.Hand),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children = { glyph, new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center } },
            },
        };
        head.PointerPressed += (_, _) =>
        {
            rows.IsVisible = !rows.IsVisible;
            glyph.Text = rows.IsVisible ? "⊟" : "⊞";
        };
        _root.Children.Add(head);
        _root.Children.Add(rows);
        _rows = rows;
        return this;
    }

    private void Row(string label, Control value, IBrush? labelBack = null, string? tip = null)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions($"{LabelShare}*,{1 - LabelShare}*"), MinHeight = 21 };
        var l = new Border
        {
            Background = labelBack ?? LabelBack, BorderBrush = Line, BorderThickness = new Thickness(0, 0, 1, 1), Padding = new Thickness(18, 0, 4, 0),
            Child = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis },
        };
        ToolTip.SetTip(l, tip ?? label);
        var v = new Border { Background = ValueBack, BorderBrush = Line, BorderThickness = new Thickness(0, 0, 0, 1), Child = value };
        Grid.SetColumn(v, 1);
        g.Children.Add(l); g.Children.Add(v);
        _rows.Children.Add(g);
    }

    /// <summary>Значение только для чтения.</summary>
    public DetailsGrid Info(string label, string value, bool error = false)
    {
        Row(label, new TextBlock
        {
            Text = value, Margin = new Thickness(4, 2), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap,
            Foreground = error ? Palette.Error : Palette.Text,
        }, error ? ErrorBack : null);
        return this;
    }

    /// <summary>Поле ввода; commit вызывается по Enter или при уходе фокуса, если текст изменился.</summary>
    public TextBox Field(string label, string value, Action<string> commit, bool missing = false, string? tip = null)
    {
        var box = new TextBox
        {
            Text = value, BorderThickness = new Thickness(0), Background = Brushes.Transparent, MinHeight = 20,
            Padding = new Thickness(4, 1), VerticalContentAlignment = VerticalAlignment.Center,
        };
        string last = value;
        void Commit()
        {
            if (box.Text == last) return;
            last = box.Text ?? "";
            commit(last);
        }
        box.LostFocus += (_, _) => Commit();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { Commit(); e.Handled = true; }
            else if (e.Key == Key.Escape) { box.Text = last; e.Handled = true; }
        };
        Row(label, box, missing ? MissingBack : null, tip);
        return box;
    }

    /// <summary>Выпадающий список.</summary>
    /// <summary>
    /// Числовое поле: показывает <paramref name="si"/>/<paramref name="scale"/>, при вводе разбирает число, проверяет
    /// (<paramref name="check"/> возвращает текст ошибки или null) и передаёт значение в СИ в <paramref name="apply"/>.
    /// Ошибка ввода — в <paramref name="error"/> (окно показывает её и перерисовывает «Подробности»).
    /// <paramref name="emptyMeans"/> — пустое поле допустимо и означает 0 («подобрать» и т. п.).
    /// </summary>
    public TextBox Number(string label, double si, double scale, Func<double, string?> check, Action<double> apply, Action<string> error,
        bool missing = false, string? tip = null, string? emptyMeans = null, string format = "0.####")
    {
        string shown = emptyMeans is not null && si == 0 ? "" : (si / scale).ToString(format, Editor.Units.Culture);
        return Field(label, shown, text =>
        {
            double v;
            if (emptyMeans is not null && string.IsNullOrWhiteSpace(text)) v = 0;
            else if (!Editor.Units.TryParse(text, out v)) { error($"«{label}»: неверное число «{text}»."); return; }
            double x = v * scale;
            if (check(x) is { } err) { error($"«{label}»: {err}"); return; }
            apply(x);
        }, missing, tip ?? (emptyMeans is null ? null : "Пусто — " + emptyMeans));
    }

    public ComboBox Choice(string label, IReadOnlyList<string> items, int index, Action<int> set)
    {
        var box = new ComboBox
        {
            ItemsSource = items, SelectedIndex = index, HorizontalAlignment = HorizontalAlignment.Stretch,
            BorderThickness = new Thickness(0), Background = Brushes.Transparent, MinHeight = 20, Padding = new Thickness(4, 0),
        };
        box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0 && box.SelectedIndex != index) set(box.SelectedIndex); };
        Row(label, box);
        return box;
    }

    /// <summary>Да/нет — как в Ansys, выпадающим списком.</summary>
    public ComboBox YesNo(string label, bool value, Action<bool> set) =>
        Choice(label, new[] { "Нет", "Да" }, value ? 1 : 0, i => set(i == 1));

    /// <summary>Кнопки действий под таблицей свойств.</summary>
    public DetailsGrid Actions(params (string text, Action action)[] buttons)
    {
        var w = new WrapPanel { Margin = new Thickness(4, 4, 4, 2) };
        foreach (var (text, action) in buttons)
        {
            var b = new Button { Content = text, Padding = new Thickness(8, 1), Margin = new Thickness(0, 0, 4, 4), FontSize = 12 };
            b.Click += (_, _) => action();
            w.Children.Add(b);
        }
        _rows.Children.Add(w);
        return this;
    }

    /// <summary>Пояснение мелким текстом.</summary>
    public DetailsGrid Note(string text, bool error = false)
    {
        _rows.Children.Add(new TextBlock
        {
            Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6, 4), FontSize = 11.5,
            Foreground = error ? Palette.Error : Palette.TextDim,
        });
        return this;
    }

    /// <summary>Все тексты панели (для тестов).</summary>
    public static IEnumerable<string> Texts(Control root) => root.GetLogicalDescendants().Select(c => c switch
    {
        TextBlock t => t.Text ?? "", TextBox b => b.Text ?? "", ComboBox c2 => c2.SelectedItem as string ?? "", _ => "",
    }).Where(t => t.Length > 0);
}
