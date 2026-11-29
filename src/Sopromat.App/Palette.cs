using Avalonia.Media;

namespace Sopromat.App;

/// <summary>
/// Палитра интерфейса: тёмная нейтральная тема в духе CAD-систем.
/// Один приглушённый акцент (стальной синий), функциональные цвета — без насыщенности.
/// Все цвета интерфейса и графического окна задаются только здесь и в App.axaml.
/// </summary>
public static class Palette
{
    private static SolidColorBrush B(byte r, byte g, byte b, byte a = 255) => new(Color.FromArgb(a, r, g, b));

    // ---- Интерфейс ----
    public static readonly IBrush Text = B(214, 218, 223);
    public static readonly IBrush TextDim = B(140, 148, 158);
    public static readonly IBrush Error = B(224, 122, 122);
    public static readonly IBrush Ok = B(140, 192, 140);
    public static readonly IBrush Info = B(143, 180, 217);
    public static readonly IBrush Separator = B(70, 76, 85);
    public static readonly IBrush RowExceeded = B(74, 42, 44);
    public static readonly IBrush RowNoData = B(52, 55, 60);

    // ---- Графическое окно ----
    public static readonly IBrush ViewBackground = new LinearGradientBrush
    {
        StartPoint = new Avalonia.RelativePoint(0, 0, Avalonia.RelativeUnit.Relative),
        EndPoint = new Avalonia.RelativePoint(0, 1, Avalonia.RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.FromRgb(62, 69, 80), 0), new GradientStop(Color.FromRgb(33, 37, 43), 1) },
    };
    public static readonly Color Grid = Color.FromArgb(38, 120, 130, 145);
    public static readonly Color Axis = Color.FromArgb(120, 140, 150, 165);
    public static readonly IBrush Bar = B(225, 228, 232);
    public static readonly IBrush Symbol = B(190, 196, 204);      // опоры, шарниры
    public static readonly IBrush SymbolFill = B(40, 44, 50);
    public static readonly IBrush NodeId = B(150, 158, 168);
    public static readonly IBrush LabelBack = B(28, 31, 36, 210);
    public static readonly Color Selection = Color.FromRgb(232, 163, 61);
    public static readonly Color Hover = Color.FromArgb(130, 94, 143, 192);
    public static readonly Color Load = Color.FromRgb(212, 106, 106);
    public static readonly Color Reaction = Color.FromRgb(125, 187, 125);
    public static readonly Color Preview = Color.FromRgb(111, 160, 216);
    public static readonly Color Deformed = Color.FromRgb(143, 180, 217);
    public static readonly Color DiagramN = Color.FromRgb(180, 140, 200);
    public static readonly Color DiagramQ = Color.FromRgb(125, 187, 125);
    public static readonly Color DiagramM = Color.FromRgb(111, 163, 214);
    public static readonly Color Tension = Color.FromRgb(111, 163, 214);
    public static readonly Color Compression = Color.FromRgb(212, 106, 106);
    public static readonly Color StressOk = Color.FromRgb(106, 174, 110);
    public static readonly Color StressHigh = Color.FromRgb(217, 164, 65);
    public static readonly Color StressBad = Color.FromRgb(212, 90, 90);
    public static readonly Color StressNoData = Color.FromRgb(128, 136, 146);
    public static readonly Color BucklingMode = Color.FromRgb(232, 163, 61);
}

/// <summary>
/// Набор цветов графического окна. <see cref="Screen"/> — тёмная тема интерфейса,
/// <see cref="Print"/> — светлая для отчётов и печати.
/// </summary>
public sealed class SchemeColors
{
    public required IBrush ViewBackground { get; init; }
    public required Color Grid { get; init; }
    public required Color Axis { get; init; }
    public required IBrush Bar { get; init; }
    public required IBrush Symbol { get; init; }
    public required IBrush SymbolFill { get; init; }
    public required IBrush NodeId { get; init; }
    public required IBrush LabelBack { get; init; }
    public required IBrush Text { get; init; }
    public required Color Selection { get; init; }
    public required Color Hover { get; init; }
    public required Color Load { get; init; }
    public required Color Reaction { get; init; }
    public required Color Preview { get; init; }
    public required Color Deformed { get; init; }
    public required Color DiagramN { get; init; }
    public required Color DiagramQ { get; init; }
    public required Color DiagramM { get; init; }
    public required Color Tension { get; init; }
    public required Color Compression { get; init; }
    public required Color StressOk { get; init; }
    public required Color StressHigh { get; init; }
    public required Color StressBad { get; init; }
    public required Color StressNoData { get; init; }
    public required Color BucklingMode { get; init; }

    // Производные перья и кисти (создаются один раз).
    private IPen? _grid, _axis, _bar, _sel, _hover, _thin, _thick, _load, _react, _preview, _deform, _buckling;
    private IBrush? _loadBrush, _reactBrush;
    public IPen GridPen => _grid ??= new Pen(new SolidColorBrush(Grid), 1);
    public IPen AxisPen => _axis ??= new Pen(new SolidColorBrush(Axis), 1);
    public IPen BarPen => _bar ??= new Pen(Bar, 2.2);
    public IPen SelPen => _sel ??= new Pen(new SolidColorBrush(Selection), 4);
    public IPen HoverPen => _hover ??= new Pen(new SolidColorBrush(Hover), 6);
    public IPen ThinPen => _thin ??= new Pen(Symbol, 1);
    public IPen ThickPen => _thick ??= new Pen(Symbol, 3);
    public IBrush LoadBrush => _loadBrush ??= new SolidColorBrush(Load);
    public IPen LoadPen => _load ??= new Pen(LoadBrush, 1.4);
    public IBrush ReactBrush => _reactBrush ??= new SolidColorBrush(Reaction);
    public IPen ReactPen => _react ??= new Pen(ReactBrush, 1.6);
    public IPen PreviewPen => _preview ??= new Pen(new SolidColorBrush(Preview), 1.5, new DashStyle(new double[] { 4, 3 }, 0));
    public IPen DeformPen => _deform ??= new Pen(new SolidColorBrush(Deformed), 1.8, new DashStyle(new double[] { 5, 3 }, 0));
    public IPen BucklingPen => _buckling ??= new Pen(new SolidColorBrush(BucklingMode), 2, new DashStyle(new double[] { 6, 3 }, 0));

    private static SolidColorBrush B(byte r, byte g, byte b, byte a = 255) => new(Color.FromArgb(a, r, g, b));

    public static SchemeColors Screen { get; } = new()
    {
        ViewBackground = Palette.ViewBackground, Grid = Palette.Grid, Axis = Palette.Axis, Bar = Palette.Bar,
        Symbol = Palette.Symbol, SymbolFill = Palette.SymbolFill, NodeId = Palette.NodeId, LabelBack = Palette.LabelBack,
        Text = Palette.Text, Selection = Palette.Selection, Hover = Palette.Hover, Load = Palette.Load,
        Reaction = Palette.Reaction, Preview = Palette.Preview, Deformed = Palette.Deformed,
        DiagramN = Palette.DiagramN, DiagramQ = Palette.DiagramQ, DiagramM = Palette.DiagramM,
        Tension = Palette.Tension, Compression = Palette.Compression,
        StressOk = Palette.StressOk, StressHigh = Palette.StressHigh, StressBad = Palette.StressBad, StressNoData = Palette.StressNoData,
        BucklingMode = Palette.BucklingMode,
    };

    public static SchemeColors Print { get; } = new()
    {
        ViewBackground = Brushes.White, Grid = Color.FromArgb(40, 0, 0, 0), Axis = Color.FromArgb(70, 0, 0, 0),
        Bar = B(25, 25, 25), Symbol = B(60, 60, 60), SymbolFill = Brushes.White, NodeId = B(110, 110, 110),
        LabelBack = B(255, 255, 255, 225), Text = B(25, 25, 25),
        Selection = Color.FromRgb(230, 120, 0), Hover = Color.FromArgb(100, 0, 90, 200),
        Load = Color.FromRgb(190, 40, 40), Reaction = Color.FromRgb(40, 125, 50), Preview = Color.FromRgb(30, 95, 170),
        Deformed = Color.FromRgb(30, 95, 170),
        DiagramN = Color.FromRgb(120, 60, 160), DiagramQ = Color.FromRgb(40, 125, 50), DiagramM = Color.FromRgb(30, 95, 170),
        Tension = Color.FromRgb(30, 95, 170), Compression = Color.FromRgb(190, 40, 40),
        StressOk = Color.FromRgb(40, 140, 60), StressHigh = Color.FromRgb(210, 130, 0), StressBad = Color.FromRgb(190, 40, 40),
        StressNoData = Color.FromRgb(128, 128, 128), BucklingMode = Color.FromRgb(210, 110, 0),
    };
}
