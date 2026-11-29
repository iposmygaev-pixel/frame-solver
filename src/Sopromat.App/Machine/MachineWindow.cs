using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Sopromat.App.Tables;
using Sopromat.Core.Machine;
using static Sopromat.App.Editor.Units;

namespace Sopromat.App.Machine;

/// <summary>Строка таблицы координат (болт или шов), мм.</summary>
public sealed class CoordRow : INotifyPropertyChanged
{
    private readonly Action _changed;
    private string _x1 = "0", _y1 = "0", _x2 = "0", _y2 = "0", _k = "6";
    public CoordRow(Action changed, double x1, double y1, double x2 = 0, double y2 = 0, double k = 6)
    {
        _changed = changed;
        _x1 = N(x1); _y1 = N(y1); _x2 = N(x2); _y2 = N(y2); _k = N(k);
    }
    private static string N(double v) => v.ToString("0.###", Culture);
    public int No { get; set; }
    public string X1 { get => _x1; set { _x1 = value; _changed(); } }
    public string Y1 { get => _y1; set { _y1 = value; _changed(); } }
    public string X2 { get => _x2; set { _x2 = value; _changed(); } }
    public string Y2 { get => _y2; set { _y2 = value; _changed(); } }
    public string K { get => _k; set { _k = value; _changed(); } }
    public event PropertyChangedEventHandler? PropertyChanged;
    public void Renumber(int i) { No = i; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(No))); }

    public bool TryPoint(out (double x, double y) p)
    {
        p = default;
        if (!TryParse(_x1, out double x) || !TryParse(_y1, out double y)) return false;
        p = (x, y);
        return true;
    }

    public bool TryLine(out (double x1, double y1, double x2, double y2, double k) l)
    {
        l = default;
        if (!TryParse(_x1, out double a) || !TryParse(_y1, out double b) || !TryParse(_x2, out double c) ||
            !TryParse(_y2, out double d) || !TryParse(_k, out double k)) return false;
        l = (a, b, c, d, k);
        return true;
    }
}

/// <summary>
/// Модуль «Детали машин»: резьбовые соединения (группа болтов), сварные швы, пружины сжатия, зубчатые передачи.
/// Ввод — в мм, Н, Н·м, МПа; пересчёт — сразу при изменении любого значения.
/// </summary>
public sealed partial class MachineWindow : Window
{
    private const double mm = 1e-3, MPa = 1e6;
    internal TabControl Tabs { get; } = new() { Classes = { "ribbon" } };
    private readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };

    public MachineWindow()
    {
        Title = "Детали машин — Sopromat";
        Width = 1300; Height = 860; MinWidth = 900; MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        AppIcon.Apply(this);
        Tabs.ItemsSource = new[]
        {
            new TabItem { Header = "Резьбовое соединение", Content = BoltsPage() },
            new TabItem { Header = "Сварное соединение", Content = WeldsPage() },
            new TabItem { Header = "Пружина сжатия", Content = SpringPage() },
            new TabItem { Header = "Цилиндрическая передача", Content = GearsPage() },
            new TabItem { Header = "Коническая передача", Content = BevelPage() },
            new TabItem { Header = "Червячная передача", Content = WormPage() },
        };
        var status = new Border { Child = _status, Padding = new Thickness(8, 3), BorderThickness = new Thickness(0, 1, 0, 0), MinHeight = 24 };
        DockPanel.SetDock(status, Dock.Bottom);
        Content = new DockPanel { Children = { status, Tabs } };
        Tabs.SelectionChanged += (_, _) => Recalc();
        Recalc();
    }

    // ================= Общие построители =================

    private readonly List<Action> _recalcs = new();
    private void Recalc() { foreach (var r in _recalcs) r(); }
    private int _selectedTab => Tabs.SelectedIndex < 0 ? 0 : Tabs.SelectedIndex;

    private static TextBlock Caption(string t) => new() { Text = t, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 2) };

    /// <summary>Поле ввода с подписью и единицей; любое изменение — пересчёт.</summary>
    private TextBox Field(Panel p, string label, string value, string unit = "")
    {
        var box = new TextBox { Text = value, Width = 90 };
        box.TextChanged += (_, _) => Recalc();
        p.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 1),
            Children =
            {
                new TextBlock { Text = label, Width = 210, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap },
                box, new TextBlock { Text = unit, Foreground = Palette.TextDim, VerticalAlignment = VerticalAlignment.Center },
            },
        });
        return box;
    }

    private ComboBox Choice(Panel p, string label, string[] items, int index = 0)
    {
        var box = new ComboBox { ItemsSource = items, SelectedIndex = index, Width = 220 };
        box.SelectionChanged += (_, _) => Recalc();
        p.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 1),
            Children = { new TextBlock { Text = label, Width = 210, VerticalAlignment = VerticalAlignment.Center }, box },
        });
        return box;
    }

    private static double V(TextBox b, double scale = 1) =>
        TryParse(b.Text, out double v) ? v * scale : throw new FormatException($"неверное число «{b.Text}»");

    private static Button Btn(string text, Action a)
    {
        var b = new Button { Content = text, Padding = new Thickness(8, 2), Margin = new Thickness(0, 0, 4, 4) };
        b.Click += (_, _) => a();
        return b;
    }

    /// <summary>Страница: слева ввод (с прокруткой), справа — эскиз и результаты.</summary>
    private static Control Page(Control inputs, Control? sketch, Control results)
    {
        var left = new ScrollViewer { Content = inputs, Padding = new Thickness(10, 6), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var right = new Grid { RowDefinitions = new RowDefinitions(sketch is null ? "*" : "300,*") };
        if (sketch is not null) right.Children.Add(new Border { Child = sketch, BorderThickness = new Thickness(1), BorderBrush = Palette.Separator, Margin = new Thickness(6) });
        var res = new ScrollViewer { Content = results, Padding = new Thickness(10, 6) };
        Grid.SetRow(res, sketch is null ? 0 : 1);
        right.Children.Add(res);
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("440,*") };
        g.Children.Add(left);
        Grid.SetColumn(right, 1);
        g.Children.Add(right);
        return g;
    }

    /// <summary>Вывести результаты: строки (✗ — красным) и таблица.</summary>
    private static void Show(StackPanel to, IEnumerable<string> lines, DataGrid? grid = null)
    {
        to.Children.Clear();
        foreach (var l in lines)
            to.Children.Add(new TextBlock
            {
                Text = l, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1),
                Foreground = l.StartsWith('✗') ? Palette.Error : l.StartsWith('✓') ? Palette.Ok : Palette.Text,
                FontWeight = l.StartsWith('✓') || l.StartsWith('✗') ? FontWeight.SemiBold : FontWeight.Normal,
            });
        if (grid is not null) to.Children.Add(grid);
    }

    private void Status(string text, bool error)
    {
        _status.Text = text;
        _status.Foreground = error ? Palette.Error : Palette.Ok;
    }

    private async Task SaveReport(string title, string caption, IReadOnlyList<ReportBlock> blocks)
    {
        var (ok, stamp) = await Report.ReportOptions.AskAsync(this, title);
        if (!ok) return;
        var f = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Отчёт PDF", DefaultExtension = "pdf", SuggestedFileName = title + ".pdf",
            FileTypeChoices = new[] { new FilePickerFileType("PDF") { Patterns = new[] { "*.pdf" } } },
        });
        if (f?.TryGetLocalPath() is not { } path) return;
        try
        {
            using (var s = File.Create(path)) MachineReport.Write(s, title, caption, blocks, stamp);
            Status("Отчёт сохранён: " + path, false);
        }
        catch (Exception ex) { Status("Не удалось сохранить отчёт: " + ex.Message, true); }
    }

    private static string F(double v, string fmt = "0.#") => double.IsFinite(v) ? v.ToString(fmt, Culture) : "∞";
}
