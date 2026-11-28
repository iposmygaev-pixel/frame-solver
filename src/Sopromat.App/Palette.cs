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
