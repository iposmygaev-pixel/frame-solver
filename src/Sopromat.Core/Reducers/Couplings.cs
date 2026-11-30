namespace Sopromat.Core.Reducers;

public enum CouplingKind
{
    /// <summary>Упругая втулочно-пальцевая (МУВП, ГОСТ 21424): компенсирует несоосность, демпфирует, крутильно податлива.</summary>
    Elastic,
    /// <summary>Зубчатая (ГОСТ 5006): большие моменты, крутильно жёсткая.</summary>
    Gear,
}

/// <summary>
/// Типоразмер муфты: номинальный момент, Н·м; диапазон диаметров посадочных отверстий, мм; наибольшая частота
/// вращения, об/мин; крутильная жёсткость, Н·м/рад (ориентировочно: МУВП — закручивание резиновых втулок
/// около 1.5° при номинальном моменте; зубчатая — около 0.05°).
/// </summary>
public sealed record CouplingSize(CouplingKind Kind, double Torque, double DMin, double DMax, double MaxSpeed)
{
    public string Designation => Kind == CouplingKind.Elastic ? $"МУВП {Torque:0.#}" : $"Зубчатая {Torque:0}";
    public double Stiffness => Torque / ((Kind == CouplingKind.Elastic ? 1.5 : 0.05) * Math.PI / 180);
}

/// <summary>Подбор муфты: наименьший типоразмер с Tном ≥ Kр·T, отверстиями под оба вала и допустимой частотой.</summary>
public static class Couplings
{
    /// <summary>Коэффициент режима работы для привода от электродвигателя (Дунаев: 1.25…1.5).</summary>
    public const double ServiceFactor = 1.3;

    public static IReadOnlyList<CouplingSize> Sizes { get; } = new[]
    {
        new CouplingSize(CouplingKind.Elastic, 31.5, 16, 19, 6300), new CouplingSize(CouplingKind.Elastic, 63, 20, 24, 5700),
        new CouplingSize(CouplingKind.Elastic, 125, 25, 28, 4600), new CouplingSize(CouplingKind.Elastic, 250, 32, 40, 3800),
        new CouplingSize(CouplingKind.Elastic, 500, 40, 45, 3600), new CouplingSize(CouplingKind.Elastic, 710, 45, 56, 3000),
        new CouplingSize(CouplingKind.Elastic, 1000, 50, 63, 2850), new CouplingSize(CouplingKind.Elastic, 2000, 63, 80, 2300),
        new CouplingSize(CouplingKind.Elastic, 4000, 80, 90, 1800), new CouplingSize(CouplingKind.Elastic, 8000, 100, 125, 1500),
        new CouplingSize(CouplingKind.Gear, 1000, 25, 40, 6300), new CouplingSize(CouplingKind.Gear, 1600, 30, 50, 5000),
        new CouplingSize(CouplingKind.Gear, 3150, 40, 60, 4000), new CouplingSize(CouplingKind.Gear, 5600, 50, 75, 3350),
        new CouplingSize(CouplingKind.Gear, 8000, 60, 90, 2800), new CouplingSize(CouplingKind.Gear, 11800, 75, 105, 2500),
        new CouplingSize(CouplingKind.Gear, 19000, 90, 125, 2120), new CouplingSize(CouplingKind.Gear, 23600, 100, 140, 1900),
    };

    /// <summary>
    /// Муфта на момент <paramref name="torque"/> (Н·м) между валами диаметрами <paramref name="diameters"/> (мм) при
    /// частоте <paramref name="speed"/> (об/мин); null — подходящей нет (причина — в <paramref name="reason"/>).
    /// </summary>
    public static CouplingSize? Select(CouplingKind kind, double torque, double speed, IReadOnlyList<double> diameters, out string reason)
    {
        double tCalc = ServiceFactor * torque;
        var ofKind = Sizes.Where(s => s.Kind == kind).OrderBy(s => s.Torque).ToList();
        var byTorque = ofKind.Where(s => s.Torque >= tCalc).ToList();
        if (byTorque.Count == 0) { reason = $"Расчётный момент {tCalc:0} Н·м больше, чем у муфт каталога ({ofKind[^1].Torque:0} Н·м)."; return null; }
        var fit = byTorque.FirstOrDefault(s => diameters.All(d => d >= s.DMin - 1e-9 && d <= s.DMax + 1e-9) && speed <= s.MaxSpeed);
        if (fit is not null) { reason = ""; return fit; }
        // По моменту проходит, но отверстия не подходят: берём муфту по наибольшему диаметру (вал больше нужного — это нормально).
        double dMax = diameters.Count > 0 ? diameters.Max() : 0;
        var byBore = byTorque.FirstOrDefault(s => dMax <= s.DMax + 1e-9 && speed <= s.MaxSpeed);
        if (byBore is not null && diameters.All(d => d <= byBore.DMax + 1e-9))
        {
            reason = $"Диаметры {string.Join(" и ", diameters.Select(d => d.ToString("0")))} мм не укладываются в одну полумуфту по моменту — принята {byBore.Designation} (⌀{byBore.DMin:0}…{byBore.DMax:0}); меньший вал — с переходной втулкой или расточкой полумуфты.";
            return byBore;
        }
        reason = $"Нет муфты {(kind == CouplingKind.Elastic ? "МУВП" : "зубчатой")} на {tCalc:0} Н·м с отверстием ⌀{dMax:0} мм и частотой {speed:0} об/мин.";
        return null;
    }
}
