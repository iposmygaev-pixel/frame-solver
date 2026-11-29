using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;

namespace Sopromat.App.Tables;

/// <summary>Построение таблиц в коде — без объёмной разметки на каждую колонку.</summary>
public static class GridFactory
{
    public static DataGrid Grid(System.Collections.IEnumerable items, bool readOnly = false)
    {
        var g = new DataGrid
        {
            ItemsSource = items,
            AutoGenerateColumns = false,
            IsReadOnly = readOnly,
            SelectionMode = DataGridSelectionMode.Extended,
            HeadersVisibility = DataGridHeadersVisibility.Column,
            CanUserResizeColumns = true,
            RowHeight = 24,
        };
        // Копирование в Excel: Ctrl+C (⌘C) — выделенные строки, меню — вся таблица.
        g.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.C && e.KeyModifiers.HasFlag(RibbonKit.CommandModifier) && !(g.IsReadOnly == false && IsEditing(g)))
            {
                _ = CopyAsync(g, all: false);
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
        var copySel = new MenuItem { Header = "Копировать выделенные строки (Ctrl+C)" };
        copySel.Click += (_, _) => _ = CopyAsync(g, all: false);
        var copyAll = new MenuItem { Header = "Копировать всю таблицу" };
        copyAll.Click += (_, _) => _ = CopyAsync(g, all: true);
        g.ContextMenu = new ContextMenu { ItemsSource = new[] { copySel, copyAll } };
        return g;
    }

    private static bool IsEditing(DataGrid g) =>
        TopLevel.GetTopLevel(g)?.FocusManager?.GetFocusedElement() is TextBox;

    /// <summary>
    /// Таблица как текст для Excel: заголовок и строки через табуляцию, десятичная запятая
    /// (русская локаль Excel), без строк — вся таблица.
    /// </summary>
    public static string ToClipboardText(DataGrid g, bool all)
    {
        var columns = g.Columns.Where(c => c.IsVisible && c.Tag is string).OrderBy(c => c.DisplayIndex).ToList();
        var items = (all || g.SelectedItems.Count == 0 ? g.ItemsSource.Cast<object>() : g.SelectedItems.Cast<object>()).ToList();
        var sb = new System.Text.StringBuilder();
        sb.AppendLine(string.Join("\t", columns.Select(c => c.Header?.ToString() ?? "")));
        foreach (var item in items)
            sb.AppendLine(string.Join("\t", columns.Select(c => Cell(item, (string)c.Tag!))));
        return sb.ToString();
    }

    private static string Cell(object item, string path)
    {
        var v = item.GetType().GetProperty(path)?.GetValue(item);
        string s = v switch { bool b => b ? "да" : "", null => "", _ => v.ToString() ?? "" };
        // Число — с десятичной запятой, иначе Excel с русской локалью примет «12.5» за дату.
        return System.Text.RegularExpressions.Regex.IsMatch(s, @"^[-−]?\d+(\.\d+)?([eE][-+]?\d+)?$") ? s.Replace('.', ',').Replace('−', '-') : s;
    }

    private static async Task CopyAsync(DataGrid g, bool all)
    {
        if (TopLevel.GetTopLevel(g)?.Clipboard is { } clip) await clip.SetTextAsync(ToClipboardText(g, all));
    }

    /// <summary>Колонки, заголовки которых содержат единицы ({L}, {F}…), — обновляются при смене системы единиц.</summary>
    private static readonly List<(WeakReference<DataGridColumn> column, string template)> Templated = new();

    private static string Header(DataGridColumn column, string header)
    {
        if (header.Contains('{')) Templated.Add((new WeakReference<DataGridColumn>(column), header));
        return Editor.Units.Format(header);
    }

    /// <summary>Перерисовать заголовки с единицами по текущей системе единиц.</summary>
    public static void RefreshUnitHeaders()
    {
        Templated.RemoveAll(t => !t.column.TryGetTarget(out _));
        foreach (var (weak, template) in Templated)
            if (weak.TryGetTarget(out var c)) c.Header = Editor.Units.Format(template);
    }

    public static DataGrid Text(this DataGrid g, string header, string path, bool readOnly = false, double width = 76)
    {
        var column = new DataGridTextColumn();
        g.Columns.Add(column);
        column.Header = Header(column, header);
        Configure(column, path, readOnly, width);
        return g;
    }

    private static void Configure(DataGridTextColumn column, string path, bool readOnly, double width)
    {
        column.Binding = new Binding(path)
        {
            Mode = readOnly ? BindingMode.OneWay : BindingMode.TwoWay,
            UpdateSourceTrigger = UpdateSourceTrigger.LostFocus,
        };
        column.IsReadOnly = readOnly;
        column.Tag = path;
        Size(column, width);
    }

    /// <summary>
    /// Ширина по содержимому (заголовок и значения не обрезаются), но не меньше заданной —
    /// чтобы колонки не «прыгали» на пустой таблице.
    /// </summary>
    private static void Size(DataGridColumn column, double minWidth)
    {
        column.Width = DataGridLength.Auto;
        column.MinWidth = minWidth;
    }

    public static DataGrid Check(this DataGrid g, string header, string path, double width = 60)
    {
        g.Columns.Add(new DataGridCheckBoxColumn
        {
            Header = header,
            Binding = new Binding(path) { Mode = BindingMode.TwoWay },
            Width = DataGridLength.Auto, MinWidth = width, Tag = path,
        });
        return g;
    }

    /// <summary>Колонка только для чтения с цветом текста из свойства строки.</summary>
    public static DataGrid ColoredText(this DataGrid g, string header, string path, string brushPath, double width = 100)
    {
        g.Columns.Add(new DataGridTemplateColumn
        {
            Header = header,
            Width = DataGridLength.Auto, MinWidth = width, Tag = path,
            CellTemplate = new FuncDataTemplate<object>((_, _) => new TextBlock
            {
                [!TextBlock.TextProperty] = new Binding(path),
                [!TextBlock.ForegroundProperty] = new Binding(brushPath),
                VerticalAlignment = VerticalAlignment.Center,
                FontWeight = Avalonia.Media.FontWeight.SemiBold,
                Margin = new Avalonia.Thickness(5, 0),
            }),
        });
        return g;
    }

    /// <summary>Колонка с выпадающим списком. items вычисляются при каждом начале редактирования.</summary>
    public static DataGrid Combo(this DataGrid g, string header, string path, Func<IEnumerable<string>> items, double width = 150)
    {
        g.Columns.Add(new DataGridTemplateColumn
        {
            Header = header,
            Width = DataGridLength.Auto, MinWidth = width, Tag = path,
            CellTemplate = new FuncDataTemplate<object>((_, _) => new TextBlock
            {
                [!TextBlock.TextProperty] = new Binding(path),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Avalonia.Thickness(5, 0),
            }),
            CellEditingTemplate = new FuncDataTemplate<object>((_, _) => new ComboBox
            {
                ItemsSource = items().ToList(),
                [!Avalonia.Controls.Primitives.SelectingItemsControl.SelectedItemProperty] = new Binding(path) { Mode = BindingMode.TwoWay },
                HorizontalAlignment = HorizontalAlignment.Stretch,
            }),
        });
        return g;
    }

    /// <summary>
    /// Обновляет коллекцию строк: если набор объектов тот же — только перечитывает значения
    /// (сохраняются выделение и прокрутка), иначе пересоздаёт строки.
    /// </summary>
    public static void Sync<TRow>(ObservableCollection<TRow> rows, IReadOnlyList<TRow> fresh) where TRow : RowBase
    {
        if (rows.Select(r => r.Key).SequenceEqual(fresh.Select(r => r.Key)))
        {
            foreach (var r in rows) r.Refresh();
            return;
        }
        rows.Clear();
        foreach (var r in fresh) rows.Add(r);
    }

    public static void Replace<T>(ObservableCollection<T> rows, IEnumerable<T> fresh)
    {
        rows.Clear();
        foreach (var r in fresh) rows.Add(r);
    }
}
