namespace Sopromat.Core.Model;

// Все величины внутри ядра — в СИ: м, Н, Па, рад.
// Глобальные оси: X вправо, Y вверх, поворот Rz положителен против часовой стрелки.

/// <summary>Узел расчётной схемы.</summary>
public sealed class Node
{
    public int Id { get; set; }
    public double X { get; set; }
    public double Y { get; set; }

    public Node() { }
    public Node(int id, double x, double y) { Id = id; X = x; Y = y; }
}

/// <summary>Материал (линейно-упругий).</summary>
public sealed class Material
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Модуль упругости E, Па.</summary>
    public double E { get; set; }

    public Material() { }
    public Material(int id, string name, double e) { Id = id; Name = name; E = e; }

    /// <summary>Сталь, E = 2.06·10⁵ МПа (СП 16.13330).</summary>
    public static Material Steel(int id = 1) => new(id, "Сталь", 2.06e11);
}

/// <summary>Поперечное сечение. На этапе 1 нужны только A и I.</summary>
public sealed class Section
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Площадь A, м².</summary>
    public double A { get; set; }
    /// <summary>Момент инерции относительно оси изгиба I, м⁴.</summary>
    public double I { get; set; }

    public Section() { }
    public Section(int id, string name, double a, double i) { Id = id; Name = name; A = a; I = i; }

    public static Section Rectangle(int id, double b, double h) =>
        new(id, $"Прямоугольник {b * 1e3:0.#}×{h * 1e3:0.#} мм", b * h, b * h * h * h / 12.0);

    public static Section Circle(int id, double d) =>
        new(id, $"Круг d={d * 1e3:0.#} мм", Math.PI * d * d / 4.0, Math.PI * Math.Pow(d, 4) / 64.0);

    public static Section Pipe(int id, double outerDiameter, double wall)
    {
        double d = outerDiameter, di = outerDiameter - 2 * wall;
        return new(id, $"Труба {d * 1e3:0.#}×{wall * 1e3:0.#} мм",
            Math.PI * (d * d - di * di) / 4.0,
            Math.PI * (Math.Pow(d, 4) - Math.Pow(di, 4)) / 64.0);
    }
}

/// <summary>
/// Стержень. Направление местной оси x — от начального узла к конечному,
/// местная ось y повёрнута от x на 90° против часовой стрелки.
/// Шарнир на конце освобождает изгибающий момент. Шарниры на обоих концах — ферменный стержень.
/// </summary>
public sealed class Bar
{
    public int Id { get; set; }
    public int StartNodeId { get; set; }
    public int EndNodeId { get; set; }
    public int MaterialId { get; set; }
    public int SectionId { get; set; }
    public bool StartHinge { get; set; }
    public bool EndHinge { get; set; }

    public bool IsTruss => StartHinge && EndHinge;

    public Bar() { }
    public Bar(int id, int startNodeId, int endNodeId, int materialId, int sectionId,
        bool startHinge = false, bool endHinge = false)
    {
        Id = id; StartNodeId = startNodeId; EndNodeId = endNodeId;
        MaterialId = materialId; SectionId = sectionId;
        StartHinge = startHinge; EndHinge = endHinge;
    }
}

/// <summary>
/// Опора в узле. Связи задаются в осях опоры, повёрнутых на <see cref="Angle"/> относительно глобальных.
/// Упругие связи (пружины) действуют по незакреплённым направлениям.
/// </summary>
public sealed class Support
{
    public int NodeId { get; set; }
    /// <summary>Связь по оси x опоры.</summary>
    public bool FixX { get; set; }
    /// <summary>Связь по оси y опоры.</summary>
    public bool FixY { get; set; }
    /// <summary>Связь от поворота.</summary>
    public bool FixRz { get; set; }
    /// <summary>Поворот осей опоры относительно глобальных, градусы (против часовой стрелки).</summary>
    public double Angle { get; set; }
    /// <summary>Жёсткость пружины по оси x опоры, Н/м.</summary>
    public double SpringX { get; set; }
    /// <summary>Жёсткость пружины по оси y опоры, Н/м.</summary>
    public double SpringY { get; set; }
    /// <summary>Поворотная жёсткость, Н·м/рад.</summary>
    public double SpringRz { get; set; }

    public Support() { }

    /// <summary>Шарнирно-неподвижная опора.</summary>
    public static Support Pinned(int nodeId) => new() { NodeId = nodeId, FixX = true, FixY = true };

    /// <summary>
    /// Шарнирно-подвижная опора. <paramref name="surfaceAngle"/> — наклон опорной поверхности, градусы;
    /// реакция перпендикулярна поверхности.
    /// </summary>
    public static Support Roller(int nodeId, double surfaceAngle = 0) =>
        new() { NodeId = nodeId, FixY = true, Angle = surfaceAngle };

    /// <summary>Жёсткая заделка.</summary>
    public static Support Fixed(int nodeId) => new() { NodeId = nodeId, FixX = true, FixY = true, FixRz = true };

    /// <summary>Скользящая заделка: запрещены поворот и перемещение по y опоры.</summary>
    public static Support Slider(int nodeId, double surfaceAngle = 0) =>
        new() { NodeId = nodeId, FixY = true, FixRz = true, Angle = surfaceAngle };
}
