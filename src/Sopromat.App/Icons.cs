using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Sopromat.App;

/// <summary>Цветовая роль слоя иконки.</summary>
public enum Tone
{
    /// <summary>Основа, конструкция — светло-серый.</summary>
    Base,
    /// <summary>Главный элемент (опора, эпюра, узел, документ) — стальной синий.</summary>
    Accent,
    /// <summary>Нагрузки и действия — янтарный.</summary>
    Load,
    /// <summary>Удаление — красный.</summary>
    Danger,
    /// <summary>Реакции — зелёный (как на схеме).</summary>
    Ok,
}

/// <summary>Слой иконки: контур в сетке 24×24, тон и (для значка-бейджа) масштаб и сдвиг.</summary>
public readonly record struct IconLayer(string Data, Tone Tone, double Scale = 1, double X = 0, double Y = 0);

/// <summary>
/// Иконки в стиле CAD-программ: 1–3 цвета на иконку, сетка 24×24, залитые контуры.
/// Каждая иконка — набор слоёв <see cref="IconLayer"/>; бейдж (плюс, карандаш, стрелка) — уменьшенный слой в углу.
/// Общие формы — Material Design Icons (Pictogrammers, Apache 2.0, см. THIRD-PARTY-NOTICES.md),
/// предметные значки сопромата нарисованы для проекта.
/// </summary>
public static class Icons
{
    public static IBrush BrushOf(Tone tone) => tone switch
    {
        Tone.Accent => AccentBrush,
        Tone.Load => LoadBrush,
        Tone.Danger => DangerBrush,
        Tone.Ok => OkBrush,
        _ => BaseBrush,
    };

    private static readonly IBrush BaseBrush = new SolidColorBrush(Color.FromRgb(201, 206, 214));
    private static readonly IBrush AccentBrush = new SolidColorBrush(Color.FromRgb(108, 166, 224));
    private static readonly IBrush LoadBrush = new SolidColorBrush(Color.FromRgb(232, 163, 61));
    private static readonly IBrush DangerBrush = new SolidColorBrush(Color.FromRgb(224, 108, 108));
    private static readonly IBrush OkBrush = new SolidColorBrush(Color.FromRgb(125, 187, 125));

    /// <summary>Готовый элемент иконки заданного размера.</summary>
    public static Control Make(IconLayer[] layers, double size = 24)
    {
        var canvas = new Canvas { Width = 24, Height = 24 };
        foreach (var layer in layers)
        {
            var geometry = StreamGeometry.Parse(layer.Data);
            if (layer.Scale != 1 || layer.X != 0 || layer.Y != 0)
                geometry.Transform = new MatrixTransform(Matrix.CreateScale(layer.Scale, layer.Scale) * Matrix.CreateTranslation(layer.X, layer.Y));
            canvas.Children.Add(new Avalonia.Controls.Shapes.Path { Data = geometry, Fill = BrushOf(layer.Tone) });
        }
        return new Viewbox { Width = size, Height = size, Child = canvas };
    }

    private static IconLayer L(string data, Tone tone) => new(data, tone);
    /// <summary>Бейдж в правом нижнем углу (55 % размера).</summary>
    private static IconLayer Badge(string data, Tone tone) => new(data, tone, 0.55, 11, 11);

    /// <summary>Новый проект.</summary>
    public static readonly IconLayer[] New = { L(Mdi.FileOutline, Tone.Base), Badge(Mdi.PlusCircle, Tone.Accent) };
    /// <summary>Открыть.</summary>
    public static readonly IconLayer[] Open = { L(Mdi.FolderOpen, Tone.Load) };
    /// <summary>Сохранить.</summary>
    public static readonly IconLayer[] Save = { L(Mdi.ContentSave, Tone.Accent) };
    /// <summary>Сохранить как.</summary>
    public static readonly IconLayer[] SaveAs = { L(Mdi.ContentSave, Tone.Accent), Badge(Mdi.Pencil, Tone.Load) };
    /// <summary>Экспорт в CSV.</summary>
    public static readonly IconLayer[] Export = { L(Mdi.TableLarge, Tone.Base), Badge(Mdi.ArrowRightBold, Tone.Accent) };
    /// <summary>Выход.</summary>
    public static readonly IconLayer[] Exit = { L(Mdi.ExitToApp, Tone.Base) };
    /// <summary>Пример: балка.</summary>
    public static readonly IconLayer[] ExampleBeam = { L(Mdi.Bridge, Tone.Accent) };
    /// <summary>Пример: рама.</summary>
    public static readonly IconLayer[] ExampleFrame = { L(Mdi.HomeRoof, Tone.Accent) };
    /// <summary>Пример: ферма.</summary>
    public static readonly IconLayer[] ExampleTruss = { L(Mdi.TransmissionTower, Tone.Accent) };
    /// <summary>Отменить.</summary>
    public static readonly IconLayer[] Undo = { L(Mdi.Undo, Tone.Accent) };
    /// <summary>Повторить.</summary>
    public static readonly IconLayer[] Redo = { L(Mdi.Redo, Tone.Accent) };
    /// <summary>Удалить.</summary>
    public static readonly IconLayer[] Delete = { L(Mdi.DeleteOutline, Tone.Danger) };
    /// <summary>Выбор.</summary>
    public static readonly IconLayer[] Select = { L(Mdi.CursorDefaultOutline, Tone.Base) };
    /// <summary>Стержень.</summary>
    public static readonly IconLayer[] Bar = { L("M5.7,19.7 L19.7,5.7 L18.3,4.3 L4.3,18.3 Z", Tone.Base), L("M2.5,16.5 L7.5,16.5 L7.5,21.5 L2.5,21.5 Z M16.5,2.5 L21.5,2.5 L21.5,7.5 L16.5,7.5 Z", Tone.Accent) };
    /// <summary>Узел.</summary>
    public static readonly IconLayer[] Node = { L("M11,2 L13,2 L13,6 L11,6 Z M11,18 L13,18 L13,22 L11,22 Z M2,11 L6,11 L6,13 L2,13 Z M18,11 L22,11 L22,13 L18,13 Z", Tone.Base), L("M8,8 L16,8 L16,16 L8,16 Z", Tone.Accent) };
    /// <summary>Шарнир.</summary>
    public static readonly IconLayer[] Hinge = { L("M2,11 L8,11 L8,13 L2,13 Z M16,11 L22,11 L22,13 L16,13 Z", Tone.Base), L("M12,8 A4,4 0 1,1 12,16 A4,4 0 1,1 12,8 Z M12,9.6 A2.4,2.4 0 1,0 12,14.4 A2.4,2.4 0 1,0 12,9.6 Z", Tone.Accent) };
    /// <summary>Шарнирно-неподвижная опора.</summary>
    public static readonly IconLayer[] SupportPinned = { L("M1,3.6 H23 V5.6 H1 Z", Tone.Base), L("M12,6 A2.6,2.6 0 1,1 12,11.2 A2.6,2.6 0 1,1 12,6 Z M12,7.3 A1.3,1.3 0 1,0 12,9.9 A1.3,1.3 0 1,0 12,7.3 Z", Tone.Accent), L("M12,11.2 L18.4,18.2 L5.6,18.2 Z M12,13.4 L8.4,16.9 L15.6,16.9 Z", Tone.Accent), L("M3,19.2 H21 V20.6 H3 Z M4,23.4 L5.8,21.6 L7.2,21.6 L5.4,23.4 Z M9,23.4 L10.8,21.6 L12.2,21.6 L10.4,23.4 Z M14,23.4 L15.8,21.6 L17.2,21.6 L15.4,23.4 Z M19,23.4 L20.8,21.6 L22.2,21.6 L20.4,23.4 Z", Tone.Base) };
    /// <summary>Шарнирно-подвижная опора.</summary>
    public static readonly IconLayer[] SupportRoller = { L("M1,3.6 H23 V5.6 H1 Z", Tone.Base), L("M12,6 A2.6,2.6 0 1,1 12,11.2 A2.6,2.6 0 1,1 12,6 Z M12,7.3 A1.3,1.3 0 1,0 12,9.9 A1.3,1.3 0 1,0 12,7.3 Z", Tone.Accent), L("M12,11.2 L17.4,16.2 L6.6,16.2 Z M12,13.2 L9.2,15.1 L14.8,15.1 Z", Tone.Accent), L("M8.6,16.4 A1.5,1.5 0 1,1 8.6,19.4 A1.5,1.5 0 1,1 8.6,16.4 Z M15.4,16.4 A1.5,1.5 0 1,1 15.4,19.4 A1.5,1.5 0 1,1 15.4,16.4 Z", Tone.Accent), L("M3,19.6 H21 V21 H3 Z M4,23.6 L5.6,22 L7,22 L5.4,23.6 Z M9,23.6 L10.6,22 L12,22 L10.4,23.6 Z M14,23.6 L15.6,22 L17,22 L15.4,23.6 Z M19,23.6 L20.6,22 L22,22 L20.4,23.6 Z", Tone.Base) };
    /// <summary>Жёсткая заделка.</summary>
    public static readonly IconLayer[] SupportFixed = { L("M3,3 L6,3 L6,21 L3,21 Z M1,5 L3,3 L3,5.2 L1.6,6.6 Z M1,10 L3,8 L3,10.2 L1.6,11.6 Z M1,15 L3,13 L3,15.2 L1.6,16.6 Z", Tone.Accent), L("M6,11 L21,11 L21,13 L6,13 Z", Tone.Base) };
    /// <summary>Скользящая заделка.</summary>
    public static readonly IconLayer[] SupportSlider = { L("M6,4 L18,4 L18,11 L6,11 Z", Tone.Accent), L("M9,12.4 A1.6,1.6 0 1,1 9,15.6 A1.6,1.6 0 1,1 9,12.4 Z M15,12.4 A1.6,1.6 0 1,1 15,15.6 A1.6,1.6 0 1,1 15,12.4 Z M3,17 L21,17 L21,18.6 L3,18.6 Z", Tone.Base) };
    /// <summary>Снять опору.</summary>
    public static readonly IconLayer[] SupportRemove = { L("M12,3 L20,17 L4,17 Z M12,6.6 L7.2,15.4 L16.8,15.4 Z M2,19 L22,19 L22,20.8 L2,20.8 Z", Tone.Base), Badge(Mdi.CloseCircle, Tone.Danger) };
    /// <summary>Сила в узле.</summary>
    public static readonly IconLayer[] NodalLoad = { L("M11,2 L13,2 L13,11 L11,11 Z M7,11 L17,11 L12,16.5 Z", Tone.Load), L("M12,17.8 A2.2,2.2 0 1,1 12,22.2 A2.2,2.2 0 1,1 12,17.8 Z", Tone.Accent) };
    /// <summary>Сила на стержне.</summary>
    public static readonly IconLayer[] PointLoad = { L("M11,2 L13,2 L13,9 L11,9 Z M7.5,9 L16.5,9 L12,14 Z", Tone.Load), L("M2,15.5 L22,15.5 L22,18 L2,18 Z", Tone.Base) };
    /// <summary>Распределённая нагрузка.</summary>
    public static readonly IconLayer[] DistributedLoad = { L("M3,3 L21,3 L21,4.5 L3,4.5 Z M4.25,4.5 L5.75,4.5 L5.75,9 L4.25,9 Z M2.5,9 L7.5,9 L5,12.5 Z M11.25,4.5 L12.75,4.5 L12.75,9 L11.25,9 Z M9.5,9 L14.5,9 L12,12.5 Z M18.25,4.5 L19.75,4.5 L19.75,9 L18.25,9 Z M16.5,9 L21.5,9 L19,12.5 Z", Tone.Load), L("M2,14.5 L22,14.5 L22,17 L2,17 Z", Tone.Base) };
    /// <summary>Пример: вал.</summary>
    public static readonly IconLayer[] ExampleShaft = { L("M2,10 L6,10 L6,14 L2,14 Z M18,10 L22,10 L22,14 L18,14 Z", Tone.Base), L("M6,8 L18,8 L18,16 L6,16 Z", Tone.Accent), L("M4,16 L6,19 L2,19 Z M20,16 L22,19 L18,19 Z", Tone.Load) };
    /// <summary>Единицы: миллиметры.</summary>
    public static readonly IconLayer[] UnitsMm = { L("M2,15 L22,15 L22,19 L2,19 Z M4,19 L4,22 L5,22 L5,19 Z", Tone.Base), L("M3,4 H6.2 L8,9.2 L9.8,4 H13 V12 H11 V7 L9,12 H7 L5,7 V12 H3 Z M14,4 H17.2 L19,9.2 L20.8,4 H24 V12 H22 V7 L20,12 H18 L16,7 V12 H14 Z", Tone.Accent) };
    /// <summary>Единицы: метры.</summary>
    public static readonly IconLayer[] UnitsM = { L("M2,15 L22,15 L22,19 L2,19 Z M4,19 L4,22 L5,22 L5,19 Z M20,19 L20,22 L21,22 L21,19 Z", Tone.Base), L("M7,4 H10.2 L12,9.2 L13.8,4 H17 V12 H15 V7 L13,12 H11 L9,7 V12 H7 Z", Tone.Load) };
    /// <summary>Отчёт PDF.</summary>
    public static readonly IconLayer[] Report = { L("M19 3H5C3.9 3 3 3.9 3 5V19C3 20.1 3.9 21 5 21H19C20.1 21 21 20.1 21 19V5C21 3.9 20.1 3 19 3M9.5 11.5C9.5 12.3 8.8 13 8 13H7V15H5.5V9H8C8.8 9 9.5 9.7 9.5 10.5V11.5M14.5 13.5C14.5 14.3 13.8 15 13 15H10.5V9H13C13.8 9 14.5 9.7 14.5 10.5V13.5M18.5 10.5H17V11.5H18.5V13H17V15H15.5V9H18.5V10.5M12 10.5H13V13.5H12V10.5M7 10.5H8V11.5H7V10.5Z", Tone.Danger) };
    /// <summary>Огибающая эпюр.</summary>
    public static readonly IconLayer[] EnvelopeIcon = { L("M2,11.25 L22,11.25 L22,12.75 L2,12.75 Z", Tone.Base), L("M3,11.25 Q12,-2 21,11.25 Z", Tone.Accent), L("M3,12.75 Q12,21 21,12.75 L19.5,12.75 Q12,18.5 4.5,12.75 Z", Tone.Load) };
    /// <summary>Массив копий.</summary>
    public static readonly IconLayer[] ArrayCopy = { L("M2,7 L8,7 L8,17 L2,17 Z", Tone.Base), L("M9,7 L15,7 L15,17 L9,17 Z M10.4,8.4 L10.4,15.6 L13.6,15.6 L13.6,8.4 Z M16,7 L22,7 L22,17 L16,17 Z M17.4,8.4 L17.4,15.6 L20.6,15.6 L20.6,8.4 Z", Tone.Accent) };
    /// <summary>Зеркало.</summary>
    public static readonly IconLayer[] Mirror = { L("M10,5 L10,19 L2,19 Z", Tone.Base), L("M14,5 L22,19 L14,19 Z M15.4,10 L15.4,17.6 L19.6,17.6 Z", Tone.Accent), L("M11.4,2 L12.6,2 L12.6,5 L11.4,5 Z M11.4,7 L12.6,7 L12.6,10 L11.4,10 Z M11.4,12 L12.6,12 L12.6,15 L11.4,15 Z M11.4,17 L12.6,17 L12.6,20 L11.4,20 Z M11.4,22 L12.6,22 L12.6,23.5 L11.4,23.5 Z", Tone.Load) };
    /// <summary>Переместить.</summary>
    public static readonly IconLayer[] Move = { L("M13,11H18L16.5,9.5L17.92,8.08L21.84,12L17.92,15.92L16.5,14.5L18,13H13V18L14.5,16.5L15.92,17.92L12,21.84L8.08,17.92L9.5,16.5L11,18V13H6L7.5,14.5L6.08,15.92L2.16,12L6.08,8.08L7.5,9.5L6,11H11V6L9.5,7.5L8.08,6.08L12,2.16L15.92,6.08L14.5,7.5L13,6V11Z", Tone.Accent) };
    /// <summary>Форма потери устойчивости.</summary>
    public static readonly IconLayer[] Buckling = { L("M11.4,3 L12.6,3 L12.6,20 L11.4,20 Z M6,20.5 L18,20.5 L18,22 L6,22 Z M9.5,1 L14.5,1 L12,3 Z", Tone.Base), L("M12,3 Q21,11.5 12,20 L10.6,20 Q19,11.5 10.6,3 Z", Tone.Load) };
    /// <summary>Собственный вес.</summary>
    public static readonly IconLayer[] SelfWeight = { L("M7,9 L17,9 L20,21 L4,21 Z M10.5,14 L13.5,14 L13.5,17 L10.5,17 Z", Tone.Accent), L("M9.2,6 A2.8,2.8 0 1,1 14.8,6 A2.8,2.8 0 1,1 9.2,6 Z M10.6,6 A1.4,1.4 0 1,0 13.4,6 A1.4,1.4 0 1,0 10.6,6 Z", Tone.Base) };
    /// <summary>Новое загружение.</summary>
    public static readonly IconLayer[] LoadCase = { L(Mdi.LayersOutline, Tone.Base), Badge(Mdi.PlusCircle, Tone.Accent) };
    /// <summary>Новое сочетание.</summary>
    public static readonly IconLayer[] Combination = { L(Mdi.LayersTripleOutline, Tone.Base), Badge(Mdi.PlusCircle, Tone.Accent) };
    /// <summary>Таблица.</summary>
    public static readonly IconLayer[] Table = { L("M3,3 L21,3 L21,9 L3,9 Z", Tone.Accent), L(Mdi.TableLarge, Tone.Base) };
    /// <summary>Сортамент.</summary>
    public static readonly IconLayer[] Catalog = { L(Mdi.BookOpenVariant, Tone.Accent) };
    /// <summary>Прямоугольное сечение.</summary>
    public static readonly IconLayer[] Rectangle = { L("M6.5,3.5 L17.5,3.5 L17.5,20.5 L6.5,20.5 Z", Tone.Accent), L("M5,2 L19,2 L19,22 L5,22 Z M6.5,3.5 L6.5,20.5 L17.5,20.5 L17.5,3.5 Z", Tone.Base) };
    /// <summary>Круглое сечение.</summary>
    public static readonly IconLayer[] Circle = { L("M12,3.4000000000000004 A8.6,8.6 0 1,1 12,20.6 A8.6,8.6 0 1,1 12,3.4000000000000004 Z", Tone.Accent), L("M12,2 A10,10 0 1,1 12,22 A10,10 0 1,1 12,2 Z M12,3.4000000000000004 A8.6,8.6 0 1,0 12,20.6 A8.6,8.6 0 1,0 12,3.4000000000000004 Z", Tone.Base) };
    /// <summary>Круглая труба.</summary>
    public static readonly IconLayer[] Pipe = { L("M12,3.4000000000000004 A8.6,8.6 0 1,1 12,20.6 A8.6,8.6 0 1,1 12,3.4000000000000004 Z M12,7 A5,5 0 1,0 12,17 A5,5 0 1,0 12,7 Z", Tone.Accent), L("M12,2 A10,10 0 1,1 12,22 A10,10 0 1,1 12,2 Z M12,3.4000000000000004 A8.6,8.6 0 1,0 12,20.6 A8.6,8.6 0 1,0 12,3.4000000000000004 Z", Tone.Base) };
    /// <summary>Прямоугольная труба.</summary>
    public static readonly IconLayer[] RectTube = { L("M3.6,3.6 L20.4,3.6 L20.4,20.4 L3.6,20.4 Z M7,7 L7,17 L17,17 L17,7 Z", Tone.Accent), L("M2,2 L22,2 L22,22 L2,22 Z M3.6,3.6 L3.6,20.4 L20.4,20.4 L20.4,3.6 Z", Tone.Base) };
    /// <summary>Материалы.</summary>
    public static readonly IconLayer[] Material = { L(Mdi.Cube, Tone.Accent) };
    /// <summary>Подобрать профиль.</summary>
    public static readonly IconLayer[] SelectProfile = { L(Mdi.AutoFix, Tone.Load) };
    /// <summary>Схема без эпюр.</summary>
    public static readonly IconLayer[] Scheme = { L(Mdi.VectorPolyline, Tone.Base) };
    /// <summary>Эпюра N.</summary>
    public static readonly IconLayer[] DiagramN = { L("M3,8 L21,8 L21,14 L3,14 Z M11.25,9 L12.75,9 L12.75,10.25 L14,10.25 L14,11.75 L12.75,11.75 L12.75,13 L11.25,13 L11.25,11.75 L10,11.75 L10,10.25 L11.25,10.25 Z", Tone.Accent), L("M2,14 L22,14 L22,15.5 L2,15.5 Z", Tone.Base) };
    /// <summary>Эпюра Q.</summary>
    public static readonly IconLayer[] DiagramQ = { L("M3,5 L12,5 L12,11.25 L3,11.25 Z M12,12.75 L21,12.75 L21,19 L12,19 Z", Tone.Accent), L("M2,11.25 L22,11.25 L22,12.75 L2,12.75 Z", Tone.Base) };
    /// <summary>Эпюра M.</summary>
    public static readonly IconLayer[] DiagramM = { L("M3,6.5 Q12,25 21,6.5 Z", Tone.Accent), L("M2,5 L22,5 L22,6.5 L2,6.5 Z", Tone.Base) };
    /// <summary>Деформированная схема.</summary>
    public static readonly IconLayer[] Deformed = { L("M2,6 L22,6 L22,7 L2,7 Z", Tone.Base), L("M2,8.5 Q12,22 22,8.5 L22,11 Q12,24.5 2,11 Z", Tone.Accent) };
    /// <summary>Реакции опор.</summary>
    public static readonly IconLayer[] Reactions = { L("M11,8 L13,8 L13,16.5 L11,16.5 Z M6.5,8 L17.5,8 L12,2 Z", Tone.Ok), L("M2,19 L22,19 L22,20.8 L2,20.8 Z", Tone.Base) };
    /// <summary>Показ нагрузок.</summary>
    public static readonly IconLayer[] Loads = { L("M11,2 L13,2 L13,9 L11,9 Z M7.5,9 L16.5,9 L12,14 Z", Tone.Load), L("M2,15.5 L22,15.5 L22,18 L2,18 Z", Tone.Base) };
    /// <summary>Крупнее.</summary>
    public static readonly IconLayer[] ZoomIn = { L(Mdi.MagnifyPlusOutline, Tone.Base) };
    /// <summary>Мельче.</summary>
    public static readonly IconLayer[] ZoomOut = { L(Mdi.MagnifyMinusOutline, Tone.Base) };
    /// <summary>Перемещения.</summary>
    public static readonly IconLayer[] Displacements = { L(Mdi.ArrowExpandAll, Tone.Accent) };
    /// <summary>Проверка прочности.</summary>
    public static readonly IconLayer[] Strength = { L(Mdi.Gauge, Tone.Load) };
    /// <summary>Показать всё.</summary>
    public static readonly IconLayer[] Fit = { L(Mdi.FitToScreenOutline, Tone.Base) };
    /// <summary>Номера узлов.</summary>
    public static readonly IconLayer[] NodeIds = { L(Mdi.Numeric1BoxOutline, Tone.Base) };
    /// <summary>Номера стержней.</summary>
    public static readonly IconLayer[] BarIds = { L(Mdi.LabelOutline, Tone.Base) };
    /// <summary>Сетка.</summary>
    public static readonly IconLayer[] Grid = { L(Mdi.Grid, Tone.Base) };
    /// <summary>Правила знаков.</summary>
    public static readonly IconLayer[] Signs = { L(Mdi.PlusMinusVariant, Tone.Accent) };
    /// <summary>Клавиши.</summary>
    public static readonly IconLayer[] Keyboard = { L(Mdi.KeyboardOutline, Tone.Base) };
    /// <summary>Температура.</summary>
    public static readonly IconLayer[] Temperature = { L("M10,3 A2,2 0 0,1 14,3 V13.5 A4.5,4.5 0 1,1 10,13.5 Z M11.5,3.2 V14.6 A3,3 0 1,0 12.5,14.6 V3.2 A0.5,0.5 0 0,0 11.5,3.2 Z", Tone.Base), L("M11.5,8 H12.5 V15.2 A2.4,2.4 0 1,1 11.5,15.2 Z", Tone.Danger), L("M16,5 H20 V6.4 H16 Z M16,8.5 H19 V9.9 H16 Z M16,12 H20 V13.4 H16 Z", Tone.Accent) };
    /// <summary>Смещение (осадка) опоры.</summary>
    public static readonly IconLayer[] Settlement = { L("M8,3 L14,13 L2,13 Z M8,5.8 L4.6,11.6 L11.4,11.6 Z M1,15 H15 V16.6 H1 Z", Tone.Accent), L("M17.2,4 H18.8 V15 H17.2 Z M14.5,14 H21.5 L18,20 Z", Tone.Load) };

    /// <summary>Детали машин: болт (головка и стержень с резьбой).</summary>
    public static readonly IconLayer[] Bolt = { L("M5,3 H19 L21,6.5 L19,10 H5 L3,6.5 Z", Tone.Accent), L("M9,10 H15 V21 H9 Z", Tone.Base), L("M9,12.5 L15,11.5 V12.7 L9,13.7 Z M9,15.5 L15,14.5 V15.7 L9,16.7 Z M9,18.5 L15,17.5 V18.7 L9,19.7 Z", Tone.Load) };

    // ---- Модуль «Вал» ----
    /// <summary>Модуль «Вал»: ступенчатый вал с осью.</summary>
    public static readonly IconLayer[] ShaftModule = { L("M1,10 H6 V7.5 H16 V9 H23 V15 H16 V16.5 H6 V14 H1 Z", Tone.Accent), L("M0.5,11.4 H23.5 V12.6 H0.5 Z", Tone.Load) };
    /// <summary>Ступень вала.</summary>
    public static readonly IconLayer[] ShaftStep = { L("M2,9 H10 V6 H22 V18 H10 V15 H2 Z", Tone.Accent), Badge(Mdi.PlusCircle, Tone.Load) };
    /// <summary>Шпоночный паз.</summary>
    public static readonly IconLayer[] Keyway = { L("M2,7 H22 V19 H2 Z M7.5,7 V10.5 H16.5 V7 Z", Tone.Base), L("M7.5,7 H16.5 V10.5 H7.5 Z", Tone.Load) };
    /// <summary>Шлицы.</summary>
    public static readonly IconLayer[] Spline = { L("M2,9 H22 V19 H2 Z", Tone.Base), L("M2,6 H4.5 V9 H2 Z M7,6 H9.5 V9 H7 Z M12,6 H14.5 V9 H12 Z M17,6 H19.5 V9 H17 Z", Tone.Accent) };
    /// <summary>Посадка с натягом.</summary>
    public static readonly IconLayer[] PressFit = { L("M2,9.5 H22 V14.5 H2 Z", Tone.Base), L("M7,4 H17 V9.5 H7 Z M7,14.5 H17 V20 H7 Z", Tone.Accent) };
    /// <summary>Канавка под стопорное кольцо.</summary>
    public static readonly IconLayer[] RingGroove = { L("M2,7 H10.5 V10 H13.5 V7 H22 V17 H13.5 V14 H10.5 V17 H2 Z", Tone.Base), L("M10.5,4 H13.5 V10 H10.5 Z", Tone.Load) };
    /// <summary>Подшипник.</summary>
    public static readonly IconLayer[] Bearing = { L("M12,2 A10,10 0 1,1 12,22 A10,10 0 1,1 12,2 Z M12,4 A8,8 0 1,0 12,20 A8,8 0 1,0 12,4 Z M12,7.5 A4.5,4.5 0 1,1 12,16.5 A4.5,4.5 0 1,1 12,7.5 Z M12,9.3 A2.7,2.7 0 1,0 12,14.7 A2.7,2.7 0 1,0 12,9.3 Z", Tone.Accent), L("M12,4.2 A1.6,1.6 0 1,1 12,7.4 A1.6,1.6 0 1,1 12,4.2 Z M12,16.6 A1.6,1.6 0 1,1 12,19.8 A1.6,1.6 0 1,1 12,16.6 Z M4.2,12 A1.6,1.6 0 1,1 7.4,12 A1.6,1.6 0 1,1 4.2,12 Z M16.6,12 A1.6,1.6 0 1,1 19.8,12 A1.6,1.6 0 1,1 16.6,12 Z", Tone.Base) };
    /// <summary>Зубчатое колесо (силы в зацеплении).</summary>
    public static readonly IconLayer[] Gear = { L("M10.5,1.5 H13.5 L14,4.2 L16.4,5.2 L18.6,3.6 L20.4,5.4 L18.8,7.6 L19.8,10 L22.5,10.5 V13.5 L19.8,14 L18.8,16.4 L20.4,18.6 L18.6,20.4 L16.4,18.8 L14,19.8 L13.5,22.5 H10.5 L10,19.8 L7.6,18.8 L5.4,20.4 L3.6,18.6 L5.2,16.4 L4.2,14 L1.5,13.5 V10.5 L4.2,10 L5.2,7.6 L3.6,5.4 L5.4,3.6 L7.6,5.2 L10,4.2 Z M12,8 A4,4 0 1,0 12,16 A4,4 0 1,0 12,8 Z", Tone.Accent), L("M12,10 A2,2 0 1,1 12,14 A2,2 0 1,1 12,10 Z", Tone.Load) };
    /// <summary>Нагрузка на вал (силы и момент).</summary>
    public static readonly IconLayer[] ShaftLoad = { L("M2,15 H22 V19 H2 Z", Tone.Base), L("M11,2 H13 V9 H11 Z M7.5,9 H16.5 L12,14 Z", Tone.Load) };

    /// <summary>Последние файлы.</summary>
    // ---- Дерево модели (16 px, без бейджей) ----
    public static readonly IconLayer[] TreeModel = { L(Mdi.VectorPolyline, Tone.Accent) };
    public static readonly IconLayer[] TreeFolder = { L("M10,4 H4 C2.9,4 2,4.9 2,6 V18 C2,19.1 2.9,20 4,20 H20 C21.1,20 22,19.1 22,18 V8 C22,6.9 21.1,6 20,6 H12 Z", Tone.Load) };
    public static readonly IconLayer[] TreeAnalysis = { L("M3,19 H21 V21 H3 Z", Tone.Base), L("M5,17 L9,7 L13,13 L17,4 L19,5 L13.4,17.2 L9.4,11.2 L6.8,17.8 Z", Tone.Accent) };
    public static readonly IconLayer[] TreeCase = { L(Mdi.LayersOutline, Tone.Load) };
    public static readonly IconLayer[] TreeCombo = { L(Mdi.LayersTripleOutline, Tone.Accent) };
    public static readonly IconLayer[] TreeSolution = { L("M4,3 H20 V21 H4 Z M6,5 V19 H18 V5 Z", Tone.Base), L("M7.5,12.5 L9,11 L11,13 L15.5,8.5 L17,10 L11,16 Z", Tone.Ok) };
    public static readonly IconLayer[] TreeCheck = { L(Mdi.Gauge, Tone.Ok) };
    public static readonly IconLayer[] ShaftStep1 = { L("M2,9 H10 V6 H22 V18 H10 V15 H2 Z", Tone.Accent) };
    public static readonly IconLayer[] TreeProject = { L(Mdi.FileOutline, Tone.Base) };
    public static readonly IconLayer[] TreeGeometry = { L("M3,4 H21 V7.5 H3 Z M3.5,7.5 H7 V21 H3.5 Z M17,7.5 H20.5 V21 H17 Z", Tone.Accent) };
    public static readonly IconLayer[] TreeSection = { L("M4,3 H20 V6.5 H13.6 V17.5 H20 V21 H4 V17.5 H10.4 V6.5 H4 Z", Tone.Accent) };
    public static readonly IconLayer[] TreeSettings = Gear;
    public static readonly IconLayer[] TreeInfo = { L("M12,2 A10,10 0 1,1 11.99,2 Z", Tone.Accent), L("M10.8,10 H13.2 V18 H10.8 Z M10.8,5.5 H13.2 V8 H10.8 Z", Tone.Base) };

    public static readonly IconLayer[] Recent = { L(Mdi.FileOutline, Tone.Base), Badge("M12,2A10,10 0 1,0 22,12A10,10 0 0,0 12,2M16.2,16.2L11,13V7H12.5V12.2L17,14.9L16.2,16.2Z", Tone.Accent) };

    /// <summary>Справка.</summary>
    public static readonly IconLayer[] Help = { L(Mdi.HelpCircle, Tone.Accent) };
}

/// <summary>Исходные контуры Material Design Icons (@mdi/svg 7.4.47, Apache 2.0).</summary>
public static class Mdi
{
    public const string FileOutline = "M14,2H6A2,2 0 0,0 4,4V20A2,2 0 0,0 6,22H18A2,2 0 0,0 20,20V8L14,2M18,20H6V4H13V9H18V20Z";
    public const string FolderOpen = "M19,20H4C2.89,20 2,19.1 2,18V6C2,4.89 2.89,4 4,4H10L12,6H19A2,2 0 0,1 21,8H21L4,8V18L6.14,10H23.21L20.93,18.5C20.7,19.37 19.92,20 19,20Z";
    public const string ContentSave = "M15,9H5V5H15M12,19A3,3 0 0,1 9,16A3,3 0 0,1 12,13A3,3 0 0,1 15,16A3,3 0 0,1 12,19M17,3H5C3.89,3 3,3.9 3,5V19A2,2 0 0,0 5,21H19A2,2 0 0,0 21,19V7L17,3Z";
    public const string Pencil = "M20.71,7.04C21.1,6.65 21.1,6 20.71,5.63L18.37,3.29C18,2.9 17.35,2.9 16.96,3.29L15.12,5.12L18.87,8.87M3,17.25V21H6.75L17.81,9.93L14.06,6.18L3,17.25Z";
    public const string PlusCircle = "M17,13H13V17H11V13H7V11H11V7H13V11H17M12,2A10,10 0 0,0 2,12A10,10 0 0,0 12,22A10,10 0 0,0 22,12A10,10 0 0,0 12,2Z";
    public const string CloseCircle = "M12,2C17.53,2 22,6.47 22,12C22,17.53 17.53,22 12,22C6.47,22 2,17.53 2,12C2,6.47 6.47,2 12,2M15.59,7L12,10.59L8.41,7L7,8.41L10.59,12L7,15.59L8.41,17L12,13.41L15.59,17L17,15.59L13.41,12L17,8.41L15.59,7Z";
    public const string TableLarge = "M4,3H20A2,2 0 0,1 22,5V20A2,2 0 0,1 20,22H4A2,2 0 0,1 2,20V5A2,2 0 0,1 4,3M4,7V10H8V7H4M10,7V10H14V7H10M20,10V7H16V10H20M4,12V15H8V12H4M4,20H8V17H4V20M10,12V15H14V12H10M10,20H14V17H10V20M20,20V17H16V20H20M20,12H16V15H20V12Z";
    public const string ArrowRightBold = "M4,15V9H12V4.16L19.84,12L12,19.84V15H4Z";
    public const string LayersOutline = "M12,18.54L19.37,12.8L21,14.07L12,21.07L3,14.07L4.62,12.81L12,18.54M12,16L3,9L12,2L21,9L12,16M12,4.53L6.26,9L12,13.47L17.74,9L12,4.53Z";
    public const string LayersTripleOutline = "M12 16.54L19.37 10.8L21 12.07L12 19.07L3 12.07L4.62 10.81L12 16.54M12 14L3 7L12 0L21 7L12 14M12 2.53L6.26 7L12 11.47L17.74 7L12 2.53M12 21.47L19.37 15.73L21 17L12 24L3 17L4.62 15.74L12 21.47";
    public const string Cube = "M21,16.5C21,16.88 20.79,17.21 20.47,17.38L12.57,21.82C12.41,21.94 12.21,22 12,22C11.79,22 11.59,21.94 11.43,21.82L3.53,17.38C3.21,17.21 3,16.88 3,16.5V7.5C3,7.12 3.21,6.79 3.53,6.62L11.43,2.18C11.59,2.06 11.79,2 12,2C12.21,2 12.41,2.06 12.57,2.18L20.47,6.62C20.79,6.79 21,7.12 21,7.5V16.5M12,4.15L6.04,7.5L12,10.85L17.96,7.5L12,4.15Z";
    public const string AutoFix = "M7.5,5.6L5,7L6.4,4.5L5,2L7.5,3.4L10,2L8.6,4.5L10,7L7.5,5.6M19.5,15.4L22,14L20.6,16.5L22,19L19.5,17.6L17,19L18.4,16.5L17,14L19.5,15.4M22,2L20.6,4.5L22,7L19.5,5.6L17,7L18.4,4.5L17,2L19.5,3.4L22,2M13.34,12.78L15.78,10.34L13.66,8.22L11.22,10.66L13.34,12.78M14.37,7.29L16.71,9.63C17.1,10 17.1,10.65 16.71,11.04L5.04,22.71C4.65,23.1 4,23.1 3.63,22.71L1.29,20.37C0.9,20 0.9,19.35 1.29,18.96L12.96,7.29C13.35,6.9 14,6.9 14.37,7.29Z";
    public const string Gauge = "M12,2A10,10 0 0,0 2,12A10,10 0 0,0 12,22A10,10 0 0,0 22,12A10,10 0 0,0 12,2M12,4A8,8 0 0,1 20,12C20,14.4 19,16.5 17.3,18C15.9,16.7 14,16 12,16C10,16 8.2,16.7 6.7,18C5,16.5 4,14.4 4,12A8,8 0 0,1 12,4M14,5.89C13.62,5.9 13.26,6.15 13.1,6.54L11.81,9.77L11.71,10C11,10.13 10.41,10.6 10.14,11.26C9.73,12.29 10.23,13.45 11.26,13.86C12.29,14.27 13.45,13.77 13.86,12.74C14.12,12.08 14,11.32 13.57,10.76L13.67,10.5L14.96,7.29L14.97,7.26C15.17,6.75 14.92,6.17 14.41,5.96C14.28,5.91 14.15,5.89 14,5.89M10,6A1,1 0 0,0 9,7A1,1 0 0,0 10,8A1,1 0 0,0 11,7A1,1 0 0,0 10,6M7,9A1,1 0 0,0 6,10A1,1 0 0,0 7,11A1,1 0 0,0 8,10A1,1 0 0,0 7,9M17,9A1,1 0 0,0 16,10A1,1 0 0,0 17,11A1,1 0 0,0 18,10A1,1 0 0,0 17,9Z";
    public const string BookOpenVariant = "M12 21.5C10.65 20.65 8.2 20 6.5 20C4.85 20 3.15 20.3 1.75 21.05C1.65 21.1 1.6 21.1 1.5 21.1C1.25 21.1 1 20.85 1 20.6V6C1.6 5.55 2.25 5.25 3 5C4.11 4.65 5.33 4.5 6.5 4.5C8.45 4.5 10.55 4.9 12 6C13.45 4.9 15.55 4.5 17.5 4.5C18.67 4.5 19.89 4.65 21 5C21.75 5.25 22.4 5.55 23 6V20.6C23 20.85 22.75 21.1 22.5 21.1C22.4 21.1 22.35 21.1 22.25 21.05C20.85 20.3 19.15 20 17.5 20C15.8 20 13.35 20.65 12 21.5M12 8V19.5C13.35 18.65 15.8 18 17.5 18C18.7 18 19.9 18.15 21 18.5V7C19.9 6.65 18.7 6.5 17.5 6.5C15.8 6.5 13.35 7.15 12 8M13 11.5C14.11 10.82 15.6 10.5 17.5 10.5C18.41 10.5 19.26 10.59 20 10.78V9.23C19.13 9.08 18.29 9 17.5 9C15.73 9 14.23 9.28 13 9.84V11.5M17.5 11.67C15.79 11.67 14.29 11.93 13 12.46V14.15C14.11 13.5 15.6 13.16 17.5 13.16C18.54 13.16 19.38 13.24 20 13.4V11.9C19.13 11.74 18.29 11.67 17.5 11.67M20 14.57C19.13 14.41 18.29 14.33 17.5 14.33C15.67 14.33 14.17 14.6 13 15.13V16.82C14.11 16.16 15.6 15.83 17.5 15.83C18.54 15.83 19.38 15.91 20 16.07V14.57Z";
    public const string CursorDefaultOutline = "M10.07,14.27C10.57,14.03 11.16,14.25 11.4,14.75L13.7,19.74L15.5,18.89L13.19,13.91C12.95,13.41 13.17,12.81 13.67,12.58L13.95,12.5L16.25,12.05L8,5.12V15.9L9.82,14.43L10.07,14.27M13.64,21.97C13.14,22.21 12.54,22 12.31,21.5L10.13,16.76L7.62,18.78C7.45,18.92 7.24,19 7,19A1,1 0 0,1 6,18V3A1,1 0 0,1 7,2C7.24,2 7.47,2.09 7.64,2.23L7.65,2.22L19.14,11.86C19.57,12.22 19.62,12.85 19.27,13.27C19.12,13.45 18.91,13.57 18.7,13.61L15.54,14.23L17.74,18.96C18,19.46 17.76,20.05 17.26,20.28L13.64,21.97Z";
    public const string VectorPolyline = "M2 3V9H4.95L6.95 15H6V21H12V16.41L17.41 11H22V5H16V9.57L10.59 15H9.06L7.06 9H8V3M4 5H6V7H4M18 7H20V9H18M8 17H10V19H8Z";
    public const string Bridge = "M7,14V10.91C6.28,10.58 5.61,10.18 5,9.71V14H7M5,18H3V16H1V14H3V7H5V8.43C6.8,10 9.27,11 12,11C14.73,11 17.2,10 19,8.43V7H21V14H23V16H21V18H19V16H5V18M17,10.91V14H19V9.71C18.39,10.18 17.72,10.58 17,10.91M16,14V11.32C15.36,11.55 14.69,11.72 14,11.84V14H16M13,14V11.96L12,12L11,11.96V14H13M10,14V11.84C9.31,11.72 8.64,11.55 8,11.32V14H10Z";
    public const string HomeRoof = "M19 16H22L12 7L2 16H5L12 9.69L19 16M7 8.81V7H4V11.5L7 8.81Z";
    public const string TransmissionTower = "M8.28,5.45L6.5,4.55L7.76,2H16.23L17.5,4.55L15.72,5.44L15,4H9L8.28,5.45M18.62,8H14.09L13.3,5H10.7L9.91,8H5.38L4.1,10.55L5.89,11.44L6.62,10H17.38L18.1,11.45L19.89,10.56L18.62,8M17.77,22H15.7L15.46,21.1L12,15.9L8.53,21.1L8.3,22H6.23L9.12,11H11.19L10.83,12.35L12,14.1L13.16,12.35L12.81,11H14.88L17.77,22M11.4,15L10.5,13.65L9.32,18.13L11.4,15M14.68,18.12L13.5,13.64L12.6,15L14.68,18.12Z";
    public const string PlusMinusVariant = "M3 7H6V4H8V7H11V9H8V12H6V9H3V7M13 15H21V17H13V15M16.04 3H18.35L7.96 21H5.65L16.04 3Z";
    public const string KeyboardOutline = "M4,5A2,2 0 0,0 2,7V17A2,2 0 0,0 4,19H20A2,2 0 0,0 22,17V7A2,2 0 0,0 20,5H4M4,7H20V17H4V7M5,8V10H7V8H5M8,8V10H10V8H8M11,8V10H13V8H11M14,8V10H16V8H14M17,8V10H19V8H17M5,11V13H7V11H5M8,11V13H10V11H8M11,11V13H13V11H11M14,11V13H16V11H14M17,11V13H19V11H17M8,14V16H16V14H8Z";
    public const string HelpCircle = "M15.07,11.25L14.17,12.17C13.45,12.89 13,13.5 13,15H11V14.5C11,13.39 11.45,12.39 12.17,11.67L13.41,10.41C13.78,10.05 14,9.55 14,9C14,7.89 13.1,7 12,7A2,2 0 0,0 10,9H8A4,4 0 0,1 12,5A4,4 0 0,1 16,9C16,9.88 15.64,10.67 15.07,11.25M13,19H11V17H13M12,2A10,10 0 0,0 2,12A10,10 0 0,0 12,22A10,10 0 0,0 22,12C22,6.47 17.5,2 12,2Z";
    public const string FitToScreenOutline = "M17 4H20C21.1 4 22 4.9 22 6V8H20V6H17V4M4 8V6H7V4H4C2.9 4 2 4.9 2 6V8H4M20 16V18H17V20H20C21.1 20 22 19.1 22 18V16H20M7 18H4V16H2V18C2 19.1 2.9 20 4 20H7V18M16 10V14H8V10H16M18 8H6V16H18V8Z";
    public const string Numeric1BoxOutline = "M19,19H5V5H19M19,3H5A2,2 0 0,0 3,5V19A2,2 0 0,0 5,21H19A2,2 0 0,0 21,19V5A2,2 0 0,0 19,3M12,17H14V7H10V9H12";
    public const string LabelOutline = "M16,17H5V7H16L19.55,12M17.63,5.84C17.27,5.33 16.67,5 16,5H5A2,2 0 0,0 3,7V17A2,2 0 0,0 5,19H16C16.67,19 17.27,18.66 17.63,18.15L22,12L17.63,5.84Z";
    public const string Grid = "M10,4V8H14V4H10M16,4V8H20V4H16M16,10V14H20V10H16M16,16V20H20V16H16M14,20V16H10V20H14M8,20V16H4V20H8M8,14V10H4V14H8M8,8V4H4V8H8M10,14H14V10H10V14M4,2H20A2,2 0 0,1 22,4V20A2,2 0 0,1 20,22H4C2.92,22 2,21.1 2,20V4A2,2 0 0,1 4,2Z";
    public const string ArrowExpandAll = "M9.5,13.09L10.91,14.5L6.41,19H10V21H3V14H5V17.59L9.5,13.09M10.91,9.5L9.5,10.91L5,6.41V10H3V3H10V5H6.41L10.91,9.5M14.5,13.09L19,17.59V14H21V21H14V19H17.59L13.09,14.5L14.5,13.09M13.09,9.5L17.59,5H14V3H21V10H19V6.41L14.5,10.91L13.09,9.5Z";
    public const string Undo = "M12.5,8C9.85,8 7.45,9 5.6,10.6L2,7V16H11L7.38,12.38C8.77,11.22 10.54,10.5 12.5,10.5C16.04,10.5 19.05,12.81 20.1,16L22.47,15.22C21.08,11.03 17.15,8 12.5,8Z";
    public const string Redo = "M18.4,10.6C16.55,9 14.15,8 11.5,8C6.85,8 2.92,11.03 1.54,15.22L3.9,16C4.95,12.81 7.95,10.5 11.5,10.5C13.45,10.5 15.23,11.22 16.62,12.38L13,16H22V7L18.4,10.6Z";
    public const string DeleteOutline = "M6,19A2,2 0 0,0 8,21H16A2,2 0 0,0 18,19V7H6V19M8,9H16V19H8V9M15.5,4L14.5,3H9.5L8.5,4H5V6H19V4H15.5Z";
    public const string ExitToApp = "M19,3H5C3.89,3 3,3.89 3,5V9H5V5H19V19H5V15H3V19A2,2 0 0,0 5,21H19A2,2 0 0,0 21,19V5C21,3.89 20.1,3 19,3M10.08,15.58L11.5,17L16.5,12L11.5,7L10.08,8.41L12.67,11H3V13H12.67L10.08,15.58Z";
    public const string MagnifyPlusOutline = "M15.5,14L20.5,19L19,20.5L14,15.5V14.71L13.73,14.43C12.59,15.41 11.11,16 9.5,16A6.5,6.5 0 0,1 3,9.5A6.5,6.5 0 0,1 9.5,3A6.5,6.5 0 0,1 16,9.5C16,11.11 15.41,12.59 14.43,13.73L14.71,14H15.5M9.5,14C12,14 14,12 14,9.5C14,7 12,5 9.5,5C7,5 5,7 5,9.5C5,12 7,14 9.5,14M12,10H10V12H9V10H7V9H9V7H10V9H12V10Z";
    public const string MagnifyMinusOutline = "M15.5,14H14.71L14.43,13.73C15.41,12.59 16,11.11 16,9.5A6.5,6.5 0 0,0 9.5,3A6.5,6.5 0 0,0 3,9.5A6.5,6.5 0 0,0 9.5,16C11.11,16 12.59,15.41 13.73,14.43L14,14.71V15.5L19,20.5L20.5,19L15.5,14M9.5,14C7,14 5,12 5,9.5C5,7 7,5 9.5,5C12,5 14,7 14,9.5C14,12 12,14 9.5,14M7,9H12V10H7V9Z";
}
