namespace Sopromat.Core.Model;

/// <summary>Базовый класс нагрузки. Конкретные типы ниже.</summary>
public abstract class Load
{
    /// <summary>Возвращает копию нагрузки, умноженную на коэффициент (для сочетаний).</summary>
    public abstract Load Scaled(double factor);
}

/// <summary>Узловая нагрузка в глобальных осях: силы Fx, Fy (Н) и момент Mz (Н·м, против часовой).</summary>
public sealed class NodalLoad : Load
{
    public int NodeId { get; set; }
    public double Fx { get; set; }
    public double Fy { get; set; }
    public double Mz { get; set; }

    public NodalLoad() { }
    public NodalLoad(int nodeId, double fx = 0, double fy = 0, double mz = 0)
    { NodeId = nodeId; Fx = fx; Fy = fy; Mz = mz; }

    public override Load Scaled(double f) => new NodalLoad(NodeId, Fx * f, Fy * f, Mz * f);
}

/// <summary>В каких осях заданы компоненты нагрузки на стержень.</summary>
public enum LoadAxes
{
    Global,
    Local,
}

/// <summary>
/// Сосредоточенная нагрузка в пролёте стержня на расстоянии <see cref="Position"/> (м) от начального узла.
/// Компоненты Fx, Fy — в осях <see cref="Axes"/>; Mz — сосредоточенный момент (против часовой).
/// </summary>
public sealed class BarPointLoad : Load
{
    public int BarId { get; set; }
    public double Position { get; set; }
    public double Fx { get; set; }
    public double Fy { get; set; }
    public double Mz { get; set; }
    public LoadAxes Axes { get; set; } = LoadAxes.Global;

    public BarPointLoad() { }
    public BarPointLoad(int barId, double position, double fx = 0, double fy = 0, double mz = 0,
        LoadAxes axes = LoadAxes.Global)
    { BarId = barId; Position = position; Fx = fx; Fy = fy; Mz = mz; Axes = axes; }

    public override Load Scaled(double f) => new BarPointLoad(BarId, Position, Fx * f, Fy * f, Mz * f, Axes);
}

/// <summary>Направление распределённой нагрузки.</summary>
public enum LoadDirection
{
    GlobalX,
    GlobalY,
    LocalX,
    LocalY,
}

/// <summary>
/// Распределённая нагрузка (равномерная или трапециевидная) на участке стержня
/// от <see cref="Start"/> до <see cref="End"/> (м от начального узла; null — до конца стержня).
/// Интенсивности Q1, Q2 (Н/м) положительны по направлению оси <see cref="Direction"/>.
/// <see cref="Projected"/> = true для глобальных направлений означает, что интенсивность задана
/// на единицу длины проекции стержня (например, снег на наклонной кровле).
/// </summary>
public sealed class BarDistributedLoad : Load
{
    public int BarId { get; set; }
    public double Start { get; set; }
    public double? End { get; set; }
    public double Q1 { get; set; }
    public double Q2 { get; set; }
    public LoadDirection Direction { get; set; } = LoadDirection.GlobalY;
    public bool Projected { get; set; }

    public BarDistributedLoad() { }
    public BarDistributedLoad(int barId, double q1, double? q2 = null,
        LoadDirection direction = LoadDirection.GlobalY, double start = 0, double? end = null, bool projected = false)
    {
        BarId = barId; Q1 = q1; Q2 = q2 ?? q1; Direction = direction;
        Start = start; End = end; Projected = projected;
    }

    /// <summary>Равномерная нагрузка по всей длине.</summary>
    public static BarDistributedLoad Uniform(int barId, double q, LoadDirection direction = LoadDirection.GlobalY) =>
        new(barId, q, q, direction);

    public override Load Scaled(double f) =>
        new BarDistributedLoad(BarId, Q1 * f, Q2 * f, Direction, Start, End, Projected);
}

/// <summary>Загружение — набор нагрузок, рассчитываемый отдельно.</summary>
public sealed class LoadCase
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public List<Load> Loads { get; set; } = new();
    /// <summary>Добавлять собственный вес стержней (ρ·g·A, вниз по глобальной Y).</summary>
    public bool SelfWeight { get; set; }

    public LoadCase() { }
    public LoadCase(int id, string name) { Id = id; Name = name; }

    public LoadCase Add(Load load) { Loads.Add(load); return this; }
}

/// <summary>Слагаемое сочетания: загружение с коэффициентом.</summary>
public sealed class CombinationTerm
{
    public int LoadCaseId { get; set; }
    public double Factor { get; set; } = 1.0;

    public CombinationTerm() { }
    public CombinationTerm(int loadCaseId, double factor) { LoadCaseId = loadCaseId; Factor = factor; }
}

/// <summary>Линейное сочетание загружений: Σ kᵢ·Загружениеᵢ.</summary>
public sealed class LoadCombination
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public List<CombinationTerm> Terms { get; set; } = new();

    public LoadCombination() { }
    public LoadCombination(int id, string name, params (int loadCaseId, double factor)[] terms)
    {
        Id = id; Name = name;
        Terms = terms.Select(t => new CombinationTerm(t.loadCaseId, t.factor)).ToList();
    }
}

/// <summary>
/// Температурное воздействие на стержень: равномерный нагрев ΔT (°C, удлинение α·ΔT) и перепад температур
/// по высоте сечения ΔTy = T(+y) − T(−y) местных осей (изгиб с кривизной α·ΔTy / h).
/// </summary>
public sealed class BarTemperatureLoad : Load
{
    public int BarId { get; set; }
    /// <summary>Изменение температуры оси стержня, °C.</summary>
    public double DeltaT { get; set; }
    /// <summary>Разность температур волокон со стороны +y и −y местных осей, °C.</summary>
    public double Gradient { get; set; }

    public BarTemperatureLoad() { }
    public BarTemperatureLoad(int barId, double deltaT, double gradient = 0) { BarId = barId; DeltaT = deltaT; Gradient = gradient; }

    public override Load Scaled(double f) => new BarTemperatureLoad(BarId, DeltaT * f, Gradient * f);
}

/// <summary>
/// Заданное смещение опоры (осадка): перемещения Dx, Dy (м) в глобальных осях и поворот Rz (рад).
/// Задаётся только по закреплённым направлениям опоры.
/// </summary>
public sealed class SupportDisplacement : Load
{
    public int NodeId { get; set; }
    public double Dx { get; set; }
    public double Dy { get; set; }
    public double Rz { get; set; }

    public SupportDisplacement() { }
    public SupportDisplacement(int nodeId, double dx = 0, double dy = 0, double rz = 0) { NodeId = nodeId; Dx = dx; Dy = dy; Rz = rz; }

    public override Load Scaled(double f) => new SupportDisplacement(NodeId, Dx * f, Dy * f, Rz * f);
}
