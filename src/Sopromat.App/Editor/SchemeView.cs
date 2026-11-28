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
public sealed class SchemeView : Control
{
    // ---- Оформление: только функциональные цвета ----
    private static readonly IBrush Back = Brushes.White;
    private static readonly IPen GridPen = new Pen(new SolidColorBrush(Color.FromRgb(225, 225, 225)), 1);
    private static readonly IPen AxisPen = new Pen(new SolidColorBrush(Color.FromRgb(200, 200, 200)), 1);
    private static readonly IPen BarPen = new Pen(Brushes.Black, 2.2);
    private static readonly IPen SelPen = new Pen(new SolidColorBrush(Color.FromRgb(255, 120, 0)), 4);
    private static readonly IPen HoverPen = new Pen(new SolidColorBrush(Color.FromArgb(120, 0, 120, 255)), 6);
    private static readonly IPen ThinPen = new Pen(Brushes.Black, 1);
    private static readonly IBrush LoadBrush = new SolidColorBrush(Color.FromRgb(200, 0, 0));
    private static readonly IPen LoadPen = new Pen(LoadBrush, 1.4);
    private static readonly IBrush ReactBrush = new SolidColorBrush(Color.FromRgb(0, 130, 0));
    private static readonly IPen ReactPen = new Pen(ReactBrush, 1.6);
    private static readonly IPen PreviewPen = new Pen(new SolidColorBrush(Color.FromRgb(0, 120, 255)), 1.5, new DashStyle(new double[] { 4, 3 }, 0));
    private static readonly IPen DeformPen = new Pen(new SolidColorBrush(Color.FromRgb(0, 90, 200)), 1.8, new DashStyle(new double[] { 5, 3 }, 0));
    private static readonly Typeface Font = new(FontFamily.Default);

    private static readonly Dictionary<ResultView, (Color color, string unit)> DiagramStyle = new()
    {
        [ResultView.N] = (Color.FromRgb(150, 0, 150), "кН"),
        [ResultView.Q] = (Color.FromRgb(0, 130, 0), "кН"),
        [ResultView.M] = (Color.FromRgb(0, 70, 200), "кН·м"),
    };

    private EditorDocument? _doc;
    private double _scale = 50;           // пикселей на метр
    private Point _origin = new(80, 400); // экранная точка мирового (0,0)
    private bool _fitted;
    /// <summary>Пока пользователь сам не менял масштаб или сдвиг, схема вписывается при изменении размеров окна.</summary>
    private bool _autoFit = true;

    private Point _mouse;
    private (double x, double y)? _chainStart;
    private Point? _panStart;
    private bool _panMoved;
    private int? _dragNode;
    private (double x, double y)? _dragTarget;
    private readonly List<(Point anchor, int caseId, int index)> _loadAnchors = new();

    public ToolSettings Settings { get; set; } = new();
    public ResultView View { get; set; } = ResultView.M;
    public bool ShowReactions { get; set; } = true;
    public bool ShowLoads { get; set; } = true;
    public bool ShowNodeIds { get; set; } = true;
    public bool ShowBarIds { get; set; } = true;
    public bool ShowGrid { get; set; } = true;
    /// <summary>Множитель масштаба эпюр (кнопки «+»/«−»).</summary>
    public double DiagramScale { get; set; } = 1;

    /// <summary>Координаты курсора (м) — для строки состояния.</summary>
    public event Action<double, double>? CursorMoved;
    /// <summary>Сообщение пользователю (например, «выберите загружение»).</summary>
    public event Action<string>? Message;

    public SchemeView()
    {
        Focusable = true;
        ClipToBounds = true;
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
        double minX = 0, maxX = 10, minY = 0, maxY = 5;
        if (nodes.Count > 0)
        {
            minX = nodes.Min(n => n.X); maxX = nodes.Max(n => n.X);
            minY = nodes.Min(n => n.Y); maxY = nodes.Max(n => n.Y);
        }
        double w = Math.Max(maxX - minX, 1), h = Math.Max(maxY - minY, 1);
        const double margin = 90;
        _scale = Math.Min((Bounds.Width - 2 * margin) / w, (Bounds.Height - 2 * margin) / h);
        _scale = Math.Clamp(_scale, 2, 2000);
        double cx = (minX + maxX) / 2, cy = (minY + maxY) / 2;
        _origin = new Point(Bounds.Width / 2 - cx * _scale, Bounds.Height / 2 + cy * _scale);
        _fitted = true;
        _autoFit = true;
        InvalidateVisual();
    }

    /// <summary>Точка, введённая с клавиатуры (абсолютные координаты, м) — как щелчок.</summary>
    public void SubmitPoint(double x, double y) => ApplyTool(x, y, null);

    /// <summary>Последняя точка цепочки стержней (для относительного ввода «@dx dy»).</summary>
    public (double x, double y)? LastPoint => _chainStart;

    // ================= Преобразования =================

    /// <summary>Экранная точка (в координатах элемента) для мировой точки, м.</summary>
    public Point WorldToView(double x, double y) => ToScreen(x, y);

    private Point ToScreen(double x, double y) => new(_origin.X + x * _scale, _origin.Y - y * _scale);
    private (double x, double y) ToWorld(Point p) => ((p.X - _origin.X) / _scale, (_origin.Y - p.Y) / _scale);

    private Node NodeById(int id) => _doc!.Model.Nodes.First(n => n.Id == id);

    /// <summary>Стержень можно рисовать: оба узла существуют и не совпадают.</summary>
    private bool Drawable(Bar bar)
    {
        var m = _doc!.Model;
        var a = m.Nodes.FirstOrDefault(n => n.Id == bar.StartNodeId);
        var b = m.Nodes.FirstOrDefault(n => n.Id == bar.EndNodeId);
        return a is not null && b is not null && Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) > 1e-9;
    }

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
        double step = Settings.GridStep > 0 ? Settings.GridStep : 0.5;
        double gx = Math.Round(wx / step) * step, gy = Math.Round(wy / step) * step;
        var g = ToScreen(gx, gy);
        if (Dist(g, screen) > 8 && NearestBar(screen, 6) is { } hit)
        {
            var (x1, y1, x2, y2) = _doc!.Model.Geometry(hit.bar);
            double len = _doc.Model.Length(hit.bar);
            double pos = Math.Round(hit.pos / 0.01) * 0.01;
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

    // ================= Мышь и клавиатура =================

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
            _doc.Select(hit);
            if (hit is Selection.NodeSel ns) { _dragNode = ns.Id; _dragTarget = null; e.Pointer.Capture(this); }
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
        if (_dragNode is { } id) _dragTarget = Snap(pt, id);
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
        if (_dragNode is { } id && _dragTarget is { } t && _doc is not null)
        {
            var node = _doc.Model.Nodes.FirstOrDefault(n => n.Id == id);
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
        double newScale = Math.Clamp(_scale * factor, 2, 5000);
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
                    if (s.SupportKind == SupportKind.None) m.Supports.RemoveAll(q => q.NodeId == sn.Id);
                    else m.SetSupport(ToolSettings.MakeSupport(s.SupportKind, sn.Id, s.SupportAngle));
                });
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
                    .Add(new NodalLoad(ln.Id, s.Fx * Units.kN, s.Fy * Units.kN, s.Mz * Units.kN)));
                break;

            case Tool.PointLoad:
                if (!NeedCase()) break;
                if (NearestBar(p, 8) is not { } pb) { Message?.Invoke("Щёлкните по стержню."); break; }
                double len = doc.Model.Length(pb.bar);
                double step = s.GridStep > 0 ? Math.Min(s.GridStep, 0.1) : 0.1;
                double pos = Math.Clamp(Math.Round(pb.pos / step) * step, 0, len);
                doc.Edit(m => m.LoadCases.First(c => c.Id == activeCase!.Id).Loads
                    .Add(new BarPointLoad(pb.bar.Id, pos, s.Fx * Units.kN, s.Fy * Units.kN, s.Mz * Units.kN)));
                break;

            case Tool.DistributedLoad:
                if (!NeedCase()) break;
                if (NearestBar(p, 8) is not { } db) { Message?.Invoke("Щёлкните по стержню."); break; }
                doc.Edit(m => m.LoadCases.First(c => c.Id == activeCase!.Id).Loads
                    .Add(new BarDistributedLoad(db.bar.Id, s.Q1 * Units.kN, s.Q2 * Units.kN, s.Direction, projected: s.Projected)));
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

    // ================= Отрисовка =================

    public override void Render(DrawingContext ctx)
    {
        ctx.FillRectangle(Back, new Rect(Bounds.Size));
        if (_doc is null) return;
        var m = _doc.Model;
        _loadAnchors.Clear();

        if (ShowGrid) DrawGrid(ctx);

        var result = _doc.ActiveResult;
        if (result is not null && View is ResultView.N or ResultView.Q or ResultView.M) DrawDiagrams(ctx, result);
        if (View == ResultView.Stress) DrawStrength(ctx);

        // Подсветка под курсором для активного инструмента
        var hover = Settings.Tool switch
        {
            Tool.Select or Tool.Delete => HitTest(_mouse),
            Tool.Hinge or Tool.PointLoad or Tool.DistributedLoad => NearestBar(_mouse, 8) is { } hb ? new Selection.BarSel(hb.bar.Id) : null,
            Tool.Support or Tool.NodalLoad => NearestNode(_mouse, 10) is { } hn ? new Selection.NodeSel(hn.Id) : null,
            _ => null,
        };

        var bars = m.Bars.Where(Drawable).ToList();
        foreach (var bar in bars)
        {
            var (a, b) = BarScreen(bar);
            if (_doc.Selected is Selection.BarSel sb && sb.Id == bar.Id) ctx.DrawLine(SelPen, a, b);
            else if (hover is Selection.BarSel hbar && hbar.Id == bar.Id) ctx.DrawLine(HoverPen, a, b);
            ctx.DrawLine(BarPen, a, b);
        }

        if (result is not null && View == ResultView.Deformed) DrawDeformed(ctx, result);

        foreach (var bar in bars) DrawHinges(ctx, bar);
        foreach (var s in m.Supports)
            if (m.Nodes.Any(n => n.Id == s.NodeId)) DrawSupport(ctx, s);

        foreach (var n in m.Nodes)
        {
            var p = ToScreen(n.X, n.Y);
            bool sel = _doc.Selected is Selection.NodeSel ns && ns.Id == n.Id;
            bool hov = hover is Selection.NodeSel hn2 && hn2.Id == n.Id;
            if (sel || hov) ctx.DrawEllipse(null, sel ? SelPen : HoverPen, p, 7, 7);
            ctx.FillRectangle(Brushes.Black, new Rect(p.X - 2.5, p.Y - 2.5, 5, 5));
            if (ShowNodeIds) Text(ctx, n.Id.ToString(CultureInfo.InvariantCulture), p + new Point(5, -16), 10, Brushes.DimGray);
        }

        if (ShowBarIds)
            foreach (var bar in bars)
            {
                var (a, b) = BarScreen(bar);
                var mid = (a + b) / 2;
                var label = Measure(bar.Id.ToString(CultureInfo.InvariantCulture), 10);
                var r = new Rect(mid.X - label.Width / 2 - 3, mid.Y - label.Height / 2 - 1, label.Width + 6, label.Height + 2);
                ctx.DrawRectangle(Brushes.White, ThinPen, r);
                ctx.DrawText(label, new Point(r.X + 3, r.Y + 1));
            }

        if (ShowLoads) DrawLoads(ctx);
        if (result is not null && ShowReactions) DrawReactions(ctx, result);

        // Предпросмотр стержня и маркер привязки
        if (Settings.Tool is Tool.Bar or Tool.Node && _panStart is null)
        {
            var (sx, sy) = Snap(_mouse);
            var sp = ToScreen(sx, sy);
            if (Settings.Tool == Tool.Bar && _chainStart is { } cs)
            {
                var a = ToScreen(cs.x, cs.y);
                ctx.DrawLine(PreviewPen, a, sp);
                double len = Math.Sqrt((sx - cs.x) * (sx - cs.x) + (sy - cs.y) * (sy - cs.y));
                Text(ctx, $"L = {Units.Short(len)} м", sp + new Point(10, 6), 11, Brushes.SteelBlue);
            }
            ctx.DrawRectangle(null, PreviewPen, new Rect(sp.X - 4, sp.Y - 4, 8, 8));
        }
        if (_dragNode is not null && _dragTarget is { } dt)
            ctx.DrawRectangle(null, PreviewPen, new Rect(ToScreen(dt.x, dt.y) - new Point(5, 5), new Size(10, 10)));

        DrawLegend(ctx, result);
    }

    private void DrawGrid(DrawingContext ctx)
    {
        double step = Settings.GridStep > 0 ? Settings.GridStep : 0.5;
        while (step * _scale < 12) step *= 2;
        var (x0, y1) = ToWorld(new Point(0, 0));
        var (x1, y0) = ToWorld(new Point(Bounds.Width, Bounds.Height));
        for (double x = Math.Floor(x0 / step) * step; x <= x1; x += step)
        {
            var p = ToScreen(x, 0);
            ctx.DrawLine(Math.Abs(x) < step / 2 ? AxisPen : GridPen, new Point(p.X, 0), new Point(p.X, Bounds.Height));
        }
        for (double y = Math.Floor(y0 / step) * step; y <= y1; y += step)
        {
            var p = ToScreen(0, y);
            ctx.DrawLine(Math.Abs(y) < step / 2 ? AxisPen : GridPen, new Point(0, p.Y), new Point(Bounds.Width, p.Y));
        }
    }

    private void DrawHinges(DrawingContext ctx, Bar bar)
    {
        var (a, b) = BarScreen(bar);
        double len = Dist(a, b);
        if (len < 1) return;
        var dir = (b - a) / len;
        if (bar.StartHinge) ctx.DrawEllipse(Brushes.White, ThinPen, a + dir * 8, 3.5, 3.5);
        if (bar.EndHinge) ctx.DrawEllipse(Brushes.White, ThinPen, b - dir * 8, 3.5, 3.5);
    }

    private void DrawSupport(DrawingContext ctx, Support s)
    {
        var n = NodeById(s.NodeId);
        var p = ToScreen(n.X, n.Y);
        double a = s.Angle * Math.PI / 180;
        // Оси опоры на экране: xs вдоль опорной поверхности, down — в сторону основания (−ys).
        var xs = new Point(Math.Cos(a), -Math.Sin(a));
        var down = new Point(Math.Sin(a), Math.Cos(a));
        Point P(double u, double v) => p + xs * u + down * v;

        void Ground(double v, double half)
        {
            ctx.DrawLine(ThinPen, P(-half, v), P(half, v));
            for (double u = -half + 3; u <= half; u += 5) ctx.DrawLine(ThinPen, P(u, v), P(u - 5, v + 5));
        }

        bool pinned = s.FixX && s.FixY && !s.FixRz, roller = !s.FixX && s.FixY && !s.FixRz;
        bool fixedSup = s.FixX && s.FixY && s.FixRz, slider = !s.FixX && s.FixY && s.FixRz;

        if (pinned || roller)
        {
            var tri = Poly(true, P(0, 0), P(-8, 14), P(8, 14));
            ctx.DrawGeometry(Brushes.White, ThinPen, tri);
            if (roller) { ctx.DrawLine(ThinPen, P(-11, 17), P(11, 17)); Ground(20, 11); }
            else Ground(14, 11);
        }
        else if (fixedSup)
        {
            ctx.DrawLine(new Pen(Brushes.Black, 3), P(-12, 0), P(12, 0));
            Ground(0, 12);
        }
        else if (slider)
        {
            ctx.DrawLine(new Pen(Brushes.Black, 3), P(-10, 0), P(10, 0));
            ctx.DrawEllipse(Brushes.White, ThinPen, P(-5, 4), 3, 3);
            ctx.DrawEllipse(Brushes.White, ThinPen, P(5, 4), 3, 3);
            Ground(7, 11);
        }
        else
        {
            // Нестандартный набор связей: отдельные опорные стержни.
            if (s.FixY) { ctx.DrawLine(ThinPen, P(0, 0), P(0, 16)); ctx.DrawEllipse(Brushes.White, ThinPen, P(0, 16), 2.5, 2.5); }
            if (s.FixX) { ctx.DrawLine(ThinPen, P(0, 0), P(-16, 0)); ctx.DrawEllipse(Brushes.White, ThinPen, P(-16, 0), 2.5, 2.5); }
            if (s.FixRz) ctx.DrawRectangle(null, ThinPen, new Rect(p.X - 5, p.Y - 5, 10, 10));
        }

        // Пружины — зигзаг по направлению связи.
        void Spring(Point dir)
        {
            var nrm = new Point(-dir.Y, dir.X);
            var pts = new List<Point> { p };
            for (int i = 1; i <= 6; i++) pts.Add(p + dir * (4 + i * 3) + nrm * (i % 2 == 0 ? 4 : -4));
            pts.Add(p + dir * 26);
            ctx.DrawGeometry(null, ThinPen, Poly(false, pts.ToArray()));
            ctx.DrawLine(ThinPen, p + dir * 26 + nrm * 7, p + dir * 26 - nrm * 7);
        }
        if (s.SpringY > 0 && !s.FixY) Spring(down);
        if (s.SpringX > 0 && !s.FixX) Spring(xs * -1);
        if (s.SpringRz > 0 && !s.FixRz) ctx.DrawEllipse(null, ThinPen, p, 9, 9);
    }

    private void DrawLoads(DrawingContext ctx)
    {
        var lc = _doc!.ActiveLoadCase;
        if (lc is null) return;
        var m = _doc.Model;
        double qMax = lc.Loads.OfType<BarDistributedLoad>().Select(d => Math.Max(Math.Abs(d.Q1), Math.Abs(d.Q2))).DefaultIfEmpty(1).Max();
        if (qMax == 0) qMax = 1;

        for (int i = 0; i < lc.Loads.Count; i++)
        {
            bool sel = _doc.Selected is Selection.LoadSel ls && ls.CaseId == lc.Id && ls.Index == i;
            var pen = sel ? new Pen(SelPen.Brush, 2.5) : LoadPen;
            var brush = sel ? SelPen.Brush! : LoadBrush;
            switch (lc.Loads[i])
            {
                case NodalLoad nl when m.Nodes.Any(n => n.Id == nl.NodeId):
                {
                    var node = NodeById(nl.NodeId);
                    var p = ToScreen(node.X, node.Y);
                    var anchor = ForceArrow(ctx, p, nl.Fx, nl.Fy, pen, brush);
                    if (nl.Mz != 0) anchor ??= MomentArc(ctx, p, nl.Mz, pen, brush);
                    if (anchor is { } an) _loadAnchors.Add((an, lc.Id, i));
                    break;
                }
                case BarPointLoad bp when m.Bars.FirstOrDefault(b => b.Id == bp.BarId) is { } bar && Drawable(bar):
                {
                    var (x1, y1, x2, y2) = m.Geometry(bar);
                    double len = m.Length(bar), c = (x2 - x1) / len, s = (y2 - y1) / len;
                    var p = ToScreen(x1 + c * bp.Position, y1 + s * bp.Position);
                    var (fx, fy) = bp.Axes == LoadAxes.Local ? (bp.Fx * c - bp.Fy * s, bp.Fx * s + bp.Fy * c) : (bp.Fx, bp.Fy);
                    var anchor = ForceArrow(ctx, p, fx, fy, pen, brush);
                    if (bp.Mz != 0) anchor ??= MomentArc(ctx, p, bp.Mz, pen, brush);
                    if (anchor is { } an) _loadAnchors.Add((an, lc.Id, i));
                    break;
                }
                case BarDistributedLoad dl when m.Bars.FirstOrDefault(b => b.Id == dl.BarId) is { } bar && Drawable(bar):
                {
                    var anchor = DistributedArrows(ctx, bar, dl, qMax, pen, brush);
                    if (anchor is { } an) _loadAnchors.Add((an, lc.Id, i));
                    break;
                }
            }
        }
    }

    /// <summary>Стрелка силы с остриём в точке p. Возвращает точку для выделения (хвост).</summary>
    private Point? ForceArrow(DrawingContext ctx, Point p, double fx, double fy, IPen pen, IBrush brush, double length = 42)
    {
        double f = Math.Sqrt(fx * fx + fy * fy);
        if (f < 1e-9) return null;
        var dir = new Point(fx / f, -fy / f); // экранное направление
        var tip = p - dir * 3;
        var tail = tip - dir * length;
        Arrow(ctx, tail, tip, pen, brush);
        Text(ctx, $"{Units.Short(f / Units.kN)} кН", tail + new Point(4, -14), 11, brush);
        return tail;
    }

    private Point MomentArc(DrawingContext ctx, Point p, double mz, IPen pen, IBrush brush)
    {
        const double r = 18;
        // Дуга 270°, стрелка по направлению момента (против часовой — положительный).
        double sign = Math.Sign(mz);
        var pts = new List<Point>();
        for (int k = 0; k <= 24; k++)
        {
            double t = (-135 + 270.0 * k / 24) * Math.PI / 180 * sign;
            pts.Add(p + new Point(Math.Cos(t) * r, -Math.Sin(t) * r));
        }
        ctx.DrawGeometry(null, pen, Poly(false, pts.ToArray()));
        Arrow(ctx, pts[^2], pts[^1], pen, brush, 0);
        Text(ctx, $"{Units.Short(Math.Abs(mz) / Units.kN)} кН·м", p + new Point(r + 2, -r - 12), 11, brush);
        return pts[0];
    }

    private Point? DistributedArrows(DrawingContext ctx, Bar bar, BarDistributedLoad d, double qMax, IPen pen, IBrush brush)
    {
        var m = _doc!.Model;
        var (x1, y1, x2, y2) = m.Geometry(bar);
        double len = m.Length(bar), c = (x2 - x1) / len, s = (y2 - y1) / len;
        double a = d.Start, b = d.End ?? len;
        (double dx, double dy) dir = d.Direction switch
        {
            LoadDirection.GlobalX => (1, 0),
            LoadDirection.GlobalY => (0, 1),
            LoadDirection.LocalX => (c, s),
            _ => (-s, c),
        };
        var sdir = new Point(dir.dx, -dir.dy);
        int count = Math.Clamp((int)((b - a) * _scale / 18) + 1, 2, 300);
        Point? first = null;
        var tails = new List<Point>();
        for (int k = 0; k < count; k++)
        {
            double pos = a + (b - a) * k / (count - 1);
            double q = d.Q1 + (d.Q2 - d.Q1) * (pos - a) / Math.Max(b - a, 1e-12);
            var basePt = ToScreen(x1 + c * pos, y1 + s * pos);
            double l = 8 + 22 * Math.Abs(q) / qMax;
            // Стрелки приходят к стержню с той стороны, откуда действует нагрузка.
            double sg = q >= 0 ? 1 : -1;
            var tail = basePt - sdir * (sg * l);
            tails.Add(tail);
            if (Math.Abs(q) > 1e-9) Arrow(ctx, tail, basePt - sdir * (sg * 2), pen, brush, 5);
            first ??= tail;
        }
        ctx.DrawGeometry(null, pen, Poly(false, tails.ToArray()));
        string label = Math.Abs(d.Q1 - d.Q2) < 1e-9
            ? $"q = {Units.Short(d.Q1 / Units.kN)} кН/м"
            : $"q = {Units.Short(d.Q1 / Units.kN)}…{Units.Short(d.Q2 / Units.kN)} кН/м";
        if (d.Projected) label += " (на проекцию)";
        Text(ctx, label, tails[tails.Count / 2] + new Point(4, -16), 11, brush);
        return tails[tails.Count / 2];
    }

    // ---- Эпюры ----

    private void DrawDiagrams(DrawingContext ctx, LoadCaseResult result)
    {
        var quantity = View switch { ResultView.N => Quantity.N, ResultView.Q => Quantity.Q, _ => Quantity.M };
        var (color, unit) = DiagramStyle[View];
        var fill = new SolidColorBrush(Color.FromArgb(40, color.R, color.G, color.B));
        var outline = new Pen(new SolidColorBrush(color), 1.4);
        var hatch = new Pen(new SolidColorBrush(Color.FromArgb(110, color.R, color.G, color.B)), 0.8);
        var textBrush = new SolidColorBrush(color);

        if (!ReferenceEquals(_diagramKey.result, result) || _diagramKey.quantity != quantity)
        {
            _diagramData = result.Bars.Values.Select(b => (b, b.Sample(quantity, 25), b.Extremes(quantity))).ToList();
            _diagramKey = (result, quantity);
        }
        var data = _diagramData;
        double max = data.Select(d => Math.Max(Math.Abs(d.ext.Max), Math.Abs(d.ext.Min))).DefaultIfEmpty(0).Max();
        if (max < 1e-9) return;
        double k = 55 * DiagramScale / max;
        // M откладывается на растянутом волокне (−y местной оси), N и Q — по +y.
        double sign = quantity == Quantity.M ? -1 : 1;

        foreach (var (br, pts, ext) in data)
        {
            var bar = _doc!.Model.Bars.FirstOrDefault(b => b.Id == br.BarId);
            if (bar is null) continue;
            var (a, b2) = BarScreen(bar);
            if (quantity == Quantity.N && bar.IsTruss)
            {
                // Ферменный стержень: цвет по знаку (синий — растяжение, красный — сжатие) и значение.
                double n = br.Evaluate(Quantity.N, br.Length / 2);
                if (Math.Abs(n) < 1e-6 * max) continue;
                var c = n > 0 ? Color.FromRgb(0, 80, 220) : Color.FromRgb(210, 0, 0);
                ctx.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(90, c.R, c.G, c.B)), 7), a, b2);
                var mid = (a + b2) / 2 + new Point(-br.Sin, -br.Cos) * 12;
                var ftN = Measure(Units.Short(n / Units.kN), 11, new SolidColorBrush(c));
                var posN = mid - new Point(ftN.Width / 2, ftN.Height / 2);
                ctx.FillRectangle(new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)), new Rect(posN, new Size(ftN.Width, ftN.Height)));
                ctx.DrawText(ftN, posN);
                continue;
            }
            var along = new Point(br.Cos * _scale, -br.Sin * _scale);
            var ey = new Point(-br.Sin, -br.Cos);
            Point Base(double x) => a + along * x;
            Point Ord(double x, double v) => Base(x) + ey * (v * k * sign);

            var poly = new List<Point> { Base(0) };
            poly.AddRange(pts.Select(pt => Ord(pt.X, pt.Value)));
            poly.Add(Base(br.Length));
            ctx.DrawGeometry(fill, null, Poly(true, poly.ToArray()));
            foreach (var pt in pts) ctx.DrawLine(hatch, Base(pt.X), Ord(pt.X, pt.Value));
            ctx.DrawGeometry(null, outline, Poly(false, pts.Select(pt => Ord(pt.X, pt.Value)).ToArray()));

            // Подписи: концы и внутренние экстремумы.
            var labels = new List<(double x, double v)> { (0, pts[0].Value), (br.Length, pts[^1].Value) };
            foreach (var (x, v) in new[] { (ext.XMax, ext.Max), (ext.XMin, ext.Min) })
                if (x > 1e-3 * br.Length && x < br.Length * (1 - 1e-3)) labels.Add((x, v));
            // Скачки в точках разрыва
            foreach (double bx in br.Breakpoints.Skip(1).SkipLast(1))
            {
                double l = br.Evaluate(quantity, bx, Side.Left), r = br.Evaluate(quantity, bx, Side.Right);
                labels.Add((bx, l));
                if (Math.Abs(l - r) > 1e-6 * max) labels.Add((bx, r));
            }
            var placed = new List<Rect>();
            foreach (var (x, v) in labels)
            {
                if (Math.Abs(v) < 1e-4 * max) continue;
                var ft = Measure(Units.Short(v / Units.kN), 11, textBrush);
                var o = Ord(x, v);
                var dirOut = ey * (Math.Sign(v * sign) == 0 ? 1 : Math.Sign(v * sign));
                var pos = o + dirOut * 8 - new Point(ft.Width / 2, ft.Height / 2);
                var rect = new Rect(pos, new Size(ft.Width, ft.Height));
                if (placed.Any(r => r.Intersects(rect))) continue;
                placed.Add(rect);
                ctx.FillRectangle(new SolidColorBrush(Color.FromArgb(200, 255, 255, 255)), rect);
                ctx.DrawText(ft, pos);
            }
        }
        _legendExtra = $"{View}, {unit}: max {Units.Short(data.Max(d => d.ext.Max) / Units.kN)}, min {Units.Short(data.Min(d => d.ext.Min) / Units.kN)}";
    }

    private string? _legendExtra;

    // Кэш эпюр и деформированной схемы: пересчёт только при смене результата или вида, а не на каждое движение мыши.
    private (LoadCaseResult? result, Quantity quantity) _diagramKey;
    private List<(BarResult bar, IReadOnlyList<DiagramPoint> pts, Extremum ext)> _diagramData = new();
    private LoadCaseResult? _deformedKey;
    private List<(BarResult bar, (double x, (double Dx, double Dy) d)[] pts)> _deformedData = new();

    private void DrawStrength(DrawingContext ctx)
    {
        var list = _doc!.Strength;
        if (list.Count == 0) return;
        foreach (var b in list)
        {
            var bar = _doc.Model.Bars.FirstOrDefault(x => x.Id == b.BarId);
            if (bar is null) continue;
            var (a, e) = BarScreen(bar);
            double k = b.Utilization;
            var c = b.Status == Core.Design.StrengthStatus.NoData ? Color.FromRgb(150, 150, 150)
                : k > 1 ? Color.FromRgb(220, 0, 0)
                : k > 0.7 ? Color.FromRgb(240, 150, 0)
                : Color.FromRgb(0, 160, 60);
            ctx.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(140, c.R, c.G, c.B)), 9), a, e);
            string label = b.Status == Core.Design.StrengthStatus.NoData ? "нет данных" : k.ToString("F2", CultureInfo.InvariantCulture);
            double len = Dist(a, e);
            var dir = len > 0 ? (e - a) / len : new Point(1, 0);
            var nrm = new Point(dir.Y, -dir.X);
            if (nrm.Y > 0) nrm = -nrm;
            var ft = Measure(label, 11, new SolidColorBrush(c));
            var at = (a + e) / 2 + nrm * 24 + dir * 18 - new Point(ft.Width / 2, ft.Height / 2);
            ctx.FillRectangle(new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)), new Rect(at, new Size(ft.Width, ft.Height)));
            ctx.DrawText(ft, at);
        }
        var worst = list.Where(b => b.Status != Core.Design.StrengthStatus.NoData).OrderByDescending(b => b.Utilization).FirstOrDefault();
        _legendExtra = worst is null
            ? "σ/[σ]: нет данных для проверки (задайте W сечений и σт материалов)"
            : $"σ/[σ] по огибающей, n = {_doc.Model.Design.SafetyFactor:0.##}: max K = {worst.Utilization:F2} (стержень {worst.BarId}, σ = {worst.SigmaMax / 1e6:F1} МПа)";
    }

    private void DrawDeformed(DrawingContext ctx, LoadCaseResult result)
    {
        if (!ReferenceEquals(_deformedKey, result))
        {
            _deformedData = result.Bars.Values.Select(b =>
            {
                var xs = Enumerable.Range(0, 41).Select(i => b.Length * i / 40.0).ToArray();
                return (b, xs.Select(x => (x, b.GlobalDisplacement(x))).ToArray());
            }).ToList();
            _deformedKey = result;
        }
        var shapes = _deformedData;
        double umax = shapes.SelectMany(s => s.pts).Select(p => Math.Sqrt(p.d.Dx * p.d.Dx + p.d.Dy * p.d.Dy)).DefaultIfEmpty(0).Max();
        if (umax < 1e-15) { _legendExtra = "Перемещения равны нулю"; return; }
        double target = 40 * DiagramScale / _scale; // ~40 пикселей при наибольшем перемещении
        double k = target / umax;
        foreach (var (br, pts) in shapes)
        {
            var bar = _doc!.Model.Bars.FirstOrDefault(b => b.Id == br.BarId);
            if (bar is null) continue;
            var n1 = NodeById(bar.StartNodeId);
            var screen = pts.Select(p => ToScreen(n1.X + br.Cos * p.x + p.d.Dx * k, n1.Y + br.Sin * p.x + p.d.Dy * k)).ToArray();
            ctx.DrawGeometry(null, DeformPen, Poly(false, screen));
        }
        var maxNode = result.Displacements.Values.OrderByDescending(d => d.Ux * d.Ux + d.Uy * d.Uy).FirstOrDefault();
        _legendExtra = $"Деформированная схема: |u|max = {Units.Short(umax / Units.mm)} мм (узел {maxNode.NodeId}: " +
                       $"ux = {Units.Short(maxNode.Ux / Units.mm)}, uy = {Units.Short(maxNode.Uy / Units.mm)} мм), масштаб ×{k:F0}";
    }

    private void DrawReactions(DrawingContext ctx, LoadCaseResult result)
    {
        foreach (var r in result.Reactions)
        {
            if (_doc!.Model.Nodes.FirstOrDefault(n => n.Id == r.NodeId) is not { } node) continue;
            var p = ToScreen(node.X, node.Y);
            void Force(double v, Point dir, Point labelShift)
            {
                if (Math.Abs(v) < 1e-6) return;
                var d = dir * Math.Sign(v);
                var tip = p - d * 24;
                var tail = tip - d * 34;
                Arrow(ctx, tail, tip, ReactPen, ReactBrush);
                Text(ctx, Units.Short(Math.Abs(v) / Units.kN), tail + labelShift, 11, ReactBrush);
            }
            Force(r.Rx, new Point(1, 0), new Point(-12, 2));
            Force(r.Ry, new Point(0, -1), new Point(4, -6));
            if (Math.Abs(r.Mz) > 1e-6)
            {
                const double rad = 30;
                double sign = Math.Sign(r.Mz);
                var pts = Enumerable.Range(0, 16).Select(k =>
                {
                    double t = (200 + 100.0 * k / 15) * Math.PI / 180;
                    if (sign < 0) t = (340 - 100.0 * k / 15) * Math.PI / 180;
                    return p + new Point(Math.Cos(t) * rad, -Math.Sin(t) * rad);
                }).ToArray();
                ctx.DrawGeometry(null, ReactPen, Poly(false, pts));
                Arrow(ctx, pts[^2], pts[^1], ReactPen, ReactBrush, 0);
                Text(ctx, Units.Short(Math.Abs(r.Mz) / Units.kN) + " кН·м", p + new Point(-rad - 10, rad + 2), 11, ReactBrush);
            }
        }
    }

    private void DrawLegend(DrawingContext ctx, LoadCaseResult? result)
    {
        if (_doc is null) return;
        string caseName = _doc.ActiveKey > 0
            ? _doc.Model.LoadCases.FirstOrDefault(c => c.Id == _doc.ActiveKey)?.Name ?? ""
            : "Сочетание: " + (_doc.Model.Combinations.FirstOrDefault(c => c.Id == -_doc.ActiveKey)?.Name ?? "");
        var lines = new List<string> { caseName };
        if (View != ResultView.None && _legendExtra is not null) lines.Add(_legendExtra);
        if (ShowReactions && result is not null) lines.Add("Реакции — зелёным, кН / кН·м");
        _legendExtra = null;
        double y = 6;
        foreach (var line in lines)
        {
            var ft = Measure(line, 12);
            ctx.FillRectangle(new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)), new Rect(6, y, ft.Width + 8, ft.Height + 2));
            ctx.DrawText(ft, new Point(10, y + 1));
            y += ft.Height + 3;
        }
    }

    // ---- Примитивы ----

    private static void Arrow(DrawingContext ctx, Point tail, Point tip, IPen pen, IBrush brush, double headLength = 8)
    {
        if (headLength > 0) ctx.DrawLine(pen, tail, tip);
        var d = tip - tail;
        double len = Math.Sqrt(d.X * d.X + d.Y * d.Y);
        if (len < 1e-6) return;
        var u = d / len;
        var nrm = new Point(-u.Y, u.X);
        double h = headLength > 0 ? headLength : 8;
        var head = Poly(true, tip, tip - u * h + nrm * (h * 0.4), tip - u * h - nrm * (h * 0.4));
        ctx.DrawGeometry(brush, null, head);
    }

    private static StreamGeometry Poly(bool closed, params Point[] pts)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(pts[0], closed);
        for (int i = 1; i < pts.Length; i++) c.LineTo(pts[i]);
        c.EndFigure(closed);
        return g;
    }

    private static FormattedText Measure(string text, double size, IBrush? brush = null) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, size, brush ?? Brushes.Black);

    private static void Text(DrawingContext ctx, string text, Point at, double size, IBrush brush) =>
        ctx.DrawText(Measure(text, size, brush), at);
}
