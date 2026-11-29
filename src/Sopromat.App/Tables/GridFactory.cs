using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;

namespace Sopromat.App.Tables;

/// <summary>Построение таблиц в коде — без объёмной разметки на каждую колонку.</summary>
public static class GridFactory
{
    public static DataGrid Grid(System.Collections.IEnumerable items, bool readOnly = false)
    {
        return new DataGrid
        {
            ItemsSource = items,
            AutoGenerateColumns = false,
            IsReadOnly = readOnly,
            SelectionMode = DataGridSelectionMode.Extended,
            HeadersVisibility = DataGridHeadersVisibility.Column,
            CanUserResizeColumns = true,
            RowHeight = 24,
        };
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
            Width = DataGridLength.Auto, MinWidth = width,
        });
        return g;
    }

    /// <summary>Колонка только для чтения с цветом текста из свойства строки.</summary>
    public static DataGrid ColoredText(this DataGrid g, string header, string path, string brushPath, double width = 100)
    {
        g.Columns.Add(new DataGridTemplateColumn
        {
            Header = header,
            Width = DataGridLength.Auto, MinWidth = width,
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
            Width = DataGridLength.Auto, MinWidth = width,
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
