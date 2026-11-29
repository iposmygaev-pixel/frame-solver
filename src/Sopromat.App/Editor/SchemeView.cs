using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Sopromat.Core.Editing;
using Sopromat.Core.Model;
using Sopromat.Core.Results;

namespace Sopromat.App.Editor;

/// <summary>
/// Холст расчётной схемы: отрисовка модели, нагрузок и результатов, работа инструментов.
/// Мировые координаты — метры, Y вверх.
/// </summary>
public sealed partial class SchemeView : Control
{
    // ---- Оформление: только функциональные цвета ----
    private SchemeColors C => PrintMode ? SchemeColors.Print : SchemeColors.Screen;
    private IBrush Back => C.ViewBackground;
    private IPen GridPen => C.GridPen;
    private IPen AxisPen => C.AxisPen;
    private IPen BarPen => C.BarPen;
    private IPen SelPen => C.SelPen;
    private IPen HoverPen => C.HoverPen;
    private IPen ThinPen => C.ThinPen;
    private IPen ThickPen => C.ThickPen;
    private IBrush LoadBrush => C.LoadBrush;
    private IPen LoadPen => C.LoadPen;
    private IBrush ReactBrush => C.ReactBrush;
    private IPen ReactPen => C.ReactPen;
    private IPen PreviewPen => C.PreviewPen;
    private IPen DeformPen => C.DeformPen;
    private static readonly Typeface Font = new(FontFamily.Default);

    /// <summary>Цвет и единица эпюры N, Q или M.</summary>
    private (Color color, Sopromat.Project.Unit unit) DiagramStyle(ResultView view) => view switch
    {
        ResultView.N => (C.DiagramN, Units.F),
        ResultView.Q => (C.DiagramQ, Units.F),
        _ => (C.DiagramM, Units.Mo),
    };

    private EditorDocument? _doc;
    private double _scale = 50;           // пикселей на метр
    // Пределы масштаба: от схемы в сотни метров до детали в несколько миллиметров.
    private const double MinScale = 0.5, MaxScale = 2e6;
    private Point _origin = new(80, 400); // экранная точка мирового (0,0)
    private bool _fitted;
    /// <summary>Пока пользователь сам не менял масштаб или сдвиг, схема вписывается при изменении размеров окна.</summary>
    private bool _autoFit = true;

    private Point _mouse;
    private (double x, double y)? _chainStart;
    private Point? _panStart;
    private bool _panMoved;
    private int? _dragNode;
    private Point _dragPress;
    /// <summary>Узел начинает двигаться, только когда мышь ушла дальше этого расстояния (щелчок не сдвигает узел на сетку).</summary>
    private const double DragThreshold = 4;
    private Point? _boxStart;
    private bool _boxAdd;
    private (double x, double y)? _dragTarget;
    private readonly List<(Point anchor, int caseId, int index)> _loadAnchors = new();

    public ToolSettings Settings { get; set; } = new();
    public ResultView View { get; set; } = ResultView.None;
    public bool ShowReactions { get; set; } = true;
    /// <summary>Шаг работы показывает нагрузки (нагрузки, результаты). На шагах геометрии, сечений, опор — нет.</summary>
    public bool LoadsInContext { get; set; } = true;
    /// <summary>Шаг работы показывает результаты (реакции, подписи загружения): результаты и проверка.</summary>
    public bool ResultsInContext { get; set; } = true;
    /// <summary>Реакции рисуются на схеме, эпюрах и деформациях — не на проверке прочности, устойчивости и сечениях.</summary>
    private bool ReactionsVisible => ShowReactions && ResultsInContext &&
                                     View is ResultView.None or ResultView.N or ResultView.Q or ResultView.M or ResultView.Deformed;
    public bool ShowLoads { get; set; } = true;
    public bool ShowNodeIds { get; set; } = true;
    public bool ShowBarIds { get; set; } = true;
    public bool ShowGrid { get; set; } = true;
    /// <summary>Светлая палитра для отчёта; без подсветки выделения и наведения.</summary>
    public bool PrintMode { get; set; }
    /// <summary>Показывать это загружение (id) или сочетание (−id) вместо активного в документе (для отчёта).</summary>
    public int? CaseKey { get; set; }

    private int ActiveKey => CaseKey ?? _doc!.ActiveKey;
    private LoadCaseResult? ActiveResult => _doc!.Result is not { } r ? null
        : ActiveKey > 0 ? r.LoadCases.FirstOrDefault(c => c.Id == ActiveKey)
        : r.Combinations.FirstOrDefault(c => c.Id == -ActiveKey);
    private LoadCase? ActiveLoadCase => ActiveKey > 0 ? Ix.LoadCases.GetValueOrDefault(ActiveKey) : null;
    private Sopromat.Core.Analysis.StabilityResult? ActiveStability => _doc!.Stability.FirstOrDefault(s =>
        ActiveKey > 0 ? !s.IsCombination && s.Id == ActiveKey : s.IsCombination && s.Id == -ActiveKey);
    /// <summary>Вместо эпюры текущего загружения — огибающая по всем загружениям и сочетаниям.</summary>
    public bool ShowEnvelope { get; set; }
    /// <summary>Множитель масштаба эпюр (кнопки «+»/«−»).</summary>
    public double DiagramScale { get; set; } = 1;

    /// <summary>Координаты курсора (м) — для строки состояния.</summary>
    public event Action<double, double>? CursorMoved;
    /// <summary>Сообщение пользователю (например, «выберите загружение»).</summary>
    public event Action<string>? Message;
    /// <summary>Двойной щелчок по объекту в режиме «Выбор» — открыть его параметры.</summary>
    public event Action<Selection>? Activated;

    public SchemeView()
    {
        Focusable = true;
        ClipToBounds = true;
        DoubleTapped += OnDoubleTapped;
    }

    public EditorDocument? Document
    {
        get => _doc;
        set
        {
            if (_doc is not null) { _doc.Changed -= InvalidateVisual; _doc.SelectionChanged -= InvalidateVisual; _doc.Replaced -= OnReplaced; }
            _doc = value;
            if (_doc is not null) { _doc.Changed += InvalidateVisual; _doc.SelectionChanged += InvalidateVisual; _doc.Replaced += OnReplaced; }
            _fitted = false;
            InvalidateVisual();
        }
    }

    private void OnReplaced()
    {
        CancelOperation();
        _fitted = false;
        FitAll();
    }

    public void CancelOperation()
    {
        _chainStart = null;
        _dragNode = null;
        InvalidateVisual();
    }

    /// <summary>Вписать схему в окно.</summary>
    public void FitAll()
    {
        if (_doc is null || Bounds.Width < 10) return;
        var nodes = _doc.Model.Nodes;
        double step0 = Units.Current.DefaultGridStep * Units.L.Si;   // пустая схема — 20 × 10 шагов сетки
        double minX = 0, maxX = 20 * step0, minY = 0, maxY = 10 * step0;
        if (nodes.Count > 0)
        {
            minX = nodes.Min(n => n.X); maxX = nodes.Max(n => n.X);
            minY = nodes.Min(n => n.Y); maxY = nodes.Max(n => n.Y);
        }
        // Размеры схемы; у прямого вала или стойки один из размеров нулевой — масштаб по другому.
        double w = maxX - minX, h = maxY - minY;
        if (w < 1e-9 && h < 1e-9) { w = 20 * step0; h = 10 * step0; }
        w = Math.Max(w, 1e-9); h = Math.Max(h, 1e-9);
        const double margin = 90;
        _scale = Math.Min((Bounds.Width - 2 * margin) / w, (Bounds.Height - 2 * margin) / h);
        _scale = Math.Clamp(_scale, MinScale, MaxScale);
        double cx = (minX + maxX) / 2, cy = (minY + maxY) / 2;
        _origin = new Point(Bounds.Width / 2 - cx * _scale, Bounds.Height / 2 + cy * _scale);
        _fitted = true;
        _autoFit = true;
        InvalidateVisual();
    }

    /// <summary>Точка, введённая с клавиатуры (абсолютные координаты в СИ, м) — как щелчок.</summary>
    public void SubmitPoint(double x, double y) => ApplyTool(x, y, null);

    /// <summary>Последняя точка цепочки стержней (для относительного ввода «@dx dy»).</summary>
    public (double x, double y)? LastPoint => _chainStart;

    // ================= Преобразования =================

    /// <summary>Экранная точка (в координатах элемента) для мировой точки, м.</summary>
    public Point WorldToView(double x, double y) => ToScreen(x, y);

    private Point ToScreen(double x, double y) => new(_origin.X + x * _scale, _origin.Y - y * _scale);
    private (double x, double y) ToWorld(Point p) => ((p.X - _origin.X) / _scale, (_origin.Y - p.Y) / _scale);

    private ModelIndex Ix => _doc!.Index;
    private Node NodeById(int id) => Ix.Nodes[id];

    /// <summary>Стержень можно рисовать: оба узла существуют и не совпадают.</summary>
    private bool Drawable(Bar bar) => Ix.IsDrawable(bar);

    private (Point a, Point b) BarScreen(Bar bar)
    {
        var n1 = NodeById(bar.StartNodeId); var n2 = NodeById(bar.EndNodeId);
        return (ToScreen(n1.X, n1.Y), ToScreen(n2.X, n2.Y));
    }

    // ================= Привязка и поиск =================

    private (double x, double y) Snap(Point screen, int? ignoreNode = null)
    {
        var (wx, wy) = ToWorld(screen);
        var node = NearestNode(screen, 10, ignoreNode);
        if (node is not null) return (node.X, node.Y);
        double step = Settings.GridStep > 0 ? Settings.GridStep : Units.Current.DefaultGridStep * Units.L.Si;
        double gx = Math.Round(wx / step) * step, gy = Math.Round(wy / step) * step;
        var g = ToScreen(gx, gy);
        if (Dist(g, screen) > 8 && NearestBar(screen, 6) is { } hit)
        {
            Ix.TryGeometry(hit.bar, out var hg);
            var (x1, y1, x2, y2) = hg;
            double len = Ix.Length(hit.bar);
            double fine = step / 10;   // привязка вдоль стержня — десятая доля шага сетки
            double pos = Math.Round(hit.pos / fine) * fine;
            if (pos > 0 && pos < len)
                return (x1 + (x2 - x1) * pos / len, y1 + (y2 - y1) * pos / len);
        }
        return (gx, gy);
    }

    private Node? NearestNode(Point screen, double px, int? ignore = null)
    {
        if (_doc is null) return null;
        Node? best = null; double bd = px;
        foreach (var n in _doc.Model.Nodes)
        {
            if (n.Id == ignore) continue;
            double d = Dist(ToScreen(n.X, n.Y), screen);
            if (d <= bd) { bd = d; best = n; }
        }
        return best;
    }

    private (Bar bar, double pos)? NearestBar(Point screen, double px)
    {
        if (_doc is null) return null;
        var (wx, wy) = ToWorld(screen);
        var hit = _doc.Model.FindBar(wx, wy, px / _scale);
        return hit is { } h ? (h.bar, h.position) : null;
    }

    private (int caseId, int index)? NearestLoad(Point screen)
    {
        foreach (var (anchor, caseId, index) in _loadAnchors)
            if (Dist(anchor, screen) <= 10) return (caseId, index);
        return null;
    }

    /// <summary>Выделить только что добавленную нагрузку — её параметры сразу видны в свойствах.</summary>
    private void SelectLastLoad()
    {
        if (_doc?.ActiveLoadCase is { } lc && _doc.Model.LoadCases.FirstOrDefault(c => c.Id == lc.Id) is { Loads.Count: > 0 } c2)
            _doc.Select(new Selection.LoadSel(c2.Id, c2.Loads.Count - 1));
    }

    private Selection? HitTest(Point screen)
    {
        if (NearestLoad(screen) is { } l) return new Selection.LoadSel(l.caseId, l.index);
        if (NearestNode(screen, 8) is { } n) return new Selection.NodeSel(n.Id);
        if (NearestBar(screen, 6) is { } b) return new Selection.BarSel(b.bar.Id);
        return null;
    }

    private static double Dist(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>Узел в точке: существующий, либо новый (стержень под точкой делится).</summary>
    private static Node EnsureNode(StructuralModel m, double x, double y)
    {
        var node = m.FindNode(x, y, 1e-6);
        if (node is not null) return node;
        var hit = m.FindBar(x, y, 1e-6);
        if (hit is { } h && h.position > 1e-6 && h.position < m.Length(h.bar) - 1e-6)
            return m.SplitBar(h.bar.Id, h.position);
        return m.AddNode(x, y);
    }

    /// <summary>Узлы и стержни в рамке. Слева направо — целиком внутри; справа налево — касающиеся рамки.</summary>
    private (List<int> nodes, List<int> bars) BoxSelection(Point a, Point b)
    {
        var rect = new Rect(a, b).Normalize();
        bool crossing = b.X < a.X;
        var nodes = _doc!.Model.Nodes.Where(n => rect.Contains(ToScreen(n.X, n.Y))).Select(n => n.Id).ToList();
        var inside = nodes.ToHashSet();
        var bars = new List<int>();
        foreach (var bar in _doc.Model.Bars.Where(Drawable))
        {
            var (p, q) = BarScreen(bar);
            bool take = crossing ? SegmentTouchesRect(p, q, rect) : inside.Contains(bar.StartNodeId) && inside.Contains(bar.EndNodeId);
            if (take) bars.Add(bar.Id);
        }
        return (nodes, bars);
    }

    /// <summary>Отрезок пересекает прямоугольник (отсечение Лианга — Барски).</summary>
    private static bool SegmentTouchesRect(Point p, Point q, Rect r)
    {
        double t0 = 0, t1 = 1, dx = q.X - p.X, dy = q.Y - p.Y;
        foreach (var (pk, qk) in new[] { (-dx, p.X - r.Left), (dx, r.Right - p.X), (-dy, p.Y - r.Top), (dy, r.Bottom - p.Y) })
        {
            if (pk == 0) { if (qk < 0) return false; continue; }
            double t = qk / pk;
            if (pk < 0) t0 = Math.Max(t0, t); else t1 = Math.Min(t1, t);
            if (t0 > t1) return false;
        }
        return true;
    }

    // ================= Мышь и клавиатура =================

    private void OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (_doc is null || Settings.Tool != Tool.Select) return;
        if (HitTest(e.GetPosition(this)) is { } hit) { _doc.Select(hit); Activated?.Invoke(hit); e.Handled = true; }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        if (_doc is null) return;
        var pt = e.GetPosition(this);
        var props = e.GetCurrentPoint(this).Properties;

        if (props.IsMiddleButtonPressed || props.IsRightButtonPressed)
        {
            _panStart = pt; _panMoved = false;
            e.Pointer.Capture(this);
            return;
        }
        if (!props.IsLeftButtonPressed) return;

        if (Settings.Tool == Tool.Select)
        {
            var hit = HitTest(pt);
            bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            if (hit is null)
            {
                // Выделение рамкой: слева направо — объекты целиком внутри, справа налево — задетые рамкой.
                _boxStart = pt; _boxAdd = shift;
                e.Pointer.Capture(this);
                return;
            }
            if (shift && hit is Selection.NodeSel or Selection.BarSel) { _doc.Toggle(hit); return; }
            _doc.Select(hit);
            if (hit is Selection.NodeSel ns) { _dragNode = ns.Id; _dragTarget = null; _dragPress = pt; e.Pointer.Capture(this); }
            return;
        }

        var (x, y) = Snap(pt);
        ApplyTool(x, y, pt);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pt = e.GetPosition(this);
        if (_panStart is { } ps)
        {
            var d = pt - ps;
            if (Math.Abs(d.X) + Math.Abs(d.Y) > 2) { _panMoved = true; _autoFit = false; }
            _origin += d;
            _panStart = pt;
        }
        _mouse = pt;
        if (_dragNode is { } id && (_dragTarget is not null || Dist(pt, _dragPress) > DragThreshold)) _dragTarget = Snap(pt, id);
        var (wx, wy) = ToWorld(pt);
        CursorMoved?.Invoke(wx, wy);
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_panStart is not null)
        {
            _panStart = null;
            e.Pointer.Capture(null);
            if (!_panMoved && e.InitialPressMouseButton == MouseButton.Right) CancelOperation();
            return;
        }
        if (_boxStart is { } bs && _doc is not null)
        {
            _boxStart = null;
            e.Pointer.Capture(null);
            var end = e.GetPosition(this);
            if (Math.Abs(end.X - bs.X) + Math.Abs(end.Y - bs.Y) < 4)
            {
                if (!_boxAdd) _doc.Select(null);   // щелчок по пустому месту снимает выделение
            }
            else
            {
                var (nodes, bars) = BoxSelection(bs, end);
                _doc.SelectGroup(nodes, bars, _boxAdd);
            }
            InvalidateVisual();
            return;
        }
        if (_dragNode is { } id && _dragTarget is { } t && _doc is not null)
        {
            var node = Ix.Nodes.GetValueOrDefault(id);
            if (node is not null && (Math.Abs(node.X - t.x) > 1e-9 || Math.Abs(node.Y - t.y) > 1e-9))
            {
                if (_doc.Model.FindNode(t.x, t.y, 1e-6) is { } other && other.Id != id)
                    Message?.Invoke($"В точке уже есть узел {other.Id}: перенос отменён.");
                else
                    _doc.Edit(m => { var n = m.Nodes.First(n => n.Id == id); n.X = t.x; n.Y = t.y; });
            }
        }
        _dragNode = null; _dragTarget = null;
        e.Pointer.Capture(null);
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var pt = e.GetPosition(this);
        _autoFit = false;
        double factor = Math.Pow(1.2, e.Delta.Y);
        double newScale = Math.Clamp(_scale * factor, MinScale, MaxScale);
        factor = newScale / _scale;
        _origin = new Point(pt.X - (pt.X - _origin.X) * factor, pt.Y - (pt.Y - _origin.Y) * factor);
        _scale = newScale;
        InvalidateVisual();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (!_fitted || _autoFit) FitAll();
    }

    /// <summary>Действие текущего инструмента в точке (x, y). screen — точка щелчка, если был щелчок.</summary>
    private void ApplyTool(double x, double y, Point? screen)
    {
        if (_doc is null) return;
        var doc = _doc;
        var s = Settings;
        Point p = screen ?? ToScreen(x, y);
        var activeCase = doc.ActiveLoadCase;

        bool NeedCase()
        {
            if (activeCase is not null) return true;
            Message?.Invoke("Нагрузки добавляются в загружение. Выберите загружение, а не сочетание.");
            return false;
        }

        switch (s.Tool)
        {
            case Tool.Bar:
                if (_chainStart is not { } start) { _chainStart = (x, y); break; }
                if (Math.Abs(start.x - x) < 1e-9 && Math.Abs(start.y - y) < 1e-9) break;
                doc.Edit(m =>
                {
                    var a = EnsureNode(m, start.x, start.y);
                    var b = EnsureNode(m, x, y);
                    int mat = m.Materials.Any(q => q.Id == s.MaterialId) ? s.MaterialId : m.Materials.FirstOrDefault()?.Id ?? 0;
                    int sec = m.Sections.Any(q => q.Id == s.SectionId) ? s.SectionId : m.Sections.FirstOrDefault()?.Id ?? 0;
                    if (m.AddBar(a.X, a.Y, b.X, b.Y, mat, sec, 1e-6, s.Truss) is null)
                        Message?.Invoke("Такой стержень уже есть.");
                });
                _chainStart = (x, y);
                break;

            case Tool.Node:
                doc.Edit(m => EnsureNode(m, x, y));
                break;

            case Tool.Support:
                if (NearestNode(p, 10) is not { } sn) { Message?.Invoke("Щёлкните по узлу."); break; }
                doc.Edit(m =>
                {
                    if (s.SupportKind == SupportKind.None) m.RemoveSupport(sn.Id);
                    else m.SetSupport(ToolSettings.MakeSupport(s.SupportKind, sn.Id, s.SupportAngle));
                });
                doc.Select(new Selection.NodeSel(sn.Id));
                break;

            case Tool.Hinge:
                if (NearestBar(p, 8) is not { } hb) { Message?.Invoke("Щёлкните по стержню рядом с концом."); break; }
                doc.Edit(m =>
                {
                    var bar = m.Bars.First(b => b.Id == hb.bar.Id);
                    if (hb.pos < m.Length(bar) / 2) bar.StartHinge = !bar.StartHinge;
                    else bar.EndHinge = !bar.EndHinge;
                });
                break;

            case Tool.NodalLoad:
                if (!NeedCase()) break;
                if (NearestNode(p, 10) is not { } ln) { Message?.Invoke("Щёлкните по узлу."); break; }
                doc.Edit(m => m.LoadCases.First(c => c.Id == activeCase!.Id).Loads
                    .Add(new NodalLoad(ln.Id, s.Fx, s.Fy, s.Mz)));
                SelectLastLoad();
                break;

            case Tool.PointLoad:
                if (!NeedCase()) break;
                if (NearestBar(p, 8) is not { } pb) { Message?.Invoke("Щёлкните по стержню."); break; }
                double len = Ix.Length(pb.bar);
                double step = s.GridStep > 0 ? s.GridStep / 5 : 0.001;
                double pos = Math.Clamp(Math.Round(pb.pos / step) * step, 0, len);
                doc.Edit(m => m.LoadCases.First(c => c.Id == activeCase!.Id).Loads
                    .Add(new BarPointLoad(pb.bar.Id, pos, s.Fx, s.Fy, s.Mz)));
                SelectLastLoad();
                break;

            case Tool.DistributedLoad:
                if (!NeedCase()) break;
                if (NearestBar(p, 8) is not { } db) { Message?.Invoke("Щёлкните по стержню."); break; }
                doc.Edit(m => m.LoadCases.First(c => c.Id == activeCase!.Id).Loads
                    .Add(new BarDistributedLoad(db.bar.Id, s.Q1, s.Q2, s.Direction, projected: s.Projected)));
                SelectLastLoad();
                break;

            case Tool.Temperature:
                if (!NeedCase()) break;
                if (NearestBar(p, 8) is not { } tb) { Message?.Invoke("Щёлкните по стержню."); break; }
                doc.Edit(m => m.LoadCases.First(c => c.Id == activeCase!.Id).Loads.Add(new BarTemperatureLoad(tb.bar.Id, s.DeltaT, s.Gradient)));
                SelectLastLoad();
                break;

            case Tool.Settlement:
                if (!NeedCase()) break;
                if (NearestNode(p, 10) is not { } sn2 || !Ix.SupportsByNode.ContainsKey(sn2.Id)) { Message?.Invoke("Щёлкните по узлу с опорой."); break; }
                doc.Edit(m => m.LoadCases.First(c => c.Id == activeCase!.Id).Loads.Add(new SupportDisplacement(sn2.Id, s.SettleDx, s.SettleDy, s.SettleRz)));
                SelectLastLoad();
                break;

            case Tool.Delete:
                var hit = HitTest(p);
                if (hit is null) break;
                doc.Select(hit);
                doc.DeleteSelected();
                break;
        }
        InvalidateVisual();
    }
}
