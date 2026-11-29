namespace Sopromat.Core.Machine;

/// <summary>Метрическая резьба с крупным шагом (ГОСТ 24705): номинальный диаметр d, шаг P, внутренний диаметр d1, мм.</summary>
public sealed record Thread(string Name, double D, double Pitch, double D1)
{
    /// <summary>Площадь по внутреннему диаметру резьбы, м².</summary>
    public double Area => Math.PI * Math.Pow(D1 * 1e-3, 2) / 4;
}

/// <summary>Класс прочности болта (ГОСТ ISO 898-1): σв и σт, Па.</summary>
public sealed record BoltClass(string Name, double Ultimate, double Yield);

/// <summary>Как болт передаёт сдвигающую нагрузку.</summary>
public enum ShearMode
{
    /// <summary>Болт с зазором: нагрузку держит трение в стыке от затяжки.</summary>
    Friction,
    /// <summary>Болт без зазора (призонный): болт работает на срез и смятие.</summary>
    Fitted,
}

/// <summary>Болт группы: координаты в плоскости стыка, м.</summary>
public sealed record BoltPosition(double X, double Y);

/// <summary>Исходные данные резьбового соединения (группа болтов в плоскости стыка).</summary>
public sealed record BoltJoint
{
    public List<BoltPosition> Bolts { get; init; } = new();
    /// <summary>Сдвигающие силы в плоскости стыка Qx, Qy (Н), момент в плоскости стыка Mz (Н·м).</summary>
    public double Qx { get; init; }
    public double Qy { get; init; }
    public double Mz { get; init; }
    /// <summary>Отрывающая сила N (растягивает болты, Н) и отрывающий момент Mx вокруг оси x стыка (Н·м).</summary>
    public double N { get; init; }
    public double Mx { get; init; }
    public ShearMode Mode { get; init; } = ShearMode.Friction;
    /// <summary>Число плоскостей стыка i.</summary>
    public int Planes { get; init; } = 1;
    /// <summary>Коэффициент трения в стыке f и запас по сдвигу K.</summary>
    public double Friction { get; init; } = 0.15;
    public double SlipSafety { get; init; } = 1.4;
    /// <summary>Затяжка при отрывающей нагрузке: Kзат (1.25…2 постоянная, 2.5…4 переменная), коэффициент основной нагрузки χ.</summary>
    public double TightFactor { get; init; } = 1.5;
    public double LoadFactor { get; init; } = 0.25;
    /// <summary>Запас по текучести болта [s] (контролируемая затяжка 1.5…2.5).</summary>
    public double Safety { get; init; } = 2.0;
    public string BoltClass { get; init; } = "8.8";
    /// <summary>Проверяемая резьба (пусто — подобрать).</summary>
    public string Thread { get; init; } = "";
    /// <summary>Призонный болт: наименьшая толщина соединяемой детали, м, и допускаемое смятие, Па.</summary>
    public double MinThickness { get; init; } = 0.01;
    public double AllowableBearing { get; init; } = 200e6;
}

/// <summary>Нагрузка и проверка одного болта.</summary>
public sealed record BoltResult(int Index, double Shear, double Axial, double Tightening, double Design, double Stress, double ShearStress, double BearingStress);

public sealed record BoltJointResult
{
    public required IReadOnlyList<BoltResult> Bolts { get; init; }
    public required BoltResult Worst { get; init; }
    public required Thread Thread { get; init; }
    /// <summary>Резьба выбрана программой (наименьшая проходящая).</summary>
    public required bool Selected { get; init; }
    public required double Allowable { get; init; }
    public double AllowableShear { get; init; }
    public double AllowableBearing { get; init; }
    public required bool Ok { get; init; }
    public required string Method { get; init; }
}

/// <summary>
/// Расчёт группы болтов (Д. Н. Решетов, М. Н. Иванов «Детали машин»). Плита — жёсткая, болты одинаковые.
/// Сдвиг: от Q — поровну, от момента Mz — пропорционально расстоянию до центра группы: Fᵢ = Mz·rᵢ / Σr².
/// Отрыв: Nᵢ = N/z + Mx·yᵢ / Σy² (y — от центра группы).
/// Болт с зазором: Fзат = K·Fсдв / (i·f) (+ затяжка от отрыва), σэкв = 1.3·Fрасч / A1 ≤ σт/[s].
/// Отрыв: Fзат = Kзат·(1 − χ)·F, Fрасч = Fзат + χ·F. Призонный болт: τ = F/(i·π·d²/4) ≤ 0.4·σт, σсм = F/(d·δ) ≤ [σ]см.
/// </summary>
public static class Bolts
{
    public static IReadOnlyList<Thread> Threads { get; } = new Thread[]
    {
        new("M6", 6, 1.0, 4.917), new("M8", 8, 1.25, 6.647), new("M10", 10, 1.5, 8.376), new("M12", 12, 1.75, 10.106),
        new("M14", 14, 2.0, 11.835), new("M16", 16, 2.0, 13.835), new("M18", 18, 2.5, 15.294), new("M20", 20, 2.5, 17.294),
        new("M22", 22, 2.5, 19.294), new("M24", 24, 3.0, 20.752), new("M27", 27, 3.0, 23.752), new("M30", 30, 3.5, 26.211),
        new("M36", 36, 4.0, 31.670), new("M42", 42, 4.5, 37.129), new("M48", 48, 5.0, 42.587),
    };

    public static IReadOnlyList<BoltClass> Classes { get; } = new BoltClass[]
    {
        new("4.6", 400e6, 240e6), new("5.6", 500e6, 300e6), new("5.8", 500e6, 400e6), new("6.8", 600e6, 480e6),
        new("8.8", 800e6, 640e6), new("10.9", 1000e6, 900e6), new("12.9", 1200e6, 1080e6),
    };

    public static BoltJointResult Run(BoltJoint j)
    {
        if (j.Bolts.Count == 0) throw new ArgumentException("Задайте болты.");
        if (!new[] { j.Qx, j.Qy, j.Mz, j.N, j.Mx }.All(double.IsFinite) || !j.Bolts.All(b => double.IsFinite(b.X) && double.IsFinite(b.Y)))
            throw new ArgumentException("Нагрузки и координаты болтов должны быть числами.");
        if (j.Planes < 1 || !(j.Friction > 0) || !(j.SlipSafety > 0) || !(j.Safety > 0)) throw new ArgumentException("Неверные коэффициенты.");
        var cls = Classes.FirstOrDefault(c => c.Name == j.BoltClass) ?? throw new ArgumentException($"Нет класса прочности {j.BoltClass}.");
        int z = j.Bolts.Count;
        double cx = j.Bolts.Average(b => b.X), cy = j.Bolts.Average(b => b.Y);
        double sumR2 = j.Bolts.Sum(b => Math.Pow(b.X - cx, 2) + Math.Pow(b.Y - cy, 2));
        double sumY2 = j.Bolts.Sum(b => Math.Pow(b.Y - cy, 2));
        if (j.Mz != 0 && sumR2 <= 0) throw new ArgumentException("Момент в плоскости стыка воспринимает только группа болтов, разнесённых по плоскости.");
        if (j.Mx != 0 && sumY2 <= 0) throw new ArgumentException("Отрывающий момент воспринимают болты, разнесённые по оси y.");

        double allow = cls.Yield / j.Safety;
        // Нагрузки болтов (не зависят от резьбы).
        var loads = j.Bolts.Select((b, i) =>
        {
            double rx = b.X - cx, ry = b.Y - cy;
            // Момент Mz против часовой: сила на болт перпендикулярна радиусу.
            double fx = j.Qx / z - j.Mz * ry / (sumR2 > 0 ? sumR2 : 1);
            double fy = j.Qy / z + j.Mz * rx / (sumR2 > 0 ? sumR2 : 1);
            double shear = Math.Sqrt(fx * fx + fy * fy);
            double axial = j.N / z + (sumY2 > 0 ? j.Mx * ry / sumY2 : 0);
            return (i, shear, axial: Math.Max(axial, 0));
        }).ToList();

        BoltJointResult For(Thread t, bool selected)
        {
            double a1 = t.Area, d = t.D * 1e-3;
            var bolts = loads.Select(l =>
            {
                double tight, design, sigma, tau = 0, crush = 0;
                if (j.Mode == ShearMode.Friction)
                {
                    // Затяжка: удержать сдвиг трением и не раскрыть стык при отрыве.
                    double slip = j.SlipSafety * l.shear / (j.Planes * j.Friction);
                    double open = j.TightFactor * (1 - j.LoadFactor) * l.axial;
                    tight = slip + open;
                    design = tight + j.LoadFactor * l.axial;
                }
                else
                {
                    tight = j.TightFactor * (1 - j.LoadFactor) * l.axial;
                    design = tight + j.LoadFactor * l.axial;
                    tau = l.shear / (j.Planes * Math.PI * d * d / 4);
                    crush = l.shear / (d * j.MinThickness);
                }
                sigma = 1.3 * design / a1;   // 1.3 — кручение от момента затяжки
                return new BoltResult(l.i, l.shear, l.axial, tight, design, sigma, tau, crush);
            }).ToList();
            var worst = bolts.MaxBy(b => Math.Max(b.Stress / allow, j.Mode == ShearMode.Fitted ? Math.Max(b.ShearStress / (0.4 * cls.Yield), b.BearingStress / j.AllowableBearing) : 0))!;
            bool ok = bolts.All(b => b.Stress <= allow * (1 + 1e-9) &&
                                     (j.Mode == ShearMode.Friction || b.ShearStress <= 0.4 * cls.Yield && b.BearingStress <= j.AllowableBearing));
            return new BoltJointResult
            {
                Bolts = bolts, Worst = worst, Thread = t, Selected = selected, Allowable = allow,
                AllowableShear = 0.4 * cls.Yield, AllowableBearing = j.AllowableBearing, Ok = ok,
                Method = j.Mode == ShearMode.Friction
                    ? $"Болты с зазором: Fзат = K·F/(i·f) + Kзат·(1 − χ)·N, σ = 1.3·(Fзат + χ·N)/A1 ≤ σт/[s] = {allow / 1e6:0} МПа"
                    : $"Призонные болты: τ = F/(i·π·d²/4) ≤ 0.4·σт, σсм = F/(d·δ) ≤ [σ]см; растяжение 1.3·Fрасч/A1 ≤ σт/[s]",
            };
        }

        if (j.Thread.Length > 0)
        {
            var t = Threads.FirstOrDefault(x => x.Name == j.Thread) ?? throw new ArgumentException($"Нет резьбы {j.Thread}.");
            return For(t, false);
        }
        foreach (var t in Threads)
        {
            var r = For(t, true);
            if (r.Ok) return r;
        }
        return For(Threads[^1], true);
    }
}
