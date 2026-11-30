namespace Sopromat.Core.Reducers;

/// <summary>Требование ступени к маслу: скорость (окружная или скольжения), σH, требуемая вязкость при 40 °C, мм²/с.</summary>
public sealed record StageOil(int Stage, StageKind Kind, double Speed, double SigmaH, double Viscosity);

/// <summary>Тепловой баланс червячного редуктора.</summary>
public sealed record ThermalCheck(double Loss, double Area, double Temperature, double TemperatureWithFan, double Allowable)
{
    public bool Ok => Temperature <= Allowable;
    public bool FanEnough => TemperatureWithFan <= Allowable;
}

public sealed class LubricationResult
{
    public required IReadOnlyList<StageOil> Stages { get; init; }
    public required double Viscosity { get; init; }
    public required string Oil { get; init; }
    public required double OilGradeViscosity { get; init; }
    /// <summary>Объём масляной ванны, л (наименьший и наибольший по норме на кВт).</summary>
    public required (double min, double max) Volume { get; init; }
    /// <summary>Погружение колеса тихоходной ступени, мм: от 2m (не меньше 10) до ¼·d2.</summary>
    public required (double min, double max) Immersion { get; init; }
    public ThermalCheck? Thermal { get; init; }
    public required IReadOnlyList<string> Notes { get; init; }
    /// <summary>Окунание годится (окружная скорость не больше 12.5 м/с) и тепловой режим в норме.</summary>
    public bool Ok => Thermal is not { Ok: false } && Stages.All(s => s.Kind == StageKind.Worm || s.Speed <= 12.5);
}

/// <summary>
/// Смазка и тепловой режим (П. Ф. Дунаев, О. П. Леликов «Конструирование узлов и деталей машин», гл. 11):
/// требуемая вязкость масла при 40 °C — по контактному напряжению и окружной скорости (червячные — по скорости
/// скольжения), марка — ближайшая не меньшей вязкости из индустриальных масел ГОСТ 17479.4; ванна 0.4…0.8 л на кВт
/// на ступень; колесо тихоходной ступени погружено на 2m…¼·d2. Червячный редуктор: t = t0 + P1·(1 − η)/(Kt·A·(1 + ψ))
/// ≤ [t] = 95 °C, A ≈ 20·aw^1.7 м² (aw в м), Kt = 14 Вт/(м²·°C), ψ = 0.3 (отвод в раму); с вентилятором на валу червяка —
/// t = t0 + P1·(1 − η)/((0.65·(1 + ψ)·Kt + 0.35·Ktв)·A), Ktв по частоте червяка.
/// </summary>
public static class Lubrication
{
    public const double AllowableTemperature = 95, Ambient = 20, Kt = 14, Psi = 0.3;

    /// <summary>Индустриальные масла (ГОСТ 17479.4): марка и средняя вязкость при 40 °C, мм²/с.</summary>
    public static IReadOnlyList<(string name, double nu)> Oils { get; } = new[]
    {
        ("И-Г-А-32", 32.0), ("И-Г-А-46", 46.0), ("И-Г-А-68", 68.0), ("И-Г-С-100", 100.0), ("И-Т-Д-150", 150.0),
        ("И-Т-Д-220", 220.0), ("И-Т-Д-320", 320.0), ("И-Т-Д-460", 460.0), ("И-Т-Д-680", 680.0),
    };

    /// <summary>Требуемая вязкость при 40 °C, мм²/с: зубчатые — по σH (МПа) и v (м/с); червячные — по vs.</summary>
    public static double RequiredViscosity(StageKind kind, double sigmaH, double speed)
    {
        int col = speed <= 2 ? 0 : speed <= 5 ? 1 : 2;
        if (kind == StageKind.Worm) return new[] { 460.0, 320, 220 }[col];
        double[] row = sigmaH <= 600 ? new[] { 34.0, 28, 22 } : sigmaH <= 1000 ? new[] { 60.0, 50, 40 } : new[] { 70.0, 60, 50 };
        return row[col];
    }

    /// <summary>Коэффициент теплопередачи при обдуве вентилятором на валу червяка, Вт/(м²·°C).</summary>
    public static double FanKt(double n) => n <= 750 ? 17 : n <= 1000 ? 21 : n <= 1500 ? 29 : 40;

    public static LubricationResult Analyze(Reducer r, IReadOnlyList<ShaftKinematics> kin, IReadOnlyList<StageResult> gears)
    {
        var stages = new List<StageOil>();
        var notes = new List<string>();
        for (int k = 0; k < gears.Count; k++)
        {
            var g = gears[k];
            double speed, sigma;
            if (g.Worm is { } w) { speed = w.Vs; sigma = w.SigmaH; }
            else
            {
                speed = Math.PI * g.D1 * 1e-3 * kin[k].N / 60;
                sigma = g.Cylindrical?.SigmaH ?? g.Bevel?.SigmaH ?? 0;
            }
            stages.Add(new StageOil(k + 1, g.Kind, speed, sigma, RequiredViscosity(g.Kind, sigma, speed)));
            if (g.Kind != StageKind.Worm && speed > 12.5)
                notes.Add($"Ступень {k + 1}: окружная скорость {speed:0.#} м/с > 12.5 — смазка окунанием не годится, нужна струйная.");
        }
        // Одно масло на редуктор: по наибольшему требованию (обычно тихоходная или червячная ступень).
        double nu = stages.Max(s => s.Viscosity);
        var oil = Oils.FirstOrDefault(o => o.nu >= nu * 0.9);
        if (oil.name is null) oil = Oils[^1];
        double p = kin[0].Power / 1e3;
        var volume = (0.4 * p * gears.Count, 0.8 * p * gears.Count);
        var low = gears[^1];
        double imMin = Math.Max(10, 2 * low.Module), imMax = 0.25 * low.D2;
        if (imMin > imMax) { imMax = imMin; notes.Add("Колесо тихоходной ступени мало — погружение не меньше 10 мм."); }

        ThermalCheck? thermal = null;
        if (gears.Select((g, k) => (g, k)).FirstOrDefault(x => x.g.Worm is not null) is { g: not null } wk)
        {
            var w = wk.g.Worm!;
            double pIn = kin[wk.k].Power, loss = pIn * (1 - w.Efficiency);
            double area = 20 * Math.Pow(w.Aw * 1e-3, 1.7);
            double t = Ambient + loss / (Kt * area * (1 + Psi));
            double tFan = Ambient + loss / ((0.65 * (1 + Psi) * Kt + 0.35 * FanKt(kin[wk.k].N)) * area);
            thermal = new ThermalCheck(loss, area, t, tFan, AllowableTemperature);
            if (!thermal.Ok)
                notes.Add(thermal.FanEnough
                    ? $"Перегрев {t:0} °C > {AllowableTemperature:0} °C: поставьте вентилятор на вал червяка (с ним {tFan:0} °C) или рёбра на корпус."
                    : $"Перегрев {t:0} °C и с вентилятором {tFan:0} °C > {AllowableTemperature:0} °C: увеличьте aw, заходность (выше КПД) или примените водяное охлаждение.");
        }
        return new LubricationResult
        {
            Stages = stages, Viscosity = nu, Oil = oil.name!, OilGradeViscosity = oil.nu, Volume = volume,
            Immersion = (imMin, imMax), Thermal = thermal, Notes = notes,
        };
    }
}
