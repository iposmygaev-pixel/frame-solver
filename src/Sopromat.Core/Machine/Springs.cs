namespace Sopromat.Core.Machine;

/// <summary>Цилиндрическая винтовая пружина сжатия из круглой проволоки: d — проволока, D — средний диаметр (м), n — рабочие витки.</summary>
public sealed record Spring(double WireD, double MeanD, double Coils)
{
    /// <summary>Индекс пружины c = D/d.</summary>
    public double Index => MeanD / WireD;
}

public sealed record SpringInput
{
    /// <summary>Сила предварительной деформации F1 и рабочая F2, Н.</summary>
    public double F1 { get; init; }
    public double F2 { get; init; } = 500;
    /// <summary>Рабочий ход h (от F1 до F2), м — для проектирования.</summary>
    public double Stroke { get; init; } = 0.02;
    /// <summary>Модуль сдвига G, Па (сталь 78.5 ГПа), и допускаемое напряжение [τ], Па.</summary>
    public double ShearModulus { get; init; } = 78.5e9;
    public double Allowable { get; init; } = 700e6;
    /// <summary>Индекс c = D/d для проектирования (4…12, обычно 6…10).</summary>
    public double Index { get; init; } = 7;
    /// <summary>Опорные концы поджаты и сошлифованы (по 0.75 витка) — полное число витков n + 1.5.</summary>
    public double EndCoils { get; init; } = 1.5;
    /// <summary>Заданная пружина для проверки (null — подобрать).</summary>
    public Spring? Spring { get; init; }
}

public sealed record SpringResult
{
    public required Spring Spring { get; init; }
    public required bool Designed { get; init; }
    /// <summary>Поправочный коэффициент Уала k, жёсткость, Н/м, деформации f1, f2 и ход, м.</summary>
    public required double Wahl { get; init; }
    public required double Stiffness { get; init; }
    public required double F1Deflection { get; init; }
    public required double F2Deflection { get; init; }
    /// <summary>Напряжение при F2 и сила/напряжение при соприкосновении витков (F3 ≈ 1.1·F2 — запас по зазорам).</summary>
    public required double Tau2 { get; init; }
    public required double Allowable { get; init; }
    public required double SolidLength { get; init; }
    public required double FreeLength { get; init; }
    public required double Pitch { get; init; }
    /// <summary>Гибкость H0/D: больше 2.6 — нужна оправка или стакан (опасность потери устойчивости).</summary>
    public required double Slenderness { get; init; }
    public bool StressOk => Tau2 <= Allowable * (1 + 1e-9);
    public bool StabilityOk => Slenderness <= 2.6;
    public bool IndexOk => Spring.Index is >= 4 and <= 12;
    public bool Ok => StressOk && IndexOk;
}

/// <summary>
/// Пружины сжатия (ГОСТ 13765; С. Д. Пономарёв). τ = k·8·F·D / (π·d³), k = (4c − 1)/(4c − 4) + 0.615/c,
/// жёсткость c = G·d⁴ / (8·D³·n). Проектирование по F2, ходу и индексу: d ≥ √(8·k·F2·c / (π·[τ])) по ряду проволоки,
/// n = G·d⁴·h / (8·D³·(F2 − F1)) с округлением до 0.5 витка. Длины: H3 = (n + 1.5)·d, H0 = H3 + 1.1·f2.
/// </summary>
public static class Springs
{
    /// <summary>Ряд диаметров пружинной проволоки и прутка, мм (холодная навивка до 12 мм, горячая — крупнее).</summary>
    public static readonly double[] Wires =
        { 0.5, 0.6, 0.7, 0.8, 0.9, 1.0, 1.2, 1.4, 1.6, 1.8, 2.0, 2.2, 2.5, 2.8, 3.0, 3.2, 3.5, 4.0, 4.5, 5.0, 5.5, 6.0, 7.0, 8.0, 9.0, 10.0, 12.0, 14.0, 16.0,
          18.0, 20.0, 22.0, 25.0, 28.0, 30.0 };

    public static double Wahl(double c) => (4 * c - 1) / (4 * c - 4) + 0.615 / c;

    public static SpringResult Run(SpringInput i)
    {
        if (!(i.F2 > 0) || !(i.F1 >= 0) || i.F1 >= i.F2 || !double.IsFinite(i.F2)) throw new ArgumentException("Нужно 0 ≤ F1 < F2.");
        if (!(i.ShearModulus > 0) || !(i.Allowable > 0)) throw new ArgumentException("Задайте G и [τ].");
        var spring = i.Spring ?? Design(i);
        if (!(spring.WireD > 0) || !(spring.MeanD > spring.WireD) || !(spring.Coils > 0)) throw new ArgumentException("Нужно d > 0, D > d, n > 0.");
        double c = spring.Index, k = Wahl(c);
        double stiff = i.ShearModulus * Math.Pow(spring.WireD, 4) / (8 * Math.Pow(spring.MeanD, 3) * spring.Coils);
        double f1 = i.F1 / stiff, f2 = i.F2 / stiff;
        double tau2 = k * 8 * i.F2 * spring.MeanD / (Math.PI * Math.Pow(spring.WireD, 3));
        double solid = (spring.Coils + i.EndCoils) * spring.WireD;
        double free = solid + 1.1 * f2;
        return new SpringResult
        {
            Spring = spring, Designed = i.Spring is null, Wahl = k, Stiffness = stiff, F1Deflection = f1, F2Deflection = f2,
            Tau2 = tau2, Allowable = i.Allowable, SolidLength = solid, FreeLength = free,
            Pitch = spring.WireD + 1.1 * f2 / spring.Coils, Slenderness = free / spring.MeanD,
        };
    }

    /// <summary>Подбор проволоки и числа витков по F1, F2, ходу и индексу.</summary>
    public static Spring Design(SpringInput i)
    {
        if (!(i.Stroke > 0)) throw new ArgumentException("Для подбора задайте рабочий ход h > 0.");
        if (!(i.Index >= 4 && i.Index <= 12)) throw new ArgumentException("Индекс пружины c = D/d — от 4 до 12.");
        double k = Wahl(i.Index);
        double dReq = Math.Sqrt(8 * k * i.F2 * i.Index / (Math.PI * i.Allowable));
        if (dReq > Wires[^1] * 1e-3 + 1e-12)
            throw new ArgumentException($"Нужна проволока ⌀{dReq * 1e3:0.#} мм — больше ⌀{Wires[^1]:0} мм из ряда: уменьшите силу, индекс c или поставьте несколько пружин.");
        double d = Wires.First(w => w * 1e-3 >= dReq - 1e-12) * 1e-3;
        double D = i.Index * d;
        double n = i.ShearModulus * Math.Pow(d, 4) * i.Stroke / (8 * Math.Pow(D, 3) * (i.F2 - i.F1));
        n = Math.Max(2, Math.Round(n * 2) / 2);
        return new Spring(d, D, n);
    }
}
