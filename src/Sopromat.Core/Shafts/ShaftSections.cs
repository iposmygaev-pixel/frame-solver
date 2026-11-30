using Sopromat.Core.Analysis;
using Sopromat.Core.Model;
using Sopromat.Core.Results;

namespace Sopromat.Core.Shafts;

/// <summary>Расчётные сечения вала: где проверять (уступы, пазы, шлицы, посадки, канавки — в точке наибольших усилий), коэффициенты концентрации и запасы по ГОСТ 25.504.</summary>
public static partial class ShaftAnalysis
{
    private static List<ShaftSectionCheck> Sections(Shaft shaft, Func<double, (double m, double t, double n)> forces,
        List<ShaftStation> stations)
    {
        var raw = new List<Raw>();
        double sb = shaft.Material.UltimateStrength;
        static (double a, double w, double wp) Solid(double d, double bore) =>
            (Math.PI * (d * d - bore * bore) / 4, Math.PI * (Math.Pow(d, 4) - Math.Pow(bore, 4)) / (32 * d),
             Math.PI * (Math.Pow(d, 4) - Math.Pow(bore, 4)) / (16 * d));

        // Галтели в переходах ступеней.
        for (int i = 0; i + 1 < shaft.Steps.Count; i++)
        {
            var a = shaft.Steps[i]; var b = shaft.Steps[i + 1];
            if (Math.Abs(a.Diameter - b.Diameter) < 1e-9) continue;
            var small = a.Diameter < b.Diameter ? a : b;
            double bigD = Math.Max(a.Diameter, b.Diameter), d = small.Diameter, r = Math.Max(a.FilletRight, StressConcentration.SharpRadius);
            double alphaS = StressConcentration.FilletBending(bigD, d, r), alphaT = StressConcentration.FilletTorsion(bigD, d, r);
            var (ar, w, wp) = Solid(d, small.Bore);
            raw.Add(new Raw($"Галтель {i + 1}–{i + 2} (r = {r * 1e3:0.##} мм)", ShaftSectionKind.Fillet, shaft.StepStart(i + 1), d, ar, w, wp,
                StressConcentration.Effective(alphaS, r, sb, false), StressConcentration.Effective(alphaT, r, sb, true), alphaS, false,
                $"галтель: ασ = {alphaS:0.00}, ατ = {alphaT:0.00} (D/d = {bigD / d:0.00}, r/d = {r / d:0.000}), K = 1 + q(α − 1)"));
        }

        // Соединения: сечение с наибольшими усилиями на участке.
        foreach (var j in shaft.Joints)
        {
            double xBest = j.Kind == JointKind.RingGroove ? j.Start + j.Length / 2 : BestX(j.Start, j.End, forces, stations);
            var step = shaft.Steps[shaft.StepAt(Math.Clamp(xBest, 0, shaft.Length - 1e-9))];
            double d = step.Diameter, bore = step.Bore;
            string name = JointName(j.Kind) + (j.Note.Length > 0 ? $" ({j.Note})" : "");
            switch (j.Kind)
            {
                case JointKind.Keyway:
                {
                    var (a, w, wp) = Solid(d, bore);
                    double cut = j.Width * j.Depth * Math.Pow(d - j.Depth, 2) / (2 * d);
                    var (ks, kt) = StressConcentration.Keyway(j.Cutter, sb);
                    raw.Add(new Raw($"{name}, {j.Width * 1e3:0.#}×{j.Depth * 1e3:0.#}", ShaftSectionKind.Keyway, xBest, d,
                        a - j.Width * j.Depth, w - cut, wp - cut, ks, kt, null, false,
                        $"шпоночный паз ({(j.Cutter == KeywayCutter.EndMill ? "концевая" : "дисковая")} фреза): табличные Kσ, Kτ; W, Wp — за вычетом паза"));
                    break;
                }
                case JointKind.StraightSpline or JointKind.InvoluteSpline:
                {
                    double din = d - 2 * Math.Max(j.Depth, 0);
                    var (a, w, wp) = Solid(din, Math.Min(bore, din * 0.9));
                    var (ks, kt) = StressConcentration.Spline(j.Kind == JointKind.InvoluteSpline, sb);
                    raw.Add(new Raw(name, ShaftSectionKind.Spline, xBest, d, a, w, wp, ks, kt, null, false,
                        $"шлицы: табличные Kσ, Kτ; W, Wp — по внутреннему диаметру {din * 1e3:0.#} мм"));
                    break;
                }
                case JointKind.PressFit:
                {
                    var (a, w, wp) = Solid(d, bore);
                    var (ks, kt) = StressConcentration.PressFitRatio(d, sb);
                    // Концентрация — у краёв ступицы; проверяется край с большими усилиями.
                    double edge = forces(j.Start).m >= forces(j.End).m ? j.Start : j.End;
                    raw.Add(new Raw(name, ShaftSectionKind.PressFit, edge, d, a, w, wp, ks, kt, null, true,
                        "посадка с натягом: Kσ/Kd = (0.38 + 1.48·lg d)(0.305 + 0.0014·σв), Kτ/Kd = 0.6·Kσ/Kd + 0.4"));
                    break;
                }
                default:
                {
                    double dn = d - 2 * j.Depth;
                    var (a, w, wp) = Solid(dn, Math.Min(bore, dn * 0.9));
                    var (ks, kt) = StressConcentration.RingGroove;
                    raw.Add(new Raw(name, ShaftSectionKind.RingGroove, xBest, d, a, w, wp, ks, kt, null, false,
                        $"канавка под кольцо: Kσ = {ks}, Kτ = {kt} (оценка сверху); W — по дну канавки ⌀{dn * 1e3:0.#} мм"));
                    break;
                }
            }
        }

        // Гладкие участки: на каждой ступени — сечение с наибольшим эквивалентным напряжением.
        for (int i = 0; i < shaft.Steps.Count; i++)
        {
            var s = shaft.Steps[i];
            double a0 = shaft.StepStart(i), a1 = a0 + s.Length;
            var (ar, w, wp) = Solid(s.Diameter, s.Bore);
            var inside = stations.Where(p => p.X >= a0 - 1e-9 && p.X <= a1 + 1e-9).ToList();
            if (inside.Count == 0) continue;
            var best = inside.MaxBy(p => Math.Sqrt(Math.Pow(p.M / w + Math.Abs(p.N) / ar, 2) + 4 * Math.Pow(p.T / wp, 2)));
            if (best.M < 1e-9 && Math.Abs(best.T) < 1e-9) continue;
            // То же сечение того же диаметра уже проверяется с концентратором — гладкое не повторяем.
            if (raw.Any(q => Math.Abs(q.X - best.X) < 1e-7 && Math.Abs(q.D - s.Diameter) < 1e-9)) continue;
            raw.Add(new Raw($"Ступень {i + 1}, ⌀{s.Diameter * 1e3:0.#}", ShaftSectionKind.Smooth, best.X, s.Diameter, ar, w, wp, 1, 1, null, false,
                "гладкий участок: без концентраторов"));
        }

        return raw.Select(r =>
        {
            var (m, t, n) = forces(r.X);
            return new ShaftSectionCheck
            {
                Name = r.Name, Kind = r.Kind, X = r.X, D = r.D, A = r.A, W = r.W, Wp = r.Wp, M = m, T = t, N = n,
                KSigma = r.KSigma, KTau = r.KTau, AlphaSigma = r.Alpha, KIncludesSize = r.IncludesSize, Basis = r.Basis,
            };
        }).OrderBy(s => s.X).ToList();
    }

    /// <summary>Сечение участка [a; b] с наибольшими усилиями (по √(M² + T²)).</summary>
    private static double BestX(double a, double b, Func<double, (double m, double t, double n)> forces, List<ShaftStation> stations)
    {
        var cand = stations.Where(s => s.X >= a - 1e-9 && s.X <= b + 1e-9).Select(s => s.X).Append(a).Append(b);
        return cand.MaxBy(x => { var f = forces(x); return f.m * f.m + f.t * f.t; });
    }

    /// <summary>Коэффициенты запаса сечения: статический по текучести и усталостный.</summary>
    private static ShaftSectionCheck Check(ShaftSectionCheck s, Shaft shaft, double sigmaM1, double tauM1)
    {
        var mat = shaft.Material; var design = shaft.Design;
        double sb = mat.UltimateStrength;
        double kd = StressConcentration.SizeFactor(s.D, sb);
        var (kfs, kft) = StressConcentration.Roughness(design.Finish, sb);
        double kv = design.Hardening > 0 ? design.Hardening : 1;
        double ksRatio = s.KIncludesSize ? s.KSigma : s.KSigma / kd;
        double ktRatio = s.KIncludesSize ? s.KTau : s.KTau / kd;
        double ksd = (ksRatio + 1 / kfs - 1) / kv, ktd = (ktRatio + 1 / kft - 1) / kv;

        double psiS = 0.02 + 2e-4 * (sb / 1e6), psiT = 0.5 * psiS;
        // Вращающийся вал: изгиб — симметричный цикл; осевая сила — постоянная; кручение — отнулевой цикл.
        double sa = s.SigmaBend, sm = s.SigmaAxial, ta = s.Tau / 2, tm = s.Tau / 2;
        double sS = sa + sm > 0 ? sigmaM1 / (ksd * sa + psiS * sm) : double.PositiveInfinity;
        double sT = ta > 0 ? tauM1 / (ktd * ta + psiT * tm) : double.PositiveInfinity;
        double S = double.IsPositiveInfinity(sS) ? sT : double.IsPositiveInfinity(sT) ? sS : sS * sT / Math.Sqrt(sS * sS + sT * sT);
        if (!(sigmaM1 > 0)) S = sS = sT = double.NaN;
        double eq = s.SigmaEq;
        return s with
        {
            Kd = kd, KFSigma = kfs, KFTau = kft, KSigmaD = ksd, KTauD = ktd, SSigma = sS, STau = sT, S = S,
            StaticSafety = eq > 0 ? mat.YieldStrength / (eq * design.PeakFactor) : double.PositiveInfinity,
        };
    }
}
