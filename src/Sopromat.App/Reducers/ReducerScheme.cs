using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Sopromat.Core.Reducers;

namespace Sopromat.App.Reducers;

/// <summary>
/// Развёрнутая схема редуктора в масштабе: валы друг под другом на межосевых расстояниях, ступени валов,
/// колёса (d × b), подшипники, входной и выходной концы; подписи моментов и частот. Щелчок выбирает вал или ступень.
/// </summary>
public sealed class ReducerScheme : Control
{
    private static readonly Typeface Font = new(FontFamily.Default);
    private static readonly Typeface Bold = new(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);
    private static readonly IBrush ShaftFill = new SolidColorBrush(Color.FromRgb(70, 80, 92));
    private static readonly IBrush GearFill = new SolidColorBrush(Color.FromArgb(150, 79, 124, 172));
    private static readonly IBrush GearSel = new SolidColorBrush(Color.FromArgb(200, 232, 163, 61));
    private static readonly IPen Edge = new Pen(new SolidColorBrush(Color.FromRgb(190, 196, 204)), 1);
    private static readonly IPen Axis = new Pen(new SolidColorBrush(Color.FromRgb(200, 90, 90)), 0.8, new DashStyle(new double[] { 8, 3, 2, 3 }, 0));
    private static readonly IPen SelPen = new Pen(new SolidColorBrush(Color.FromRgb(232, 163, 61)), 2);

    private ReducerDocument? _doc;
    private readonly List<(Rect rect, string key)> _hits = new();

    public ReducerDocument? Document
    {
        get => _doc;
        set { _doc = value; InvalidateVisual(); }
    }

    /// <summary>Подсвеченный элемент: «shaft:i» или «stage:k».</summary>
    public string? Selected { get; set; }
    /// <summary>Для печати: белый фон, чёрные линии.</summary>
    public bool PrintMode { get; set; }
    public event Action<string>? Clicked;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var p = e.GetPosition(this);
        // Сначала ступени (колёса поверх валов), затем валы.
        foreach (var (rect, key) in _hits.OrderBy(h => h.key.StartsWith("stage") ? 0 : 1))
            if (rect.Inflate(4).Contains(p)) { Clicked?.Invoke(key); return; }
    }

    private static FormattedText Text(string s, double size, IBrush brush, bool bold = false) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, bold ? Bold : Font, size, brush);

    public override void Render(DrawingContext ctx)
    {
        ctx.FillRectangle(PrintMode ? Brushes.White : new SolidColorBrush(Color.FromRgb(30, 33, 38)), new Rect(Bounds.Size));
        var edge = PrintMode ? new Pen(Brushes.Black, 1) : Edge;
        IBrush ink = PrintMode ? Brushes.Black : Brushes.White, dim = PrintMode ? Brushes.DimGray : Palette.TextDim, text = PrintMode ? Brushes.Black : Palette.Text;
        var shaftFill = PrintMode ? new SolidColorBrush(Color.FromRgb(225, 228, 232)) : ShaftFill;
        var gearFill = PrintMode ? new SolidColorBrush(Color.FromRgb(190, 210, 232)) : GearFill;
        _hits.Clear();
        if (_doc is not { } doc) return;
        var r = doc.Reducer;
        var res = doc.Result;
        var gears = res?.Gears;
        if (r.Shafts.Count == 0) return;

        // Сдвиг валов по оси x: шестерня ступени k и колесо на следующем валу — в одной плоскости.
        var offsets = new double[r.Shafts.Count];
        for (int k = 0; k < r.Stages.Count && k + 1 < r.Shafts.Count; k++) offsets[k + 1] = offsets[k] + r.Stages[k].PinionX - r.Stages[k].WheelX;
        double minX = Enumerable.Range(0, r.Shafts.Count).Min(i => offsets[i]);
        double maxX = Enumerable.Range(0, r.Shafts.Count).Max(i => offsets[i] + r.Shafts[i].Length);
        // Оси валов по вертикали: межосевые расстояния передач (или 1.5 наибольшего диаметра, если расчёта нет).
        var ys = new double[r.Shafts.Count];
        for (int k = 0; k < r.Stages.Count && k + 1 < r.Shafts.Count; k++)
            ys[k + 1] = ys[k] + (gears is not null && k < gears.Count ? gears[k].Aw * 1e-3 : 0.15);
        double rTop = (gears?.FirstOrDefault()?.Da1 ?? 60) / 2 * 1e-3, rBottom = (gears?.LastOrDefault()?.Da2 ?? 200) / 2 * 1e-3;
        double worldW = maxX - minX, worldH = ys[^1] + rTop + rBottom;
        const double margin = 50;
        double scale = Math.Min((Bounds.Width - 2 * margin - 160) / Math.Max(worldW, 1e-3), (Bounds.Height - 2 * margin) / Math.Max(worldH, 1e-3));
        if (!(scale > 0)) return;
        double ox = margin + 150 - minX * scale, oy = margin + rTop * scale;
        Point P(double x, double y) => new(ox + x * scale, oy + y * scale);

        for (int i = 0; i < r.Shafts.Count; i++)
        {
            var s = r.Shafts[i];
            double x0 = offsets[i], y = ys[i];
            bool sel = Selected == "shaft:" + i;
            double sx = x0;
            foreach (var st in s.Steps)
            {
                var rect = new Rect(P(sx, y - st.Diameter / 2), P(sx + st.Length, y + st.Diameter / 2));
                ctx.DrawRectangle(shaftFill, sel ? SelPen : edge, rect);
                sx += st.Length;
            }
            _hits.Add((new Rect(P(x0, y - 0.03), P(x0 + s.Length, y + 0.03)), "shaft:" + i));
            ctx.DrawLine(Axis, P(x0 - 0.01, y), P(x0 + s.Length + 0.01, y));
            foreach (var b in s.Bearings)
            {
                double d = s.DiameterAt(Math.Clamp(b.X, 0, s.Length - 1e-12));
                foreach (int side in new[] { -1, 1 })
                {
                    var c = P(x0 + b.X, y + side * (d / 2 + 0.006));
                    ctx.DrawRectangle(null, edge, new Rect(c.X - 6, c.Y - 5, 12, 10));
                    ctx.DrawLine(edge, new Point(c.X - 6, c.Y - 5), new Point(c.X + 6, c.Y + 5));
                    ctx.DrawLine(edge, new Point(c.X - 6, c.Y + 5), new Point(c.X + 6, c.Y - 5));
                }
            }
            string label = $"Вал {i + 1}";
            var kin = res?.Kinematics.ElementAtOrDefault(i);
            ctx.DrawText(Text(label, 13, ink, bold: true), new Point(10, P(0, y).Y - 18));
            if (kin is not null)
                ctx.DrawText(Text($"T = {kin.T:0.#} Н·м\nn = {kin.N:0.#} об/мин", 11, dim), new Point(10, P(0, y).Y));
            bool ok = res?.Shafts.ElementAtOrDefault(i) is { AllOk: true };
            ctx.DrawText(Text(res is null ? "" : ok ? "✓" : "✗", 14, ok ? Palette.Ok : Palette.Error, bold: true), new Point(10 + 60, P(0, y).Y - 19));
        }

        for (int k = 0; k < r.Stages.Count && k + 1 < r.Shafts.Count; k++)
        {
            var st = r.Stages[k];
            var g = gears?.ElementAtOrDefault(k);
            double b1 = (g?.B1 ?? 40) * 1e-3, b2 = (g?.B2 ?? 35) * 1e-3;
            double da1 = (g?.Da1 ?? 60) * 1e-3, da2 = (g?.Da2 ?? 200) * 1e-3;
            bool sel = Selected == "stage:" + k;
            var pin = new Rect(P(offsets[k] + st.PinionX - b1 / 2, ys[k] - da1 / 2), P(offsets[k] + st.PinionX + b1 / 2, ys[k] + da1 / 2));
            var wh = new Rect(P(offsets[k + 1] + st.WheelX - b2 / 2, ys[k + 1] - da2 / 2), P(offsets[k + 1] + st.WheelX + b2 / 2, ys[k + 1] + da2 / 2));
            ctx.DrawRectangle(sel ? GearSel : gearFill, sel ? SelPen : edge, pin);
            ctx.DrawRectangle(sel ? GearSel : gearFill, sel ? SelPen : edge, wh);
            _hits.Add((pin, "stage:" + k));
            _hits.Add((wh, "stage:" + k));
            if (g is not null)
            {
                string geo = g.Kind == StageKind.Bevel ? $"коническая: de2 = {g.Da2:0.#}, me = {g.Module:0.###}" : $"{g.KindName}: aw = {g.Aw:0.#}, m = {g.Module}";
                var t = Text($"Ступень {k + 1}, {geo}, z = {g.Z1}/{g.Z2}" + (g.Beta > 0 ? $", β = {g.Beta:0.##}°" : "") + (g.Ok ? "" : " ✗"),
                    11.5, g.Ok ? text : Palette.Error);
                ctx.DrawText(t, new Point(pin.Right + 8, (ys[k] + ys[k + 1]) / 2 * scale + oy - 8));
            }
        }
        if (doc.Error is { } err) ctx.DrawText(Text("⚠ " + err, 12, Palette.Error), new Point(10, Bounds.Height - 24));
    }
}
