namespace Sopromat.Core.Model;

/// <summary>
/// Геометрия нагрузок на стержень: направления и перевод между местными и глобальными осями.
/// Единственное место, где это определено, — используется расчётом, редактированием и отрисовкой.
/// </summary>
public static class LoadGeometry
{
    /// <summary>Глобальные координаты вектора, заданного в местных осях стержня (cos, sin — направление оси x).</summary>
    public static (double x, double y) ToGlobal(double lx, double ly, double cos, double sin) =>
        (lx * cos - ly * sin, lx * sin + ly * cos);

    /// <summary>Местные координаты вектора, заданного в глобальных осях.</summary>
    public static (double x, double y) ToLocal(double gx, double gy, double cos, double sin) =>
        (gx * cos + gy * sin, -gx * sin + gy * cos);

    /// <summary>Единичный вектор направления распределённой нагрузки в глобальных осях.</summary>
    public static (double x, double y) Direction(LoadDirection direction, double cos, double sin) => direction switch
    {
        LoadDirection.GlobalX => (1, 0),
        LoadDirection.GlobalY => (0, 1),
        LoadDirection.LocalX => (cos, sin),
        _ => (-sin, cos),
    };

    /// <summary>
    /// Множитель перехода от интенсивности «на проекцию» к интенсивности на длину стержня.
    /// Для нагрузки без признака Projected и для местных направлений равен 1.
    /// </summary>
    public static double ProjectionFactor(BarDistributedLoad load, double cos, double sin) =>
        !load.Projected ? 1
        : load.Direction == LoadDirection.GlobalY ? Math.Abs(cos)
        : load.Direction == LoadDirection.GlobalX ? Math.Abs(sin)
        : 1;

    /// <summary>Сила сосредоточенной нагрузки в глобальных осях.</summary>
    public static (double x, double y) GlobalForce(BarPointLoad load, double cos, double sin) =>
        load.Axes == LoadAxes.Local ? ToGlobal(load.Fx, load.Fy, cos, sin) : (load.Fx, load.Fy);

    /// <summary>Сила сосредоточенной нагрузки в местных осях стержня.</summary>
    public static (double x, double y) LocalForce(BarPointLoad load, double cos, double sin) =>
        load.Axes == LoadAxes.Local ? (load.Fx, load.Fy) : ToLocal(load.Fx, load.Fy, cos, sin);
}
