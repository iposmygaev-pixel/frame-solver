namespace Sopromat.Core.Machine;

/// <summary>Угловой шов — отрезок от (X1, Y1) до (X2, Y2) в плоскости стыка (м) с катетом K (м).</summary>
public sealed record WeldLine(double X1, double Y1, double X2, double Y2, double K)
{
    public double Length => Math.Sqrt((X2 - X1) * (X2 - X1) + (Y2 - Y1) * (Y2 - Y1));
}

/// <summary>Способ сварки: от него зависит допускаемое напряжение шва.</summary>
public enum WeldProcess
{
    /// <summary>Ручная дуговая электродами Э42, Э50: [τ'] = 0.6·[σ]р.</summary>
    Manual,
    /// <summary>Ручная электродами Э42А, Э50А, полуавтоматическая: [τ'] = 0.65·[σ]р.</summary>
    ManualQuality,
    /// <summary>Автоматическая под флюсом: [τ'] = 0.65·[σ]р.</summary>
    Automatic,
}

public sealed record WeldGroup
{
    public List<WeldLine> Lines { get; init; } = new();
    /// <summary>Силы в плоскости стыка Fx, Fy (Н), приложенные в точке (Px, Py), м; момент в плоскости Mz (Н·м).</summary>
    public double Fx { get; init; }
    public double Fy { get; init; }
    public double Px { get; init; }
    public double Py { get; init; }
    public double Mz { get; init; }
    public WeldProcess Process { get; init; } = WeldProcess.Manual;
    /// <summary>Предел текучести основного металла, Па, и запас [s] (1.3…1.6).</summary>
    public double Yield { get; init; } = 245e6;
    public double Safety { get; init; } = 1.5;
}

public sealed record WeldResult
{
    /// <summary>Расчётная площадь (по биссектору 0.7·k), м², центр тяжести, полярный момент инерции, м⁴.</summary>
    public required double Area { get; init; }
    public required double Cx { get; init; }
    public required double Cy { get; init; }
    public required double Ip { get; init; }
    /// <summary>Момент относительно центра швов (с учётом плеча силы), Н·м.</summary>
    public required double Moment { get; init; }
    /// <summary>Наибольшее напряжение в шве и точка, где оно возникает.</summary>
    public required double Tau { get; init; }
    public required (double x, double y) Critical { get; init; }
    public required double Allowable { get; init; }
    public bool Ok => Tau <= Allowable * (1 + 1e-9);
}

/// <summary>
/// Сварные соединения (Г. А. Николаев; М. Н. Иванов «Детали машин»).
/// Угловые швы рассчитываются на срез по биссекторному сечению 0.7·k. Группа швов под силой и моментом
/// в плоскости стыка: τ = F/A + M·r/Ip (векторно), A = Σ 0.7·k·l, Ip — полярный момент инерции сечений швов
/// относительно их центра тяжести. [σ]р = σт/[s], [τ'] = 0.6·[σ]р (ручная Э42) или 0.65·[σ]р.
/// Стыковой шов: σ = F/(s·l) + 6·M/(s·l²) ≤ [σ']р = 0.9·[σ]р (ручная) или [σ]р (автоматическая).
/// </summary>
public static class Welds
{
    public static double AllowableShear(WeldProcess process, double yield, double safety) =>
        (process == WeldProcess.Manual ? 0.6 : 0.65) * yield / safety;

    public static WeldResult Run(WeldGroup g)
    {
        var lines = g.Lines.Where(l => l.Length > 0 && l.K > 0).ToList();
        if (lines.Count == 0) throw new ArgumentException("Задайте швы: координаты концов и катет.");
        if (!new[] { g.Fx, g.Fy, g.Px, g.Py, g.Mz }.All(double.IsFinite))
            throw new ArgumentException("Нагрузки и плечи должны быть числами.");
        if (!(g.Yield > 0) || !(g.Safety > 0)) throw new ArgumentException("Задайте σт металла и запас.");

        // Сечение шва — узкий прямоугольник шириной 0.7k вдоль линии шва.
        double area = 0, sx = 0, sy = 0;
        foreach (var l in lines)
        {
            double a = 0.7 * l.K * l.Length;
            area += a; sx += a * (l.X1 + l.X2) / 2; sy += a * (l.Y1 + l.Y2) / 2;
        }
        double cx = sx / area, cy = sy / area, ip = 0;
        foreach (var l in lines)
        {
            double t = 0.7 * l.K, len = l.Length, a = t * len;
            double mx = (l.X1 + l.X2) / 2 - cx, my = (l.Y1 + l.Y2) / 2 - cy;
            // Собственный полярный момент полосы: (len² + t²)·a/12; плюс перенос в центр группы.
            ip += a * (len * len + t * t) / 12 + a * (mx * mx + my * my);
        }
        // Момент относительно центра швов: заданный Mz и момент силы, приложенной в точке (Px, Py).
        double m = g.Mz + (g.Px - cx) * g.Fy - (g.Py - cy) * g.Fx;
        double best = 0; (double, double) at = (cx, cy);
        foreach (var l in lines)
            foreach (var (x, y) in new[] { (l.X1, l.Y1), (l.X2, l.Y2), ((l.X1 + l.X2) / 2, (l.Y1 + l.Y2) / 2) })
            {
                double rx = x - cx, ry = y - cy;
                double tx = g.Fx / area - m * ry / ip, ty = g.Fy / area + m * rx / ip;
                double tau = Math.Sqrt(tx * tx + ty * ty);
                if (tau > best) { best = tau; at = (x, y); }
            }
        return new WeldResult
        {
            Area = area, Cx = cx, Cy = cy, Ip = ip, Moment = m, Tau = best, Critical = at,
            Allowable = AllowableShear(g.Process, g.Yield, g.Safety),
        };
    }

    /// <summary>Стыковой шов толщиной s и длиной l под силой F (растяжение) и изгибающим моментом M в плоскости листа.</summary>
    public static (double sigma, double allowable) Butt(double force, double moment, double s, double l, WeldProcess process, double yield, double safety)
    {
        if (!(s > 0) || !(l > 0)) throw new ArgumentException("Толщина и длина шва должны быть положительными.");
        double sigma = Math.Abs(force) / (s * l) + 6 * Math.Abs(moment) / (s * l * l);
        double allow = (process == WeldProcess.Manual ? 0.9 : 1.0) * yield / safety;
        return (sigma, allow);
    }
}
