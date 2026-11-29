using System.Text.Json.Serialization;
using Sopromat.Core.Model;

namespace Sopromat.Core.Shafts;

/// <summary>
/// Вал: ступени слева направо, конструктивные элементы (галтели, фаски, шпоночные пазы, шлицы, посадки,
/// канавки), опоры-подшипники и нагрузки. Ось вала — x; нагрузки в двух взаимно перпендикулярных
/// плоскостях: вертикальной (v) и горизонтальной (h). Все величины — в СИ (м, Н, Н·м, Па).
/// </summary>
public sealed class Shaft
{
    public string Name { get; set; } = "Вал";
    public Material Material { get; set; } = new();
    public List<ShaftStep> Steps { get; set; } = new();
    public List<ShaftJoint> Joints { get; set; } = new();
    public List<ShaftBearing> Bearings { get; set; } = new();
    public List<ShaftLoad> Loads { get; set; } = new();
    public ShaftDesign Design { get; set; } = new();

    private static Material CloneMaterial(Material m)
    {
        var c = m.Clone();
        c.Id = m.Id;
        return c;
    }

    /// <summary>Длина вала, м.</summary>
    [JsonIgnore] public double Length => Steps.Sum(s => s.Length);

    /// <summary>Координата левого торца ступени i, м.</summary>
    public double StepStart(int i) => Steps.Take(i).Sum(s => s.Length);

    /// <summary>Номер ступени в сечении x (на границе — правая ступень; правый торец — последняя).</summary>
    public int StepAt(double x)
    {
        double a = 0;
        for (int i = 0; i < Steps.Count; i++)
        {
            a += Steps[i].Length;
            if (x < a - 1e-12) return i;
        }
        return Steps.Count - 1;
    }

    /// <summary>Наружный диаметр в сечении x, м.</summary>
    public double DiameterAt(double x) => Steps[StepAt(x)].Diameter;

    public Shaft Clone() => new()
    {
        Name = Name, Material = CloneMaterial(Material), Design = Design with { Modes = Design.Modes.Select(m => m with { }).ToList() },
        Steps = Steps.Select(s => s with { }).ToList(),
        Joints = Joints.Select(j => j with { }).ToList(),
        Bearings = Bearings.Select(b => b with { }).ToList(),
        Loads = Loads.Select(l => l with { }).ToList(),
    };
}

/// <summary>
/// Ступень вала: длина, наружный диаметр, отверстие (0 — сплошной).
/// Фаска — на торцах ступени (геометрия); галтель — радиус перехода к следующей ступени.
/// </summary>
public sealed record ShaftStep
{
    public double Length { get; set; }
    public double Diameter { get; set; }
    /// <summary>Диаметр осевого отверстия, м (0 — вал сплошной).</summary>
    public double Bore { get; set; }
    /// <summary>Радиус галтели в переходе к следующей ступени, м (0 — острый угол).</summary>
    public double FilletRight { get; set; }
    /// <summary>Фаска на левом и правом торце ступени, м (катет фаски 45°; 0 — нет).</summary>
    public double ChamferLeft { get; set; }
    public double ChamferRight { get; set; }

    public ShaftStep() { }
    public ShaftStep(double length, double diameter, double filletRight = 0, double bore = 0)
    { Length = length; Diameter = diameter; FilletRight = filletRight; Bore = bore; }
}

/// <summary>Вид соединения или ослабления на участке вала.</summary>
public enum JointKind
{
    /// <summary>Шпоночный паз под призматическую шпонку.</summary>
    Keyway,
    /// <summary>Прямобочные шлицы.</summary>
    StraightSpline,
    /// <summary>Эвольвентные шлицы.</summary>
    InvoluteSpline,
    /// <summary>Посадка с натягом (ступица, подшипник, кольцо).</summary>
    PressFit,
    /// <summary>Канавка под стопорное кольцо.</summary>
    RingGroove,
}

/// <summary>Чем выполнен шпоночный паз.</summary>
public enum KeywayCutter
{
    /// <summary>Концевой фрезой (паз с закруглёнными концами).</summary>
    EndMill,
    /// <summary>Дисковой фрезой (выход паза плавный).</summary>
    DiskMill,
}

/// <summary>
/// Соединение или ослабление на участке [Start; Start + Length] вала.
/// Шпонка: Width — ширина b, Depth — глубина паза t1. Шлицы: Depth — высота зуба (внутренний диаметр d − 2·Depth).
/// Канавка: Width — ширина, Depth — глубина.
/// </summary>
public sealed record ShaftJoint
{
    public JointKind Kind { get; set; }
    public double Start { get; set; }
    public double Length { get; set; }
    public double Width { get; set; }
    public double Depth { get; set; }
    public KeywayCutter Cutter { get; set; } = KeywayCutter.EndMill;
    /// <summary>Шпонка: высота h, м (0 — по ГОСТ 23360 для диаметра вала).</summary>
    public double KeyHeight { get; set; }
    /// <summary>Шлицы: число зубьев z (0 — по ГОСТ 1139 / модулю 2 мм).</summary>
    public int Teeth { get; set; }
    /// <summary>Посадка с натягом: наружный диаметр ступицы, м (0 — 1.6·d).</summary>
    public double HubDiameter { get; set; }
    /// <summary>Шпонки: число (1 или 2 под 180°; две передают ≈ 1.5 момента одной).</summary>
    public int Count { get; set; } = 1;
    /// <summary>Шлицы: неподвижное или подвижное соединение (от этого зависят [σ]см и износ).</summary>
    public SplineMobility Mobility { get; set; }
    /// <summary>Подпись: «под колесо», «под шкив» и т. п.</summary>
    public string Note { get; set; } = "";

    [JsonIgnore] public double End => Start + Length;
}

/// <summary>Шлицевое соединение: неподвижное, подвижное без нагрузки (переключение), подвижное под нагрузкой.</summary>
public enum SplineMobility
{
    Fixed,
    SlidingUnloaded,
    SlidingLoaded,
}

/// <summary>Подшипниковая опора в сечении x. Осевая — воспринимает осевую силу (одна на вал).</summary>
public sealed record ShaftBearing
{
    public double X { get; set; }
    public bool Axial { get; set; }
    public string Note { get; set; } = "";
    /// <summary>Тип подшипника: от него зависят X, Y, показатель степени ресурса и допускаемый угол поворота.</summary>
    public BearingKind Kind { get; set; } = BearingKind.BallRadial;
    /// <summary>Обозначение (например, «209»).</summary>
    public string Designation { get; set; } = "";
    /// <summary>Динамическая и статическая грузоподъёмность C, C0, Н (0 — не задана, ресурс не считается).</summary>
    public double C { get; set; }
    public double C0 { get; set; }
    /// <summary>Конический роликовый: параметр осевого нагружения e и коэффициент Y из каталога (0 — 0.37 и 1.6).</summary>
    public double E { get; set; }
    public double Y { get; set; }
    /// <summary>Радиальная жёсткость, Н/м (0 — оценка по Пальмгрену по размерам и нагрузке). Учитывается, если включена податливость опор.</summary>
    public double Stiffness { get; set; }

    /// <summary>Радиально-упорный подшипник: от радиальной нагрузки возникает осевая составляющая.</summary>
    [JsonIgnore] public bool IsAngular => Kind is BearingKind.AngularBall12 or BearingKind.AngularBall26 or BearingKind.TaperedRoller;
}

/// <summary>Условия работы подшипника для коэффициента a23 (ГОСТ 18855, ISO 281).</summary>
public enum BearingConditions
{
    /// <summary>Без поправки: a23 = 1 (базовый ресурс).</summary>
    Basic,
    /// <summary>Обычные: шарики 0.75, ролики 0.65.</summary>
    Normal,
    /// <summary>Хорошие: чистое масло, гидродинамическая плёнка — шарики 1.0, ролики 0.9.</summary>
    Good,
    /// <summary>Плохие: загрязнение, недостаточная смазка, высокая температура — шарики 0.4, ролики 0.3.</summary>
    Poor,
}

/// <summary>Схема установки пары радиально-упорных подшипников.</summary>
public enum BearingArrangement
{
    /// <summary>«Враспор»: левый подшипник держит вал от смещения влево, правый — вправо.</summary>
    FaceToFace,
    /// <summary>«Врастяжку»: левый держит от смещения вправо, правый — влево.</summary>
    BackToBack,
}

/// <summary>Тип подшипника качения.</summary>
public enum BearingKind
{
    /// <summary>Шариковый радиальный однорядный (ГОСТ 8338).</summary>
    BallRadial,
    /// <summary>Роликовый радиальный с короткими цилиндрическими роликами (осевую силу не воспринимает).</summary>
    CylindricalRoller,
    /// <summary>Шариковый радиально-упорный, α = 12° (серия 36000).</summary>
    AngularBall12,
    /// <summary>Шариковый радиально-упорный, α = 26° (серия 46000).</summary>
    AngularBall26,
    /// <summary>Роликовый конический (серия 7200).</summary>
    TaperedRoller,
    /// <summary>Роликовый игольчатый (NA4900, осевую силу не воспринимает, чувствителен к перекосу).</summary>
    NeedleRoller,
    /// <summary>Роликовый сферический двухрядный (22200, самоустанавливающийся).</summary>
    SphericalRoller,
}

/// <summary>
/// Нагрузка в сечении x: силы в вертикальной и горизонтальной плоскостях, осевая сила,
/// сосредоточенные моменты в плоскостях (например, от осевой силы косозубого колеса Fa·d/2),
/// крутящий момент (подводимый — положительный, снимаемый — отрицательный).
/// </summary>
public sealed record ShaftLoad
{
    public double X { get; set; }
    public double Fv { get; set; }
    public double Fh { get; set; }
    public double Fa { get; set; }
    public double Mv { get; set; }
    public double Mh { get; set; }
    public double T { get; set; }
    public string Note { get; set; } = "";
    /// <summary>Масса детали на валу (колесо, шкив), кг — для критической частоты вращения.</summary>
    public double Mass { get; set; }
    /// <summary>Модуль зубчатого колеса, м (0 — не колесо): допускаемый прогиб под колесом 0.01·m.</summary>
    public double Module { get; set; }
}

/// <summary>Режим нагружения: доля времени работы (любые единицы — нормируется) и коэффициент к нагрузкам.</summary>
public sealed record LoadMode(double Share, double Factor);

/// <summary>Шероховатость поверхности вала (Ra, мкм).</summary>
public enum SurfaceFinish
{
    /// <summary>Полирование, Ra ≤ 0.4.</summary>
    Polished,
    /// <summary>Шлифование, Ra 0.8.</summary>
    Ground,
    /// <summary>Чистовое точение, Ra 1.6.</summary>
    FineTurned,
    /// <summary>Точение, Ra 3.2.</summary>
    Turned,
    /// <summary>Черновое точение, Ra 6.3.</summary>
    Rough,
}

/// <summary>Параметры проверки вала.</summary>
public sealed record ShaftDesign
{
    /// <summary>Запас по текучести n для статической проверки: [σ] = σт / n.</summary>
    public double StaticSafety { get; set; } = 1.5;
    /// <summary>Требуемый запас усталостной прочности [S].</summary>
    public double FatigueSafety { get; set; } = 2.0;
    /// <summary>Предел выносливости при изгибе σ−1, Па (0 — 0.43·σв).</summary>
    public double SigmaMinus1 { get; set; }
    /// <summary>Предел выносливости при кручении τ−1, Па (0 — 0.58·σ−1).</summary>
    public double TauMinus1 { get; set; }
    public SurfaceFinish Finish { get; set; } = SurfaceFinish.FineTurned;
    /// <summary>Коэффициент поверхностного упрочнения Kv (1 — без упрочнения; ТВЧ, накатка — 1.3…2.5).</summary>
    public double Hardening { get; set; } = 1;

    // ---- Соединения ----
    /// <summary>Допускаемое напряжение смятия [σ]см, Па (стальная ступица — 100…150 МПа).</summary>
    public double AllowableCrush { get; set; } = 130e6;
    /// <summary>Допускаемое напряжение среза шпонки [τ]ср, Па.</summary>
    public double AllowableKeyShear { get; set; } = 80e6;
    /// <summary>Посадка с натягом: коэффициент трения f и запас сцепления K.</summary>
    public double FitFriction { get; set; } = 0.08;
    public double FitSafety { get; set; } = 2.0;

    // ---- Подшипники и колебания ----
    /// <summary>Частота вращения вала, об/мин (0 — не задана: ресурс и критическая частота не считаются).</summary>
    public double Speed { get; set; }
    /// <summary>Требуемый ресурс подшипников, ч.</summary>
    public double RequiredLife { get; set; } = 10000;
    /// <summary>Коэффициент безопасности (динамичности) нагрузки на подшипник Kб.</summary>
    public double BearingLoadFactor { get; set; } = 1.3;
    /// <summary>Требуемая надёжность подшипников, % (90 — базовый ресурс L10; 95…99 — a1 по ГОСТ 18855).</summary>
    public double BearingReliability { get; set; } = 90;
    /// <summary>Условия работы подшипников: материал, смазка, чистота — коэффициент a23.</summary>
    public BearingConditions BearingConditions { get; set; } = BearingConditions.Basic;
    /// <summary>Требуемый запас статической грузоподъёмности [s0] (1 — плавная работа, 1.5…2 — удары).</summary>
    public double BearingStaticSafety { get; set; } = 1;
    /// <summary>Установка пары радиально-упорных подшипников.</summary>
    public BearingArrangement Arrangement { get; set; } = BearingArrangement.FaceToFace;

    // ---- Режимы нагружения ----
    /// <summary>
    /// Режимы: доля времени и коэффициент к заданным нагрузкам. Пусто — один режим с коэффициентом 1.
    /// Вал рассчитывается на наибольшую длительную нагрузку, подшипники — на эквивалентную.
    /// </summary>
    public List<LoadMode> Modes { get; set; } = new();
    /// <summary>Коэффициент кратковременной перегрузки Kп (пуск, удар) к наибольшей длительной нагрузке — для статической прочности.</summary>
    public double PeakFactor { get; set; } = 1;

    // ---- Жёсткость ----
    /// <summary>Допускаемый прогиб между опорами — доля пролёта ([f] = 0.0002…0.0003·l).</summary>
    public double DeflectionRatio { get; set; } = 0.0002;
    /// <summary>Допускаемый относительный угол закручивания [φ0], рад/м (1 °/м).</summary>
    public double AllowableTwist { get; set; } = Math.PI / 180;
    /// <summary>Коэффициент Пуассона (G = E / 2(1 + ν)).</summary>
    public double Poisson { get; set; } = 0.3;
    /// <summary>Учитывать податливость подшипников (радиальная жёсткость) в прогибах, углах и критической частоте.</summary>
    public bool BearingCompliance { get; set; }
    /// <summary>Твёрдость рабочих поверхностей шлицев, HRC — для расчёта на износ.</summary>
    public double SplineHardness { get; set; } = 45;
}
