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

    public static DataGrid Text(this DataGrid g, string header, string path, bool readOnly = false, double width = 76)
    {
        g.Columns.Add(new DataGridTextColumn
        {
            Header = header,
            // Значение записывается в модель только по окончании ввода (Enter, Tab, уход из ячейки).
            // При записи на каждое нажатие «2.» сразу превращалось в 2 и точка исчезала.
            Binding = new Binding(path)
            {
                Mode = readOnly ? BindingMode.OneWay : BindingMode.TwoWay,
                UpdateSourceTrigger = UpdateSourceTrigger.LostFocus,
            },
            IsReadOnly = readOnly,
            Width = new DataGridLength(width),
        });
        return g;
    }

    public static DataGrid Check(this DataGrid g, string header, string path, double width = 60)
    {
        g.Columns.Add(new DataGridCheckBoxColumn
        {
            Header = header,
            Binding = new Binding(path) { Mode = BindingMode.TwoWay },
            Width = new DataGridLength(width),
        });
        return g;
    }

    /// <summary>Колонка только для чтения с цветом текста из свойства строки.</summary>
    public static DataGrid ColoredText(this DataGrid g, string header, string path, string brushPath, double width = 100)
    {
        g.Columns.Add(new DataGridTemplateColumn
        {
            Header = header,
            Width = new DataGridLength(width),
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
            Width = new DataGridLength(width),
            CellTemplate = new FuncDataTemplate<object>((_, _) => new TextBlock
            {
                [!TextBlock.TextProperty] = new Binding(path),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Avalonia.Thickness(6, 0),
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
