using Avalonia;
using Avalonia.Media.Imaging;
using SkiaSharp;
using Sopromat.App.Report;
using Sopromat.Core.Shafts;
using static Sopromat.App.Editor.Units;

namespace Sopromat.App.Shafts;

/// <summary>Отчёт PDF по валу: исходные данные, вал с эпюрами, реакции, проверка расчётных сечений, вывод.</summary>
public sealed class ShaftReport : PdfWriter
{
    private const double mm = 1e-3;
    private readonly ShaftDocument _doc;

    private ShaftReport(Stream stream, ShaftDocument doc, PdfStamp? stamp, int total) : base(stream, doc.Shaft.Name, stamp, total) => _doc = doc;

    /// <param name="stamp">Основная надпись по ЕСКД (null — простой отчёт).</param>
    public static void Write(Stream stream, ShaftDocument doc, PdfStamp? stamp = null) =>
        WriteTwoPass(stream, stamp, (s, total) => new ShaftReport(s, doc, stamp, total), r => r.Build());

    private static string F(double v, string fmt) => double.IsFinite(v) ? v.ToString(fmt, Culture) : "∞";

    private void Build()
    {
        var s = _doc.Shaft;
        NewPage();
        Text($"Расчёт вала: {s.Name}", 16, bold: true);
        Paragraph($"Дата: {DateTime.Now:dd.MM.yyyy}. Единицы: мм, Н, Н·м, МПа. Расчёт: Sopromat, модуль «Вал».", gray: true);
        WriteSections(this, _doc, "", 1);
    }

    /// <summary>
    /// Разделы расчёта вала в любой отчёт: исходные данные, вал и эпюры, реакции, сечения, соединения, подшипники,
    /// жёсткость, вывод. prefix — номер родительского раздела («4.1.»), level — уровень заголовков.
    /// </summary>
    internal static void WriteSections(PdfWriter w, ShaftDocument doc, string n, int level)
    {
        var s = doc.Shaft;
        var r = doc.Result!;
        w.Heading($"{n}1. Исходные данные", level);
        var m = s.Material;
        w.Paragraph($"Материал: {m.Name}; E = {m.E / 1e6:0} МПа, σт = {m.YieldStrength / 1e6:0} МПа, σв = {m.UltimateStrength / 1e6:0} МПа; " +
                  $"σ−1 = {r.SigmaMinus1 / 1e6:0} МПа, τ−1 = {r.TauMinus1 / 1e6:0} МПа.");
        w.Paragraph($"Запас по текучести n = {s.Design.StaticSafety:0.##} ([σ] = {r.AllowableStress / 1e6:0} МПа); требуемый запас выносливости [S] = {s.Design.FatigueSafety:0.##}; " +
                  $"шероховатость Rz {StressConcentration.Rz(s.Design.Finish):0.#} мкм; упрочнение Kv = {s.Design.Hardening:0.##}.");
        w.Paragraph(s.Design.Modes.Count == 0
            ? $"Нагрузки — номинальные (один режим); перегрузка при пуске Kп = {s.Design.PeakFactor:0.##}."
            : $"Режимы нагружения (доля времени × коэффициент): {string.Join("; ", s.Design.Modes.Select(m => $"{m.Share:0.###}×{m.Factor:0.###}"))}. " +
              $"Вал рассчитан на наибольший длительный режим (×{r.LoadFactor:0.##}), статическая прочность — при перегрузке Kп = {s.Design.PeakFactor:0.##}, " +
              "подшипники — на эквивалентную нагрузку по режимам.");
        w.SubHeading("Ступени");
        w.Table(new[] { "№", "от x", "Длина", "⌀", "⌀ отв.", "Галтель r", "Фаски" }, new float[] { 20, 45, 45, 40, 45, 55, 60 },
            s.Steps.Select((st, i) => new[]
            {
                $"{i + 1}", (s.StepStart(i) / mm).ToString("0.#", Culture), (st.Length / mm).ToString("0.#", Culture), (st.Diameter / mm).ToString("0.#", Culture),
                st.Bore > 0 ? (st.Bore / mm).ToString("0.#", Culture) : "—",
                i + 1 < s.Steps.Count ? (st.FilletRight / mm).ToString("0.##", Culture) : "—",
                $"{st.ChamferLeft / mm:0.#} / {st.ChamferRight / mm:0.#}",
            }));
        if (s.Joints.Count > 0)
        {
            w.SubHeading("Соединения и ослабления");
            w.Table(new[] { "Вид", "от x", "Длина", "b", "t", "Примечание" }, new float[] { 120, 45, 45, 35, 35, 120 },
                s.Joints.Select(j => new[]
                {
                    ShaftAnalysis.JointName(j.Kind), (j.Start / mm).ToString("0.#", Culture), (j.Length / mm).ToString("0.#", Culture),
                    j.Width > 0 ? (j.Width / mm).ToString("0.#", Culture) : "—", j.Depth > 0 ? (j.Depth / mm).ToString("0.#", Culture) : "—", j.Note,
                }));
        }
        w.SubHeading("Нагрузки");
        w.Table(new[] { "x", "Fв, Н", "Fг, Н", "Fa, Н", "Mв, Н·м", "Mг, Н·м", "T, Н·м", "Примечание" }, new float[] { 40, 50, 50, 50, 50, 50, 50, 110 },
            s.Loads.Select(l => new[]
            {
                (l.X / mm).ToString("0.#", Culture), l.Fv.ToString("0.#", Culture), l.Fh.ToString("0.#", Culture), l.Fa.ToString("0.#", Culture),
                l.Mv.ToString("0.#", Culture), l.Mh.ToString("0.#", Culture), l.T.ToString("0.#", Culture), l.Note,
            }));

        w.Heading($"{n}2. Вал и эпюры", level, keepWithNext: w.ImageHeightFor(2000, 1800) + 30);   // заголовок — вместе с рисунком
        w.Image(Render(doc), "Вал (в масштабе) и эпюры: Mв, Mг — изгибающие моменты в плоскостях, M — суммарный, T — крутящий, σэкв — номинальное эквивалентное напряжение.");

        w.Heading($"{n}3. Реакции опор", level);
        w.Table(new[] { "Опора", "x, мм", "Rв, Н", "Rг, Н", "R, Н", "Fa, Н", "θ, мрад" }, new float[] { 40, 45, 55, 55, 60, 50, 50 },
            r.Reactions.Select(x => new[]
            {
                ((char)('A' + x.Index)).ToString(), (x.X / mm).ToString("0.#", Culture), x.Rv.ToString("0", Culture), x.Rh.ToString("0", Culture),
                x.R.ToString("0", Culture), x.Ra.ToString("0", Culture), (x.Slope * 1e3).ToString("0.000", Culture),
            }));
        var f = r.MaxDeflection;
        w.Paragraph($"Наибольший прогиб {f.W / mm:0.000} мм в сечении x = {f.X / mm:0} мм.");

        w.Heading($"{n}4. Проверка расчётных сечений", level);
        w.Paragraph("Статика: σэкв = √(σ² + 4τ²) (III теория, номинальные напряжения) ≤ [σ]. Выносливость (ГОСТ 25.504): KσD = (Kσ/Kd + 1/KF − 1)/Kv, " +
                  "Sσ = σ−1/(KσD·σa + ψσ·σm), Sτ = τ−1/(KτD·τa + ψτ·τm), S = Sσ·Sτ/√(Sσ² + Sτ²); изгиб — симметричный цикл, кручение — отнулевой.");
        w.Table(new[] { "x", "Сечение", "⌀", "M", "T", "σэкв", "nт", "Kσ", "Kτ", "KσD", "KτD", "S" },
            new float[] { 30, 150, 28, 38, 38, 38, 30, 32, 32, 34, 34, 34 },
            r.Sections.Select(c => new[]
            {
                (c.X / mm).ToString("0.#", Culture), c.Name, (c.D / mm).ToString("0.#", Culture), F(c.M, "0.0"), F(c.T, "0.0"),
                F(c.SigmaEq / 1e6, "0.0"), F(c.StaticSafety, "0.0"), F(c.KSigma, "0.00") + (c.KIncludesSize ? "*" : ""),
                F(c.KTau, "0.00") + (c.KIncludesSize ? "*" : ""), F(c.KSigmaD, "0.00"), F(c.KTauD, "0.00"), F(c.S, "0.00"),
            }),
            row => double.TryParse(row[^1], System.Globalization.NumberStyles.Float, Culture, out var sv) && sv < r.RequiredFatigueSafety);
        w.Paragraph("* — для посадки с натягом отношение K/Kd (масштабный фактор учтён). Галтель: ασ, ατ по Петерсону, K = 1 + q(α − 1). " +
                  "Шпоночный паз и шлицы: Kσ, Kτ по справочным таблицам (Дунаев, Леликов); канавка под стопорное кольцо — оценка сверху.", gray: true);

        w.Heading($"{n}5. Шпонки, шлицы, посадки", level);
        if (r.Joints.Count == 0) w.Paragraph("Соединений на валу нет.", gray: true);
        else
        {
            w.Table(new[] { "Соединение", "T, Н·м", "lp, мм", "σсм / [σ]см", "τср / [τ]ср", "p, МПа", "натяг ≥, мкм", "посадка", "Итог" },
                new float[] { 140, 36, 32, 54, 54, 36, 46, 44, 44 },
                r.Joints.Select(j => new[]
                {
                    j.Name, F(j.Torque, "0"), (j.WorkingLength / mm).ToString("0.#", Culture),
                    j.Kind == JointKind.PressFit ? "—" : $"{F(j.Crush / 1e6, "0")} / {F(j.AllowableCrush / 1e6, "0")}",
                    j.Kind == JointKind.Keyway ? $"{F(j.Shear / 1e6, "0")} / {F(j.AllowableShear / 1e6, "0")}" : "—",
                    j.Kind == JointKind.PressFit ? F(j.Pressure / 1e6, "0.0") : "—",
                    j.Kind == JointKind.PressFit ? F(j.MeasuredInterference * 1e6, "0") : "—",
                    j.Kind == JointKind.PressFit ? j.Fit?.Name ?? "нет" : "—",
                    j.Ok ? "OK" : "не проходит",
                }), row => row[^1] != "OK");
            foreach (var j in r.Joints.Where(j => j.Kind == JointKind.PressFit || !j.Ok)) w.Paragraph($"{j.Name}: {j.Detail}", red: !j.Ok, gray: j.Ok);
        }

        w.Heading($"{n}6. Подшипники", level);
        w.Paragraph($"P = (X·Fr + Y·Fa)·Kб·Kэ, Kб = {s.Design.BearingLoadFactor:0.##}; L10 = (C/P)^p; Lh = 10⁶·L10/(60·n), n = {s.Design.Speed:0} об/мин; требуемый ресурс {s.Design.RequiredLife:0} ч; скорректированный Lnah = a1·a23·Lh (ГОСТ 18855, надёжность {s.Design.BearingReliability:0} %); " +
                  $"статика: P0 = max(Fr, X0·Fr + Y0·Fa) при Kп = {s.Design.PeakFactor:0.##}, s0 = C0/P0 ≥ {s.Design.BearingStaticSafety:0.##}; посадки колец — ГОСТ 3325." +
                  (r.Bearings.Any(b => b.Induced > 0)
                      ? $" Радиально-упорные — установка {(s.Design.Arrangement == BearingArrangement.FaceToFace ? "враспор" : "врастяжку")}, осевые составляющие S = k·e·Fr."
                      : ""));
        w.Table(new[] { "Опора", "Fr, Н", "S, Н", "Fa, Н", "X / Y", "P, Н", "C, кН", "Lnah, ч", "s0", "Посадки", "θ / [θ], мрад", "Итог" },
            new float[] { 56, 38, 34, 36, 40, 38, 34, 46, 28, 46, 54, 40 },
            r.Bearings.Select(b => new[]
            {
                b.Name, F(b.Fr, "0"), b.Induced > 0 ? F(b.Induced, "0") : "—", F(b.Fa, "0"), $"{b.X:0.##} / {b.Y:0.##}", F(b.P, "0"), b.C > 0 ? F(b.C / 1e3, "0.#") : "—",
                double.IsNaN(b.LhAdjusted) ? "—" : F(b.LhAdjusted, "0"), double.IsInfinity(b.S0) ? "—" : F(b.S0, "0.0"), $"{b.ShaftFit}/{b.HousingFit}",
                $"{b.Slope * 1e3:0.00} / {b.AllowableSlope * 1e3:0.0}",
                b.LifeOk && b.SlopeOk ? "OK" : "не проходит",
            }), row => row[^1] != "OK");

        w.Heading($"{n}7. Жёсткость и колебания", level);
        if (r.Stiffness is { } st)
        {
            const double deg = 180 / Math.PI;
            var rows = st.Deflections.Select(d => new[] { "Прогиб: " + d.Name, $"{d.F / mm:0.0000} мм", $"{d.Allowable / mm:0.0000} мм", d.Ok ? "OK" : "не проходит" }).ToList();
            rows.Add(new[] { "Угол закручивания φ0", $"{st.TwistRate * deg:0.000} °/м", $"{st.AllowableTwist * deg:0.##} °/м", st.TwistOk ? "OK" : "не проходит" });
            rows.Add(new[] { "Полный угол закручивания", $"{st.TotalTwist * deg:0.000}°", "—", "" });
            rows.Add(new[] { "Критическая частота nкр", st.CriticalSpeed is { } nc ? $"{nc:0} об/мин" : "—",
                st.Speed > 0 && st.CriticalSpeed is { } c ? $"n = {st.Speed:0} вне {0.7 * c:0}…{1.3 * c:0}" : "—", st.CriticalOk ? "OK" : "резонанс" });
            w.Table(new[] { "Проверка", "Значение", "Допускаемое", "Итог" }, new float[] { 200, 90, 130, 60 }, rows,
                row => row[^1] is "не проходит" or "резонанс");
            w.Paragraph("Критическая частота — по Рэлею по прогибу от веса вала и масс деталей при жёстких опорах (податливость подшипников снижает её).", gray: true);
        }

        w.Heading($"{n}8. Вывод", level);
        var crit = r.Critical;
        w.Paragraph(r.StaticOk ? "Статическая прочность обеспечена во всех расчётных сечениях." : "Статическая прочность НЕ обеспечена — см. сечения с σэкв > [σ].",
            red: !r.StaticOk);
        w.Paragraph(crit is null ? "Выносливость: нет нагруженных сечений." :
            (r.FatigueOk ? "Выносливость обеспечена" : "Выносливость НЕ обеспечена") +
            $": наименьший запас S = {crit.S:0.00} (требуется {r.RequiredFatigueSafety:0.##}) — {crit.Name}, x = {crit.X / mm:0.#} мм.", red: !r.FatigueOk);
        w.Paragraph(r.JointsOk ? "Шпонки, шлицы и посадки проходят." : $"Есть непрошедшие соединения — см. раздел {n}5.", red: !r.JointsOk);
        w.Paragraph(r.BearingsOk ? "Ресурс и углы поворота подшипников в норме." : $"Подшипники не проходят по ресурсу или перекосу — см. раздел {n}6.", red: !r.BearingsOk);
        w.Paragraph(r.StiffnessOk ? "Жёсткость достаточна, резонанса нет." : $"Жёсткость или запас по резонансу недостаточны — см. раздел {n}7.", red: !r.StiffnessOk);
        foreach (var warn in r.Warnings) w.Paragraph("Замечание: " + warn, gray: true);
    }

    internal static SKImage Render(ShaftDocument doc)
    {
        var v = new ShaftView { PrintMode = true };
        foreach (var d in Enum.GetValues<ShaftDiagram>()) if (d != ShaftDiagram.Deflection) v.Diagrams.Add(d);
        v.Document = doc;
        try
        {
            var size = new Size(1000, 900);
            v.Measure(size);
            v.Arrange(new Rect(size));
            using var bitmap = new RenderTargetBitmap(new PixelSize(2000, 1800), new Vector(192, 192));
            bitmap.Render(v);
            using var ms = new MemoryStream();
            bitmap.Save(ms);
            return SKImage.FromEncodedData(ms.ToArray());
        }
        finally { v.Document = null; }
    }
}
