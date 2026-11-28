using Avalonia.Controls;
using Avalonia.Media;

namespace Sopromat.App;

/// <summary>
/// Векторные иконки 24×24 в едином стиле (залитые контуры).
/// Общие команды — из набора Material Design Icons (Pictogrammers, Apache 2.0, см. THIRD-PARTY-NOTICES.md);
/// предметные значки сопромата (опоры, шарнир, нагрузки, эпюры) нарисованы в той же сетке и манере.
/// </summary>
public static class Icons
{
    /// <summary>Иконка заданного размера; цвет берётся из текста элемента.</summary>
    public static PathIcon Make(string data, double size = 24) => new()
    {
        Data = StreamGeometry.Parse(data),
        Width = size,
        Height = size,
    };

    // ---- Предметные значки (собственные) ----
    /// <summary>Шарнирно-неподвижная опора.</summary>
    public const string SupportPinned = "M12,4 L20,16 L4,16 Z M12,7.6 L7.2,14.4 L16.8,14.4 Z M2,18 L22,18 L22,20 L2,20 Z";
    /// <summary>Шарнирно-подвижная опора.</summary>
    public const string SupportRoller = "M12,3 L19,13 L5,13 Z M12,6.4 L8.1,11.6 L15.9,11.6 Z M3,15 L21,15 L21,16.6 L3,16.6 Z M3,19.4 L21,19.4 L21,21 L3,21 Z";
    /// <summary>Жёсткая заделка.</summary>
    public const string SupportFixed = "M3,3 L6,3 L6,21 L3,21 Z M6,11 L21,11 L21,13 L6,13 Z M1,5 L3,3 L3,5.2 L1.6,6.6 Z M1,10 L3,8 L3,10.2 L1.6,11.6 Z M1,15 L3,13 L3,15.2 L1.6,16.6 Z";
    /// <summary>Скользящая заделка.</summary>
    public const string SupportSlider = "M6,5 L18,5 L18,12 L6,12 Z M7.5,14.5 A1.5,1.5 0 1,0 10.5,14.5 A1.5,1.5 0 1,0 7.5,14.5 Z M13.5,14.5 A1.5,1.5 0 1,0 16.5,14.5 A1.5,1.5 0 1,0 13.5,14.5 Z M3,17 L21,17 L21,18.6 L3,18.6 Z";
    /// <summary>Шарнир в стержне.</summary>
    public const string Hinge = "M2,11 L8,11 L8,13 L2,13 Z M16,11 L22,11 L22,13 L16,13 Z M12,8 A4,4 0 1,1 12,16 A4,4 0 1,1 12,8 Z M12,9.6 A2.4,2.4 0 1,0 12,14.4 A2.4,2.4 0 1,0 12,9.6 Z";
    /// <summary>Сила в узле.</summary>
    public const string NodalLoad = "M11,2 L13,2 L13,11 L11,11 Z M7,11 L17,11 L12,16.5 Z M12,18 A2,2 0 1,1 12,22 A2,2 0 1,1 12,18 Z";
    /// <summary>Сосредоточенная сила на стержне.</summary>
    public const string PointLoad = "M11,2 L13,2 L13,9 L11,9 Z M7.5,9 L16.5,9 L12,14 Z M2,15.5 L22,15.5 L22,18 L2,18 Z";
    /// <summary>Распределённая нагрузка.</summary>
    public const string DistributedLoad = "M3,3 L21,3 L21,4.5 L3,4.5 Z M4.25,4.5 L5.75,4.5 L5.75,9 L4.25,9 Z M2.5,9 L7.5,9 L5,12.5 Z M11.25,4.5 L12.75,4.5 L12.75,9 L11.25,9 Z M9.5,9 L14.5,9 L12,12.5 Z M18.25,4.5 L19.75,4.5 L19.75,9 L18.25,9 Z M16.5,9 L21.5,9 L19,12.5 Z M2,14.5 L22,14.5 L22,17 L2,17 Z";
    /// <summary>Эпюра M.</summary>
    public const string DiagramM = "M2,5 L22,5 L22,6.5 L2,6.5 Z M3,6.5 Q12,25 21,6.5 Z";
    /// <summary>Эпюра Q.</summary>
    public const string DiagramQ = "M2,11.25 L22,11.25 L22,12.75 L2,12.75 Z M3,5 L12,5 L12,11.25 L3,11.25 Z M12,12.75 L21,12.75 L21,19 L12,19 Z";
    /// <summary>Эпюра N.</summary>
    public const string DiagramN = "M2,14 L22,14 L22,15.5 L2,15.5 Z M3,8 L21,8 L21,14 L3,14 Z M11.25,9 L12.75,9 L12.75,10.25 L14,10.25 L14,11.75 L12.75,11.75 L12.75,13 L11.25,13 L11.25,11.75 L10,11.75 L10,10.25 L11.25,10.25 Z";
    /// <summary>Деформированная схема.</summary>
    public const string Deformed = "M2,6 L22,6 L22,7 L2,7 Z M2,8.5 Q12,22 22,8.5 L22,11 Q12,24.5 2,11 Z";

    // ---- Material Design Icons ----
    /// <summary>MDI «file-plus-outline».</summary>
    public const string New = "M13.81 22H6C4.89 22 4 21.11 4 20V4C4 2.9 4.89 2 6 2H14L20 8V13.09C19.67 13.04 19.34 13 19 13S18.33 13.04 18 13.09V9H13V4H6V20H13.09C13.21 20.72 13.46 21.39 13.81 22M23 18H20V15H18V18H15V20H18V23H20V20H23V18Z";
    /// <summary>MDI «folder-open-outline».</summary>
    public const string Open = "M6.1,10L4,18V8H21A2,2 0 0,0 19,6H12L10,4H4A2,2 0 0,0 2,6V18A2,2 0 0,0 4,20H19C19.9,20 20.7,19.4 20.9,18.5L23.2,10H6.1M19,18H6L7.6,12H20.6L19,18Z";
    /// <summary>MDI «content-save-outline».</summary>
    public const string Save = "M17 3H5C3.89 3 3 3.9 3 5V19C3 20.1 3.89 21 5 21H19C20.1 21 21 20.1 21 19V7L17 3M19 19H5V5H16.17L19 7.83V19M12 12C10.34 12 9 13.34 9 15S10.34 18 12 18 15 16.66 15 15 13.66 12 12 12M6 6H15V10H6V6Z";
    /// <summary>MDI «content-save-edit-outline».</summary>
    public const string SaveAs = "M4 19H10V21H4C2.89 21 2 20.1 2 19V5C2 3.9 2.89 3 4 3H16L20 7V9.12L18 11.12V7.83L15.17 5H4V19M14 10V6H5V10H14M20.42 12.3C20.31 12.19 20.18 12.13 20.04 12.13C19.9 12.13 19.76 12.19 19.65 12.3L18.65 13.3L20.7 15.35L21.7 14.35C21.92 14.14 21.92 13.79 21.7 13.58L20.42 12.3M12 19.94V22H14.06L20.12 15.93L18.07 13.88L12 19.94M14 15C14 13.34 12.66 12 11 12S8 13.34 8 15 9.34 18 11 18C11.04 18 11.08 18 11.13 18L14 15.13C14 15.09 14 15.05 14 15";
    /// <summary>MDI «table-arrow-right».</summary>
    public const string Export = "M4 3H18C19.11 3 20 3.9 20 5V12.08C18.45 11.82 16.92 12.18 15.68 13H12V17H13.08C12.97 17.68 12.97 18.35 13.08 19H4C2.9 19 2 18.11 2 17V5C2 3.9 2.9 3 4 3M4 7V11H10V7H4M12 7V11H18V7H12M4 13V17H10V13H4M19.44 21V19H15.44V17H19.44V15L22.44 18L19.44 21";
    /// <summary>MDI «exit-to-app».</summary>
    public const string Exit = "M19,3H5C3.89,3 3,3.89 3,5V9H5V5H19V19H5V15H3V19A2,2 0 0,0 5,21H19A2,2 0 0,0 21,19V5C21,3.89 20.1,3 19,3M10.08,15.58L11.5,17L16.5,12L11.5,7L10.08,8.41L12.67,11H3V13H12.67L10.08,15.58Z";
    /// <summary>MDI «undo».</summary>
    public const string Undo = "M12.5,8C9.85,8 7.45,9 5.6,10.6L2,7V16H11L7.38,12.38C8.77,11.22 10.54,10.5 12.5,10.5C16.04,10.5 19.05,12.81 20.1,16L22.47,15.22C21.08,11.03 17.15,8 12.5,8Z";
    /// <summary>MDI «redo».</summary>
    public const string Redo = "M18.4,10.6C16.55,9 14.15,8 11.5,8C6.85,8 2.92,11.03 1.54,15.22L3.9,16C4.95,12.81 7.95,10.5 11.5,10.5C13.45,10.5 15.23,11.22 16.62,12.38L13,16H22V7L18.4,10.6Z";
    /// <summary>MDI «delete-outline».</summary>
    public const string Delete = "M6,19A2,2 0 0,0 8,21H16A2,2 0 0,0 18,19V7H6V19M8,9H16V19H8V9M15.5,4L14.5,3H9.5L8.5,4H5V6H19V4H15.5Z";
    /// <summary>MDI «cursor-default-outline».</summary>
    public const string Select = "M10.07,14.27C10.57,14.03 11.16,14.25 11.4,14.75L13.7,19.74L15.5,18.89L13.19,13.91C12.95,13.41 13.17,12.81 13.67,12.58L13.95,12.5L16.25,12.05L8,5.12V15.9L9.82,14.43L10.07,14.27M13.64,21.97C13.14,22.21 12.54,22 12.31,21.5L10.13,16.76L7.62,18.78C7.45,18.92 7.24,19 7,19A1,1 0 0,1 6,18V3A1,1 0 0,1 7,2C7.24,2 7.47,2.09 7.64,2.23L7.65,2.22L19.14,11.86C19.57,12.22 19.62,12.85 19.27,13.27C19.12,13.45 18.91,13.57 18.7,13.61L15.54,14.23L17.74,18.96C18,19.46 17.76,20.05 17.26,20.28L13.64,21.97Z";
    /// <summary>MDI «vector-line».</summary>
    public const string Bar = "M15,3V7.59L7.59,15H3V21H9V16.42L16.42,9H21V3M17,5H19V7H17M5,17H7V19H5";
    /// <summary>MDI «vector-point».</summary>
    public const string Node = "M9 9V15H15V9H9M11 11H13V13H11V11Z";
    /// <summary>MDI «vector-polyline».</summary>
    public const string Scheme = "M2 3V9H4.95L6.95 15H6V21H12V16.41L17.41 11H22V5H16V9.57L10.59 15H9.06L7.06 9H8V3M4 5H6V7H4M18 7H20V9H18M8 17H10V19H8Z";
    /// <summary>MDI «help-circle-outline».</summary>
    public const string Help = "M11,18H13V16H11V18M12,2A10,10 0 0,0 2,12A10,10 0 0,0 12,22A10,10 0 0,0 22,12A10,10 0 0,0 12,2M12,20C7.59,20 4,16.41 4,12C4,7.59 7.59,4 12,4C16.41,4 20,7.59 20,12C20,16.41 16.41,20 12,20M12,6A4,4 0 0,0 8,10H10A2,2 0 0,1 12,8A2,2 0 0,1 14,10C14,12 11,11.75 11,15H13C13,12.75 16,12.5 16,10A4,4 0 0,0 12,6Z";
    /// <summary>MDI «keyboard-outline».</summary>
    public const string Keyboard = "M4,5A2,2 0 0,0 2,7V17A2,2 0 0,0 4,19H20A2,2 0 0,0 22,17V7A2,2 0 0,0 20,5H4M4,7H20V17H4V7M5,8V10H7V8H5M8,8V10H10V8H8M11,8V10H13V8H11M14,8V10H16V8H14M17,8V10H19V8H17M5,11V13H7V11H5M8,11V13H10V11H8M11,11V13H13V11H11M14,11V13H16V11H14M17,11V13H19V11H17M8,14V16H16V14H8Z";
    /// <summary>MDI «fit-to-screen-outline».</summary>
    public const string Fit = "M17 4H20C21.1 4 22 4.9 22 6V8H20V6H17V4M4 8V6H7V4H4C2.9 4 2 4.9 2 6V8H4M20 16V18H17V20H20C21.1 20 22 19.1 22 18V16H20M7 18H4V16H2V18C2 19.1 2.9 20 4 20H7V18M16 10V14H8V10H16M18 8H6V16H18V8Z";
    /// <summary>MDI «magnify-plus-outline».</summary>
    public const string ZoomIn = "M15.5,14L20.5,19L19,20.5L14,15.5V14.71L13.73,14.43C12.59,15.41 11.11,16 9.5,16A6.5,6.5 0 0,1 3,9.5A6.5,6.5 0 0,1 9.5,3A6.5,6.5 0 0,1 16,9.5C16,11.11 15.41,12.59 14.43,13.73L14.71,14H15.5M9.5,14C12,14 14,12 14,9.5C14,7 12,5 9.5,5C7,5 5,7 5,9.5C5,12 7,14 9.5,14M12,10H10V12H9V10H7V9H9V7H10V9H12V10Z";
    /// <summary>MDI «magnify-minus-outline».</summary>
    public const string ZoomOut = "M15.5,14H14.71L14.43,13.73C15.41,12.59 16,11.11 16,9.5A6.5,6.5 0 0,0 9.5,3A6.5,6.5 0 0,0 3,9.5A6.5,6.5 0 0,0 9.5,16C11.11,16 12.59,15.41 13.73,14.43L14,14.71V15.5L19,20.5L20.5,19L15.5,14M9.5,14C7,14 5,12 5,9.5C5,7 7,5 9.5,5C12,5 14,7 14,9.5C14,12 12,14 9.5,14M7,9H12V10H7V9Z";
    /// <summary>MDI «numeric-1-box-outline».</summary>
    public const string NodeIds = "M19,19H5V5H19M19,3H5A2,2 0 0,0 3,5V19A2,2 0 0,0 5,21H19A2,2 0 0,0 21,19V5A2,2 0 0,0 19,3M12,17H14V7H10V9H12";
    /// <summary>MDI «label-outline».</summary>
    public const string BarIds = "M16,17H5V7H16L19.55,12M17.63,5.84C17.27,5.33 16.67,5 16,5H5A2,2 0 0,0 3,7V17A2,2 0 0,0 5,19H16C16.67,19 17.27,18.66 17.63,18.15L22,12L17.63,5.84Z";
    /// <summary>MDI «grid».</summary>
    public const string Grid = "M10,4V8H14V4H10M16,4V8H20V4H16M16,10V14H20V10H16M16,16V20H20V16H16M14,20V16H10V20H14M8,20V16H4V20H8M8,14V10H4V14H8M8,8V4H4V8H8M10,14H14V10H10V14M4,2H20A2,2 0 0,1 22,4V20A2,2 0 0,1 20,22H4C2.92,22 2,21.1 2,20V4A2,2 0 0,1 4,2Z";
    /// <summary>MDI «table-large».</summary>
    public const string Table = "M4,3H20A2,2 0 0,1 22,5V20A2,2 0 0,1 20,22H4A2,2 0 0,1 2,20V5A2,2 0 0,1 4,3M4,7V10H8V7H4M10,7V10H14V7H10M20,10V7H16V10H20M4,12V15H8V12H4M4,20H8V17H4V20M10,12V15H14V12H10M10,20H14V17H10V20M20,20V17H16V20H20M20,12H16V15H20V12Z";
    /// <summary>MDI «book-open-variant».</summary>
    public const string Catalog = "M12 21.5C10.65 20.65 8.2 20 6.5 20C4.85 20 3.15 20.3 1.75 21.05C1.65 21.1 1.6 21.1 1.5 21.1C1.25 21.1 1 20.85 1 20.6V6C1.6 5.55 2.25 5.25 3 5C4.11 4.65 5.33 4.5 6.5 4.5C8.45 4.5 10.55 4.9 12 6C13.45 4.9 15.55 4.5 17.5 4.5C18.67 4.5 19.89 4.65 21 5C21.75 5.25 22.4 5.55 23 6V20.6C23 20.85 22.75 21.1 22.5 21.1C22.4 21.1 22.35 21.1 22.25 21.05C20.85 20.3 19.15 20 17.5 20C15.8 20 13.35 20.65 12 21.5M12 8V19.5C13.35 18.65 15.8 18 17.5 18C18.7 18 19.9 18.15 21 18.5V7C19.9 6.65 18.7 6.5 17.5 6.5C15.8 6.5 13.35 7.15 12 8M13 11.5C14.11 10.82 15.6 10.5 17.5 10.5C18.41 10.5 19.26 10.59 20 10.78V9.23C19.13 9.08 18.29 9 17.5 9C15.73 9 14.23 9.28 13 9.84V11.5M17.5 11.67C15.79 11.67 14.29 11.93 13 12.46V14.15C14.11 13.5 15.6 13.16 17.5 13.16C18.54 13.16 19.38 13.24 20 13.4V11.9C19.13 11.74 18.29 11.67 17.5 11.67M20 14.57C19.13 14.41 18.29 14.33 17.5 14.33C15.67 14.33 14.17 14.6 13 15.13V16.82C14.11 16.16 15.6 15.83 17.5 15.83C18.54 15.83 19.38 15.91 20 16.07V14.57Z";
    /// <summary>MDI «rectangle-outline».</summary>
    public const string Rectangle = "M4,6V19H20V6H4M18,17H6V8H18V17Z";
    /// <summary>MDI «circle-outline».</summary>
    public const string Circle = "M12,20A8,8 0 0,1 4,12A8,8 0 0,1 12,4A8,8 0 0,1 20,12A8,8 0 0,1 12,20M12,2A10,10 0 0,0 2,12A10,10 0 0,0 12,22A10,10 0 0,0 22,12A10,10 0 0,0 12,2Z";
    /// <summary>MDI «circle-double».</summary>
    public const string Pipe = "M12,2A10,10 0 0,0 2,12A10,10 0 0,0 12,22A10,10 0 0,0 22,12A10,10 0 0,0 12,2M12,4A8,8 0 0,1 20,12A8,8 0 0,1 12,20A8,8 0 0,1 4,12A8,8 0 0,1 12,4M12,6A6,6 0 0,0 6,12A6,6 0 0,0 12,18A6,6 0 0,0 18,12A6,6 0 0,0 12,6M12,8A4,4 0 0,1 16,12A4,4 0 0,1 12,16A4,4 0 0,1 8,12A4,4 0 0,1 12,8Z";
    /// <summary>MDI «checkbox-blank-outline».</summary>
    public const string RectTube = "M19,3H5C3.89,3 3,3.89 3,5V19A2,2 0 0,0 5,21H19A2,2 0 0,0 21,19V5C21,3.89 20.1,3 19,3M19,5V19H5V5H19Z";
    /// <summary>MDI «cube-outline».</summary>
    public const string Material = "M21,16.5C21,16.88 20.79,17.21 20.47,17.38L12.57,21.82C12.41,21.94 12.21,22 12,22C11.79,22 11.59,21.94 11.43,21.82L3.53,17.38C3.21,17.21 3,16.88 3,16.5V7.5C3,7.12 3.21,6.79 3.53,6.62L11.43,2.18C11.59,2.06 11.79,2 12,2C12.21,2 12.41,2.06 12.57,2.18L20.47,6.62C20.79,6.79 21,7.12 21,7.5V16.5M12,4.15L6.04,7.5L12,10.85L17.96,7.5L12,4.15M5,15.91L11,19.29V12.58L5,9.21V15.91M19,15.91V9.21L13,12.58V19.29L19,15.91Z";
    /// <summary>MDI «layers-plus».</summary>
    public const string LoadCase = "M17,14H19V17H22V19H19V22H17V19H14V17H17V14M11,16L2,9L11,2L20,9L11,16M11,18.54L12,17.75V18C12,18.71 12.12,19.39 12.35,20L11,21.07L2,14.07L3.62,12.81L11,18.54Z";
    /// <summary>MDI «layers-triple-outline».</summary>
    public const string Combination = "M12 16.54L19.37 10.8L21 12.07L12 19.07L3 12.07L4.62 10.81L12 16.54M12 14L3 7L12 0L21 7L12 14M12 2.53L6.26 7L12 11.47L17.74 7L12 2.53M12 21.47L19.37 15.73L21 17L12 24L3 17L4.62 15.74L12 21.47";
    /// <summary>MDI «arrow-up-bold-outline».</summary>
    public const string Reactions = "M16,13V21H8V13H2L12,3L22,13H16M7,11H10V19H14V11H17L12,6L7,11Z";
    /// <summary>MDI «arrow-expand-all».</summary>
    public const string Displacements = "M9.5,13.09L10.91,14.5L6.41,19H10V21H3V14H5V17.59L9.5,13.09M10.91,9.5L9.5,10.91L5,6.41V10H3V3H10V5H6.41L10.91,9.5M14.5,13.09L19,17.59V14H21V21H14V19H17.59L13.09,14.5L14.5,13.09M13.09,9.5L17.59,5H14V3H21V10H19V6.41L14.5,10.91L13.09,9.5Z";
    /// <summary>MDI «bridge».</summary>
    public const string ExampleBeam = "M7,14V10.91C6.28,10.58 5.61,10.18 5,9.71V14H7M5,18H3V16H1V14H3V7H5V8.43C6.8,10 9.27,11 12,11C14.73,11 17.2,10 19,8.43V7H21V14H23V16H21V18H19V16H5V18M17,10.91V14H19V9.71C18.39,10.18 17.72,10.58 17,10.91M16,14V11.32C15.36,11.55 14.69,11.72 14,11.84V14H16M13,14V11.96L12,12L11,11.96V14H13M10,14V11.84C9.31,11.72 8.64,11.55 8,11.32V14H10Z";
    /// <summary>MDI «home-roof».</summary>
    public const string ExampleFrame = "M19 16H22L12 7L2 16H5L12 9.69L19 16M7 8.81V7H4V11.5L7 8.81Z";
    /// <summary>MDI «transmission-tower».</summary>
    public const string ExampleTruss = "M8.28,5.45L6.5,4.55L7.76,2H16.23L17.5,4.55L15.72,5.44L15,4H9L8.28,5.45M18.62,8H14.09L13.3,5H10.7L9.91,8H5.38L4.1,10.55L5.89,11.44L6.62,10H17.38L18.1,11.45L19.89,10.56L18.62,8M17.77,22H15.7L15.46,21.1L12,15.9L8.53,21.1L8.3,22H6.23L9.12,11H11.19L10.83,12.35L12,14.1L13.16,12.35L12.81,11H14.88L17.77,22M11.4,15L10.5,13.65L9.32,18.13L11.4,15M14.68,18.12L13.5,13.64L12.6,15L14.68,18.12Z";
    /// <summary>MDI «plus-minus-variant».</summary>
    public const string Signs = "M3 7H6V4H8V7H11V9H8V12H6V9H3V7M13 15H21V17H13V15M16.04 3H18.35L7.96 21H5.65L16.04 3Z";
    /// <summary>MDI «gauge».</summary>
    public const string Strength = "M12,2A10,10 0 0,0 2,12A10,10 0 0,0 12,22A10,10 0 0,0 22,12A10,10 0 0,0 12,2M12,4A8,8 0 0,1 20,12C20,14.4 19,16.5 17.3,18C15.9,16.7 14,16 12,16C10,16 8.2,16.7 6.7,18C5,16.5 4,14.4 4,12A8,8 0 0,1 12,4M14,5.89C13.62,5.9 13.26,6.15 13.1,6.54L11.81,9.77L11.71,10C11,10.13 10.41,10.6 10.14,11.26C9.73,12.29 10.23,13.45 11.26,13.86C12.29,14.27 13.45,13.77 13.86,12.74C14.12,12.08 14,11.32 13.57,10.76L13.67,10.5L14.96,7.29L14.97,7.26C15.17,6.75 14.92,6.17 14.41,5.96C14.28,5.91 14.15,5.89 14,5.89M10,6A1,1 0 0,0 9,7A1,1 0 0,0 10,8A1,1 0 0,0 11,7A1,1 0 0,0 10,6M7,9A1,1 0 0,0 6,10A1,1 0 0,0 7,11A1,1 0 0,0 8,10A1,1 0 0,0 7,9M17,9A1,1 0 0,0 16,10A1,1 0 0,0 17,11A1,1 0 0,0 18,10A1,1 0 0,0 17,9Z";
    /// <summary>MDI «auto-fix».</summary>
    public const string SelectProfile = "M7.5,5.6L5,7L6.4,4.5L5,2L7.5,3.4L10,2L8.6,4.5L10,7L7.5,5.6M19.5,15.4L22,14L20.6,16.5L22,19L19.5,17.6L17,19L18.4,16.5L17,14L19.5,15.4M22,2L20.6,4.5L22,7L19.5,5.6L17,7L18.4,4.5L17,2L19.5,3.4L22,2M13.34,12.78L15.78,10.34L13.66,8.22L11.22,10.66L13.34,12.78M14.37,7.29L16.71,9.63C17.1,10 17.1,10.65 16.71,11.04L5.04,22.71C4.65,23.1 4,23.1 3.63,22.71L1.29,20.37C0.9,20 0.9,19.35 1.29,18.96L12.96,7.29C13.35,6.9 14,6.9 14.37,7.29Z";
    /// <summary>MDI «arrow-down-bold-outline».</summary>
    public const string Loads = "M22,11L12,21L2,11H8V3H16V11H22M12,18L17,13H14V5H10V13H7L12,18Z";
    /// <summary>MDI «sigma».</summary>
    public const string Sigma = "M18,6H8.83L14.83,12L8.83,18H18V20H6V18L12,12L6,6V4H18V6Z";
}
