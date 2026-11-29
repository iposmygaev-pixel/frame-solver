using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;

namespace Sopromat.App.Outline;

/// <summary>Состояние пункта дерева — значок поверх иконки, как в Ansys Mechanical.</summary>
public enum OutlineStatus
{
    None,
    /// <summary>Зелёная галочка: определено, посчитано.</summary>
    Ok,
    /// <summary>Жёлтая молния: требует расчёта / идёт расчёт.</summary>
    Pending,
    /// <summary>Синий вопрос: не хватает данных.</summary>
    Undefined,
    /// <summary>Жёлтый восклицательный знак: замечание.</summary>
    Warning,
    /// <summary>Красный крест: ошибка.</summary>
    Error,
}

/// <summary>Пункт дерева: ключ, текст, иконка 16 px, состояние, дочерние пункты.</summary>
public sealed record OutlineNode(string Key, string Text, IconLayer[] Icon, IReadOnlyList<OutlineNode>? Children = null,
    OutlineStatus Status = OutlineStatus.None, bool Bold = false, bool Expanded = false, string? Tip = null);

/// <summary>
/// Дерево в стиле Ansys Mechanical (Outline) поверх обычного <see cref="TreeView"/>: компактные строки, ⊞/⊟,
/// иконки с наложенным состоянием. Пункты переиспользуются по ключу — раскрытые ветки и выделение сохраняются.
/// Клавиши: Enter — <see cref="Activated"/>, Delete — <see cref="DeleteRequested"/>, F2 — <see cref="RenameRequested"/>.
/// </summary>
public sealed class OutlineTree
{
    private readonly Dictionary<string, TreeViewItem> _items = new();
    private readonly Dictionary<string, OutlineNode> _shown = new();
    private int _silent;

    public OutlineTree(TreeView tree)
    {
        Tree = tree;
        tree.Classes.Add("outline");
        tree.SelectionChanged += (_, _) =>
        {
            if (_silent > 0 || SelectedKey is not { } k) return;
            Selected?.Invoke(k);
        };
        tree.DoubleTapped += (_, e) =>
        {
            if (SelectedKey is { } k && (e.Source as Visual)?.FindLogicalAncestorOfType<TreeViewItem>(true) is not null)
            {
                Activated?.Invoke(k);
                e.Handled = true;
            }
        };
        tree.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (SelectedKey is not { } k) return;
            switch (e.Key)
            {
                case Key.Enter: Activated?.Invoke(k); e.Handled = true; break;
                case Key.Delete: DeleteRequested?.Invoke(k); e.Handled = true; break;
                case Key.F2: RenameRequested?.Invoke(k); e.Handled = true; break;
            }
        }, RoutingStrategies.Tunnel);
        var menu = new ContextMenu();
        menu.Opening += (_, e) =>
        {
            var items = SelectedKey is { } k && MenuFor is { } f ? f(k).ToList() : new List<object>();
            menu.ItemsSource = items;
            if (items.Count == 0) e.Cancel = true;
        };
        tree.ContextMenu = menu;
        // Правая кнопка сначала выделяет пункт под курсором (как в Ansys), затем открывает меню.
        tree.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (!e.GetCurrentPoint(tree).Properties.IsRightButtonPressed) return;
            if ((e.Source as Visual)?.FindLogicalAncestorOfType<TreeViewItem>(true) is { } item) tree.SelectedItem = item;
        }, RoutingStrategies.Tunnel);
    }

    public TreeView Tree { get; }

    /// <summary>Выбран пункт (не вызывается при <see cref="Select(string?, bool)"/> с silent).</summary>
    public event Action<string>? Selected;
    /// <summary>Двойной щелчок или Enter.</summary>
    public event Action<string>? Activated;
    public event Action<string>? DeleteRequested;
    public event Action<string>? RenameRequested;
    /// <summary>Пункты контекстного меню для ключа (MenuItem, Separator).</summary>
    public Func<string, IEnumerable<object>>? MenuFor { get; set; }

    public string? SelectedKey => (Tree.SelectedItem as TreeViewItem)?.Tag as string;

    public bool Contains(string key) => _items.ContainsKey(key);
    public TreeViewItem? Item(string key) => _items.GetValueOrDefault(key);
    public string Text(string key) => _shown.TryGetValue(key, out var n) ? n.Text : "";
    public OutlineStatus Status(string key) => _shown.TryGetValue(key, out var n) ? n.Status : OutlineStatus.None;

    /// <summary>Ключ ближайшего предка (или самого пункта), для которого <paramref name="match"/> истинно.</summary>
    public string? AncestorKey(string key, Func<string, bool> match)
    {
        for (ILogical? x = Item(key); x is not null; x = x.LogicalParent)
            if (x is TreeViewItem { Tag: string k } && match(k)) return k;
        return null;
    }

    /// <summary>Выделить пункт; silent — без события <see cref="Selected"/>. Предки раскрываются.</summary>
    public void Select(string? key, bool silent = true)
    {
        var item = key is null ? null : Item(key);
        if (key is not null && item is null) return;
        if (silent) _silent++;
        try
        {
            for (ILogical? x = ((ILogical?)item)?.LogicalParent; x is not null; x = x.LogicalParent)
                if (x is TreeViewItem p) p.IsExpanded = true;
            Tree.SelectedItem = item;
            item?.BringIntoView();
        }
        finally { if (silent) _silent--; }
    }

    /// <summary>Привести дерево к спецификации.</summary>
    public void Sync(IReadOnlyList<OutlineNode> roots)
    {
        _silent++;
        try { Sync(Tree.Items, roots); }
        finally { _silent--; }
    }

    private void Sync(ItemCollection items, IReadOnlyList<OutlineNode> nodes)
    {
        var current = items.OfType<TreeViewItem>().ToList();
        if (!current.Select(i => (string)i.Tag!).SequenceEqual(nodes.Select(s => s.Key)))
        {
            var keep = nodes.Select(s => s.Key).ToHashSet();
            foreach (var old in current.Where(i => !keep.Contains((string)i.Tag!))) Forget(old);
            items.Clear();
            foreach (var n in nodes)
            {
                if (!_items.TryGetValue(n.Key, out var item))
                    _items[n.Key] = item = new TreeViewItem { Tag = n.Key, IsExpanded = n.Expanded };
                items.Add(item);
            }
        }
        foreach (var n in nodes)
        {
            var item = _items[n.Key];
            if (!_shown.TryGetValue(n.Key, out var was) || was.Text != n.Text || was.Icon != n.Icon || was.Status != n.Status ||
                was.Bold != n.Bold || was.Tip != n.Tip)
            {
                item.Header = Header(n);
                ToolTip.SetTip(item, n.Tip);
            }
            _shown[n.Key] = n;
            if (n.Children is not null) Sync(item.Items, n.Children);
            else if (item.Items.Count > 0) { foreach (var c in item.Items.OfType<TreeViewItem>()) Forget(c); item.Items.Clear(); }
        }
    }

    private void Forget(TreeViewItem item)
    {
        if (item.Tag is string k) { _items.Remove(k); _shown.Remove(k); }
        foreach (var child in item.Items.OfType<TreeViewItem>()) Forget(child);
    }

    /// <summary>Иконка 16 px с наложенным значком состояния в левом нижнем углу и текст в одну строку.</summary>
    private static Control Header(OutlineNode n)
    {
        var icon = new Panel { Width = 16, Height = 16, Children = { Icons.Make(n.Icon, 16) } };
        if (Overlay(n.Status) is { } overlay) icon.Children.Add(overlay);
        return new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 4,
            Children =
            {
                icon,
                new TextBlock
                {
                    Text = n.Text, VerticalAlignment = VerticalAlignment.Center,
                    FontWeight = n.Bold ? FontWeight.SemiBold : FontWeight.Normal,
                },
            },
        };
    }

    private static readonly IBrush OkFill = new SolidColorBrush(Color.FromRgb(60, 170, 70));
    private static readonly IBrush PendingFill = new SolidColorBrush(Color.FromRgb(240, 200, 40));
    private static readonly IBrush UndefinedFill = new SolidColorBrush(Color.FromRgb(70, 130, 230));
    private static readonly IBrush ErrorFill = new SolidColorBrush(Color.FromRgb(215, 50, 50));
    private static readonly IBrush Outline = new SolidColorBrush(Color.FromRgb(20, 22, 26));

    /// <summary>Значок состояния 9×9: галочка, молния, «?», «!», крест — как в дереве Ansys.</summary>
    internal static Control? Overlay(OutlineStatus s)
    {
        string? data = s switch
        {
            OutlineStatus.Ok => "M0.5,4.5 L2,3 L3.6,4.6 L7,1 L8.5,2.5 L3.6,7.5 Z",
            OutlineStatus.Pending => "M4.5,0 L1,5 L4,5 L3,9 L8,3.5 L5,3.5 L6.5,0 Z",
            OutlineStatus.Undefined => "M4.5,0 A4.5,4.5 0 1,1 4.49,0 Z",
            OutlineStatus.Warning => "M4.5,0 L9,9 L0,9 Z",
            OutlineStatus.Error => "M4.5,0 A4.5,4.5 0 1,1 4.49,0 Z",
            _ => null,
        };
        if (data is null) return null;
        var fill = s switch
        {
            OutlineStatus.Ok => OkFill, OutlineStatus.Pending or OutlineStatus.Warning => PendingFill,
            OutlineStatus.Undefined => UndefinedFill, _ => ErrorFill,
        };
        var canvas = new Canvas
        {
            Width = 9, Height = 9, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(-2, 0, 0, -2),
            Children = { new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(data), Fill = fill, Stroke = Outline, StrokeThickness = 0.6 } },
        };
        string? mark = s switch { OutlineStatus.Undefined => "?", OutlineStatus.Warning or OutlineStatus.Error => "!", _ => null };
        if (mark is not null)
            canvas.Children.Add(new TextBlock
            {
                Text = mark, FontSize = 7.5, FontWeight = FontWeight.Bold, Width = 9, TextAlignment = TextAlignment.Center,
                Foreground = s == OutlineStatus.Warning ? Brushes.Black : Brushes.White, Margin = new Thickness(0, s == OutlineStatus.Warning ? 0.8 : -0.5, 0, 0),
            });
        return canvas;
    }
}
