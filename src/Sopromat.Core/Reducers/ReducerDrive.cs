using Sopromat.Core.Analysis;
using Sopromat.Core.Machine;
using Sopromat.Core.Model;
using Sopromat.Core.Shafts;

namespace Sopromat.Core.Reducers;

/// <summary>Привод редуктора: подбор двигателя и передаточных чисел ступеней, подбор муфт.</summary>
public static partial class ReducerAnalysis
{
    /// <summary>
    /// Кинематический расчёт привода: двигатель, передаточные числа ступеней (геометрия подбирается заново), момент и
    /// частота входного вала, момент инерции ротора; валы строятся заново под новые нагрузки.
    /// </summary>
    public static DriveResult ApplyDrive(Reducer r, double outputPower, double outputSpeed)
    {
        var d = Drive.Select(outputPower, outputSpeed, r.Stages.Select(s => s.Kind).ToList());
        var c = d.Chosen;
        r.Motor = c.Motor.Designation; r.OutputPower = outputPower; r.OutputSpeed = outputSpeed;
        r.N1 = c.Motor.Speed;
        r.T1 = Math.Round(d.RequiredPower * Drive.CouplingEfficiency / (c.Motor.Speed * Math.PI / 30), 2);   // через входную муфту
        r.MotorInertia = c.Motor.J;
        for (int k = 0; k < r.Stages.Count; k++)
            r.Stages[k] = r.Stages[k] with { U = Math.Round(c.StageRatios[k], 2), Module = 0, Z1 = 0, Z2 = 0, Width = 0, X1 = 0, X2 = 0 };
        // КПД червячной ступени при подборе двигателя — справочная оценка; после подбора передач момент входного
        // вала уточняется по их фактическому КПД, чтобы на выходе была заданная мощность.
        for (int it = 0; it < 3; it++)
        {
            var (kin, _) = Gears(r);
            double pOut = kin[^1].T * kin[^1].N * Math.PI / 30;
            if (Math.Abs(pOut - outputPower) < 0.005 * outputPower) break;
            r.T1 = Math.Round(r.T1 * outputPower / pOut, 2);
        }
        CreateShafts(r);
        SelectCouplings(r);
        return d;
    }

    /// <summary>
    /// Подбор входной и выходной муфт по моменту и диаметрам концов (вход — ещё и вал двигателя, если он подобран);
    /// крутильная жёсткость принятых муфт — в расчёт крутильных колебаний. Возвращает замечания (пусто — всё подобрано).
    /// </summary>
    public static List<string> SelectCouplings(Reducer r)
    {
        var notes = new List<string>();
        if (r.Shafts.Count != r.Stages.Count + 1 || r.Stages.Count == 0) { notes.Add("Сначала постройте валы."); return notes; }
        var (kin, _) = Gears(r);
        double EndD(Sopromat.Core.Shafts.Shaft s, double x) => s.DiameterAt(Math.Clamp(x, 0, s.Length - 1e-9)) * 1e3;
        var inD = new List<double> { EndD(r.Shafts[0], r.InputX) };
        if (Drive.Motors.FirstOrDefault(m => m.Designation == r.Motor) is { } motor) inD.Add(motor.ShaftD);
        string why;
        if (r.InputCoupling)
        {
            var c = Couplings.Select(r.InputCouplingKind, kin[0].T, kin[0].N, inD, out why);
            r.InputCouplingName = c?.Designation ?? "";
            if (c is not null) r.InputCouplingStiffness = Math.Round(c.Stiffness / 10) * 10;
            if (why.Length > 0) notes.Add("Входная муфта: " + why);
        }
        if (r.OutputCoupling)
        {
            var c = Couplings.Select(r.OutputCouplingKind, kin[^1].T, kin[^1].N, new[] { EndD(r.Shafts[^1], r.OutputX) }, out why);
            r.OutputCouplingName = c?.Designation ?? "";
            if (c is not null) r.OutputCouplingStiffness = Math.Round(c.Stiffness / 10) * 10;
            if (why.Length > 0) notes.Add("Выходная муфта: " + why);
        }
        return notes;
    }
}
