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
    /// <summary>Предел текучести σт, Па (0 — не задан, проверка прочности невозможна).</summary>
    public double YieldStrength { get; set; }
    /// <summary>Временное сопротивление σв, Па (справочно).</summary>
    public double UltimateStrength { get; set; }
    /// <summary>Плотность ρ, кг/м³ (для собственного веса).</summary>
    public double Density { get; set; }
    /// <summary>Предел пропорциональности σпц, Па (0 — принимается 0.8·σт). Граница применимости формулы Эйлера.</summary>
    public double ProportionalLimit { get; set; }

    /// <summary>Коэффициент линейного температурного расширения α, 1/°C (сталь — 1.2·10⁻⁵).</summary>
    public double ThermalExpansion { get; set; } = 1.2e-5;

    /// <summary>σпц для расчёта: заданный или 0.8·σт.</summary>
    public double EffectiveProportionalLimit => ProportionalLimit > 0 ? ProportionalLimit : 0.8 * YieldStrength;

    public Material() { }
    public Material(int id, string name, double e, double yieldStrength = 0, double ultimateStrength = 0, double density = 0)
    {
        Id = id; Name = name; E = e; YieldStrength = yieldStrength; UltimateStrength = ultimateStrength; Density = density;
    }

    /// <summary>Копия (номер присваивается при добавлении в модель).</summary>
    public Material Clone() => new(0, Name, E, YieldStrength, UltimateStrength, Density)
    { ProportionalLimit = ProportionalLimit, ThermalExpansion = ThermalExpansion };

    /// <summary>Сталь 20: E = 2·10⁵ МПа, σт = 245 МПа, σв = 410 МПа.</summary>
    public static Material Steel(int id = 1) => new(id, "Сталь 20", 2.0e11, 245e6, 410e6, 7850);
}

/// <summary>
/// Поперечное сечение. Изгиб — в плоскости схемы, относительно оси сечения с моментом инерции I.
/// W — наименьший момент сопротивления для этой оси (для проверки σ = |N|/A + |M|/W).
/// </summary>
public sealed class Section
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Площадь A, м².</summary>
    public double A { get; set; }
    /// <summary>Момент инерции относительно оси изгиба I, м⁴.</summary>
    public double I { get; set; }
    /// <summary>Момент сопротивления W, м³ (0 — не задан).</summary>
    public double W { get; set; }
    /// <summary>Наименьший момент инерции Imin, м⁴ (0 — принимается I). Для проверки устойчивости из плоскости.</summary>
    public double IMin { get; set; }

    /// <summary>Высота сечения в плоскости изгиба h = 2I/W (для симметричных сечений), 0 — неизвестна.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public double Height => W > 0 ? 2 * I / W : 0;

    /// <summary>Imin для расчёта: заданный или I.</summary>
    public double EffectiveIMin => IMin > 0 ? Math.Min(IMin, I) : I;

    public Section() { }
    public Section(int id, string name, double a, double i, double w = 0, double iMin = 0)
    { Id = id; Name = name; A = a; I = i; W = w; IMin = iMin; }

    /// <summary>Копия с другим номером.</summary>
    public Section Clone(int id) => new(id, Name, A, I, W, IMin);

    /// <summary>Заменить характеристики (название, A, I, W, Imin) характеристиками другого сечения, номер сохраняется.</summary>
    public void CopyPropertiesFrom(Section source)
    {
        Name = source.Name; A = source.A; I = source.I; W = source.W; IMin = source.IMin;
    }

    private static string Mm(double v) => (v * 1e3).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Прямоугольник b×h (h — по направлению изгиба), м.</summary>
    public static Section Rectangle(int id, double b, double h) =>
        new(id, $"Прямоугольник {Mm(b)}×{Mm(h)}", b * h, b * h * h * h / 12.0, b * h * h / 6.0, Math.Min(b * h * h * h, h * b * b * b) / 12.0);

    /// <summary>Сплошной круг диаметром d, м.</summary>
    public static Section Circle(int id, double d) =>
        new(id, $"Круг ⌀{Mm(d)}", Math.PI * d * d / 4.0, Math.PI * Math.Pow(d, 4) / 64.0, Math.PI * Math.Pow(d, 3) / 32.0);

    /// <summary>Круглая труба: наружный диаметр и толщина стенки, м.</summary>
    public static Section Pipe(int id, double outerDiameter, double wall)
    {
        double d = outerDiameter, di = outerDiameter - 2 * wall;
        double i = Math.PI * (Math.Pow(d, 4) - Math.Pow(di, 4)) / 64.0;
        return new(id, $"Труба ⌀{Mm(d)}×{Mm(wall)}", Math.PI * (d * d - di * di) / 4.0, i, 2 * i / d);
    }

    /// <summary>Прямоугольная труба b×h×t (h — по направлению изгиба), м. Скругления углов не учитываются.</summary>
    public static Section RectangularTube(int id, double b, double h, double t)
    {
        double bi = b - 2 * t, hi = h - 2 * t;
        double i = (b * h * h * h - bi * hi * hi * hi) / 12.0;
        double iy = (h * b * b * b - hi * bi * bi * bi) / 12.0;
        return new(id, $"Труба прямоуг. {Mm(b)}×{Mm(h)}×{Mm(t)}", b * h - bi * hi, i, 2 * i / h, Math.Min(i, iy));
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
    /// <summary>Коэффициент приведения длины μ для проверки устойчивости (1 — шарниры по концам).</summary>
    public double BucklingFactor { get; set; } = 1.0;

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
