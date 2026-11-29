using Sopromat.Core.Model;

namespace Sopromat.App.Editor;

public enum Tool
{
    Select,
    Bar,
    Node,
    Support,
    Hinge,
    NodalLoad,
    PointLoad,
    DistributedLoad,
    Delete,
}

public enum SupportKind
{
    Pinned,
    Roller,
    Fixed,
    Slider,
    None,
}

public enum ResultView
{
    None,
    N,
    Q,
    M,
    Deformed,
    /// <summary>Коэффициент использования σmax/[σ] по огибающей.</summary>
    Stress,
    /// <summary>Форма потери устойчивости рамы.</summary>
    Buckling,
    /// <summary>Стержни, раскрашенные по сечениям, с легендой.</summary>
    Sections,
}

/// <summary>Параметры инструментов, задаваемые на панели. Все величины — в СИ (на панели — в единицах проекта).</summary>
public sealed class ToolSettings
{
    public Tool Tool { get; set; } = Tool.Select;
    /// <summary>Шаг сетки, м.</summary>
    public double GridStep { get; set; } = 0.01;

    public int SectionId { get; set; } = 1;
    public int MaterialId { get; set; } = 1;
    public bool Truss { get; set; }

    public SupportKind SupportKind { get; set; } = SupportKind.Pinned;
    public double SupportAngle { get; set; }

    /// <summary>Н, Н·м.</summary>
    public double Fx { get; set; }
    public double Fy { get; set; } = -1000;
    public double Mz { get; set; }

    /// <summary>Н/м.</summary>
    public double Q1 { get; set; } = -10000;
    public double Q2 { get; set; } = -10000;
    public LoadDirection Direction { get; set; } = LoadDirection.GlobalY;
    public bool Projected { get; set; }

    public static Support MakeSupport(SupportKind kind, int nodeId, double angle) => kind switch
    {
        SupportKind.Pinned => new Support { NodeId = nodeId, FixX = true, FixY = true, Angle = angle },
        SupportKind.Roller => Support.Roller(nodeId, angle),
        SupportKind.Fixed => new Support { NodeId = nodeId, FixX = true, FixY = true, FixRz = true, Angle = angle },
        SupportKind.Slider => Support.Slider(nodeId, angle),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static string Hint(Tool tool) => tool switch
    {
        Tool.Select => "Выбор: щелчок — выделить, перетаскивание узла — перенести, Del — удалить.",
        Tool.Bar => "Стержень: щелчками задайте точки (цепочкой). Правая кнопка или Esc — закончить. Можно ввести координаты.",
        Tool.Node => "Узел: щелчок на сетке или на стержне (стержень будет разделён).",
        Tool.Support => "Опора: щелчок по узлу ставит выбранную опору («Нет» — снимает).",
        Tool.Hinge => "Шарнир: щелчок по стержню у нужного конца включает/выключает шарнир.",
        Tool.NodalLoad => "Сила в узле: щелчок по узлу добавляет Fx, Fy, M в текущее загружение.",
        Tool.PointLoad => "Сила на стержне: щелчок по стержню в точке приложения.",
        Tool.DistributedLoad => "Распределённая нагрузка: щелчок по стержню (по всей длине; участок — в таблице).",
        Tool.Delete => "Удаление: щелчок по нагрузке, узлу или стержню.",
        _ => "",
    };
}
