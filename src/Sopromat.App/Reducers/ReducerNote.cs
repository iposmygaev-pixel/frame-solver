using Avalonia;
using Avalonia.Media.Imaging;
using SkiaSharp;
using Sopromat.App.Report;
using Sopromat.App.Shafts;
using Sopromat.Core.Machine;
using Sopromat.Core.Reducers;
using Sopromat.Core.Shafts;
using static Sopromat.App.Editor.Units;

namespace Sopromat.App.Reducers;

/// <summary>
/// Пояснительная записка к расчёту редуктора (структура по ГОСТ 2.105 и 2.106): титульный лист, содержание,
/// введение со схемой, кинематический расчёт, расчёт передач, расчёт валов (полностью — как в модуле «Вал»),
/// подшипники, соединения, заключение, список литературы. С рамкой и основной надписью — формы 2 на листе
/// содержания и 2а на последующих.
/// </summary>
public sealed class ReducerNote : PdfWriter
{
    private const double mm = 1e-3;
    private readonly ReducerDocument _doc;
    private readonly PdfStamp? _stamp;

    private ReducerNote(Stream stream, ReducerDocument doc, PdfStamp? stamp, int total)
        : base(stream, doc.Reducer.Name, stamp, total)
    {
        _doc = doc;
        _stamp = stamp;
        FirstFramedPage = 2;
    }

    /// <summary>Записать записку; всегда в два прохода — содержание с номерами листов.</summary>
    public static void Write(Stream stream, ReducerDocument doc, PdfStamp? stamp = null) =>
        WriteTwoPass(stream, stamp, (s, total) => new ReducerNote(s, doc, stamp, total), n => n.Build(), always: true);

    private static string F(double v, string fmt = "0.##") => double.IsFinite(v) ? v.ToString(fmt, Culture) : "∞";

    private void Build()
    {
        var r = _doc.Reducer;
        var res = _doc.Result ?? throw new InvalidOperationException("Расчёт не выполнен.");
        TitlePage();
        NewPage();
        Contents();

        NewPage();
        Heading("Введение");
        Paragraph($"В записке приведён расчёт {r.Name.ToLowerInvariant()}: кинематический и энергетический расчёт, проектировочный и проверочный " +
                  "расчёт зубчатых передач на контактную и изгибную прочность, расчёт валов на статическую прочность и выносливость с учётом " +
                  "концентрации напряжений, подбор и проверка подшипников качения по динамической грузоподъёмности, проверка шпоночных и иных " +
                  "соединений, проверка жёсткости валов и критической частоты вращения.");
        Paragraph($"Исходные данные: момент на входном валу T1 = {r.T1:0.##} Н·м, частота вращения n1 = {r.N1:0.#} об/мин, " +
                  $"требуемый ресурс Lh = {r.Life:0} ч, коэффициент внешней динамической нагрузки KA = {r.KA:0.##}, " +
                  $"число ступеней {r.Stages.Count}, общее передаточное число {res.TotalRatio:0.###}. " +
                  (r.InputCoupling ? "Входной вал соединяется с двигателем муфтой" : "Входной вал — без муфты") +
                  (r.OutputCoupling ? ", выходной — муфтой с приводимой машиной." : "."));
        Paragraph("Расчёт выполнен в программе Sopromat; величины — в мм, Н, Н·м, МПа, об/мин, если не указано иное.", gray: true);
        Image(RenderScheme(), "Рисунок 1 — Развёрнутая схема редуктора (в масштабе): валы, ступени, колёса, подшипники.");

        Heading("1 Кинематический и энергетический расчёт");
        Paragraph($"Моменты и частоты вращения валов: Tk+1 = Tk·uk·η, nk+1 = nk/uk, η = {r.StageEfficiency:0.###} на ступень (зацепление и пара подшипников). " +
                  $"Общий КПД η = {res.Efficiency:0.###}.");
        Table(new[] { "Вал", "T, Н·м", "n, об/мин", "P, кВт", "ω, рад/с" }, new float[] { 120, 70, 70, 70, 70 },
            res.Kinematics.Select(k => new[] { $"{k.Index + 1} — {r.Shafts[k.Index].Name}", F(k.T, "0.#"), F(k.N, "0.#"), F(k.Power / 1e3, "0.###"), F(k.N * Math.PI / 30, "0.##") }));

        Heading("2 Расчёт зубчатых передач");
        Paragraph("Цилиндрические эвольвентные передачи внешнего зацепления рассчитаны по ГОСТ 21354-87 (упрощённо): проектировочный расчёт " +
                  "межосевого расстояния по контактной выносливости, aw ≥ Ka·(u + 1)·∛(T2·KH/(ψba·u²·[σH]²)), с округлением до стандартных " +
                  "значений (ГОСТ 2185, ГОСТ 9563), и проверочный расчёт: σH = ZE·ZH·Zε·√(Ft·KH·(u + 1)/(b·d1·u)) ≤ [σH], " +
                  "σF = YFS·Yβ·Yε·Ft·KF/(b·m) ≤ [σF]. Смещение исходного контура — по ГОСТ 16532-70.");
        for (int k = 0; k < res.Gears.Count; k++) GearSection(k, res);

        Heading("3 Расчёт валов");
        Paragraph("Нагрузки на валы от зацеплений (окружная, радиальная и осевая силы, момент от осевой силы), крутящие моменты и консольные " +
                  "силы муфт (ГОСТ 16162: 50·√T для быстроходного, 125·√T для тихоходного вала) приложены в серединах ступиц. " +
                  "Окружные силы — в горизонтальной плоскости, радиальные — в вертикальной. Расчёт на выносливость — по ГОСТ 25.504-82.");
        for (int i = 0; i < res.LoadedShafts.Count; i++)
        {
            Heading($"3.{i + 1} Вал {i + 1} — {r.Shafts[i].Name}", 1, keepWithNext: 220);   // не отрывать от исходных данных вала
            if (res.Shafts[i] is null) { Paragraph("Расчёт вала не выполнен: " + res.ShaftErrors[i], red: true); continue; }
            ShaftReport.WriteSections(this, new ShaftDocument(res.LoadedShafts[i]), $"3.{i + 1}.", 2);
        }

        Heading("4 Подшипники качения (сводка)");
        Table(new[] { "Вал", "Опора", "Подшипник", "Fr, Н", "Fa, Н", "P, Н", "C, кН", "Lh, ч", "[Lh], ч", "Итог" },
            new float[] { 30, 34, 60, 46, 40, 46, 40, 56, 46, 50 },
            res.Shafts.SelectMany((sr, i) => sr is null ? Enumerable.Empty<string[]>() : sr.Bearings.Select(b => new[]
            {
                (i + 1).ToString(), b.Name.Split(' ')[0], r.Shafts[i].Bearings[b.Index].Designation, F(b.Fr, "0"), F(b.Fa, "0"), F(b.P, "0"),
                b.C > 0 ? F(b.C / 1e3, "0.#") : "—", double.IsNaN(b.Lh) ? "—" : F(b.Lh, "0"), F(b.RequiredLh, "0"), b.LifeOk && b.SlopeOk ? "OK" : "не проходит",
            })), row => row[^1] != "OK");

        Heading("5 Соединения вал — ступица (сводка)");
        var joints = res.Shafts.SelectMany((sr, i) => sr is null ? Enumerable.Empty<string[]>() : sr.Joints.Select(j => new[]
        {
            (i + 1).ToString(), j.Name, F(j.Torque, "0"),
            j.Kind == JointKind.PressFit ? $"p = {F(j.Pressure / 1e6, "0.0")} МПа, {j.Fit?.Name ?? "посадки нет"}" : $"σсм = {F(j.Crush / 1e6, "0")} ≤ {F(j.AllowableCrush / 1e6, "0")} МПа",
            j.Ok ? "OK" : "не проходит",
        })).ToList();
        if (joints.Count == 0) Paragraph("Соединений на валах нет.", gray: true);
        else Table(new[] { "Вал", "Соединение", "T, Н·м", "Проверка", "Итог" }, new float[] { 30, 200, 50, 170, 60 }, joints, row => row[^1] != "OK");

        Heading("Заключение");
        Paragraph($"Передаточное число редуктора u = {res.TotalRatio:0.###}, КПД η = {res.Efficiency:0.###}; на выходном валу T = {res.Kinematics[^1].T:0.#} Н·м " +
                  $"при n = {res.Kinematics[^1].N:0.#} об/мин.");
        for (int k = 0; k < res.Gears.Count; k++)
        {
            var g = res.Gears[k];
            Paragraph($"Ступень {k + 1}: aw = {g.Aw:0.##} мм, m = {g.Module} мм, z1/z2 = {g.Z1}/{g.Z2}" + (g.Beta > 0 ? $", β = {g.Beta:0.###}°" : "") +
                      $" — {(g.Ok ? "контактная и изгибная прочность обеспечены" : "прочность НЕ обеспечена")}.", red: !g.Ok);
        }
        for (int i = 0; i < res.Shafts.Count; i++)
        {
            var sr = res.Shafts[i];
            Paragraph($"Вал {i + 1}: " + (sr is null ? "не рассчитан — " + res.ShaftErrors[i]
                : sr.AllOk ? $"все проверки пройдены, наименьший запас выносливости S = {sr.Critical?.S:0.00}."
                : "есть непройденные проверки — см. раздел 3." + (i + 1) + "."), red: sr is not { AllOk: true });
        }
        Paragraph(res.AllOk ? "Редуктор удовлетворяет условиям прочности, выносливости, долговечности подшипников и жёсткости."
            : "Редуктор требует доработки по указанным пунктам.", red: !res.AllOk);

        Heading("Список использованных источников");
        foreach (var src in new[]
        {
            "1. ГОСТ 2.105-2019. ЕСКД. Общие требования к текстовым документам.",
            "2. ГОСТ 21354-87. Передачи зубчатые цилиндрические эвольвентные внешнего зацепления. Расчёт на прочность.",
            "3. ГОСТ 16532-70. Передачи зубчатые цилиндрические эвольвентные внешнего зацепления. Расчёт геометрии.",
            "4. ГОСТ 25.504-82. Расчёты и испытания на прочность. Методы расчёта характеристик сопротивления усталости.",
            "5. ГОСТ 23360-78. Соединения шпоночные с призматическими шпонками.",
            "6. ГОСТ 18855-2013 (ISO 281). Подшипники качения. Динамическая грузоподъёмность и номинальный ресурс.",
            "7. ГОСТ 16162-93. Редукторы общемашиностроительного применения. Общие технические условия.",
            "8. Дунаев П. Ф., Леликов О. П. Конструирование узлов и деталей машин. — М.: Академия.",
            "9. Чернавский С. А. и др. Курсовое проектирование деталей машин. — М.: Машиностроение.",
            "10. Иванов М. Н., Финогенов В. А. Детали машин. — М.: Высшая школа.",
        }) Paragraph(src);
    }

    private void TitlePage()
    {
        var r = _doc.Reducer;
        NewTitlePage();
        var st = _stamp;
        float center = PageW / 2;
        void Centered(string text, float y, float size, bool bold = false)
        {
            using var p = Paint(size, bold);
            _canvas!.DrawText(Pdf(text), center - p.MeasureText(Pdf(text)) / 2, y, p);
        }
        if (st?.Organization is { Length: > 0 } org) Centered(org, 80, 12);
        Centered(r.Name.ToUpperInvariant(), 330, 16, bold: true);
        Centered("Пояснительная записка", 360, 14);
        Centered((st?.Designation is { Length: > 0 } des ? des : "") + " ПЗ", 385, 12);
        if (st is not null)
        {
            float y = 520;
            foreach (var (role, name) in new[] { ("Разработал", st.Developer), ("Проверил", st.Checker), ("Н. контроль", st.NormControl), ("Утвердил", st.Approver) })
            {
                if (name.Length == 0) continue;
                using var p = Paint(11);
                _canvas!.DrawText(Pdf($"{role}: ______________  {name}"), center - 40, y, p);
                y += 26;
            }
        }
        Centered(DateTime.Now.Year.ToString(), 790, 12);
    }

    private void Contents()
    {
        Text("Содержание", 14, bold: true);
        _y += 6;
        var items = FirstPass ?? new List<(string text, int level, int page)>();
        using var p = Paint(10);
        using var dots = Paint(10, gray: true);
        // Разделы и подразделы: «1 …», «2.1 …», «3.2 …» (пункты 3.2.1 и глубже — нет).
        static int Depth(string t)
        {
            var m = System.Text.RegularExpressions.Regex.Match(t, @"^(\d+(?:\.\d+)*)\.?\s");
            return m.Success ? m.Groups[1].Value.Split('.').Length : 1;
        }
        foreach (var (text, level, page) in items.Where(h => Depth(h.text) <= 2 && (h.level == 1 || Depth(h.text) == 2)))
        {
            Ensure(16);
            _y += 14;
            float indent = (Depth(text) - 1) * 14;
            string t = Pdf(text), num = page.ToString();
            _canvas!.DrawText(t, Left + indent, _y, p);
            float right = Left + ContentW;
            _canvas.DrawText(num, right - p.MeasureText(num), _y, p);
            float x = Left + indent + p.MeasureText(t) + 4, end = right - p.MeasureText(num) - 4;
            while (x < end) { _canvas.DrawText(".", x, _y, dots); x += 4; }
        }
    }

    private void GearSection(int k, ReducerResult res)
    {
        var st = _doc.Reducer.Stages[k];
        var g = res.Gears[k];
        var kin = res.Kinematics[k];
        string Mat(GearMaterial m) => m.Treatment switch
        {
            GearTreatment.Improvement => $"улучшение, {m.Hardness:0} HB",
            GearTreatment.Hardening => $"объёмная закалка, {m.Hardness:0} HRC",
            GearTreatment.SurfaceHardening => $"закалка ТВЧ, {m.Hardness:0} HRC",
            _ => $"цементация, {m.Hardness:0} HRC",
        };
        Heading($"2.{k + 1} Ступень {k + 1}", 2);
        Paragraph($"Нагрузка: T1 = {kin.T:0.##} Н·м, n1 = {kin.N:0.#} об/мин, u = {st.U:0.###}. Шестерня — {Mat(st.Pinion)}; колесо — {Mat(st.Wheel)}. " +
                  $"Допускаемые напряжения: [σH] = {g.AllowH:0} МПа, [σF1] = {g.AllowF1:0} МПа, [σF2] = {g.AllowF2:0} МПа.");
        Table(new[] { "Параметр", "Шестерня", "Колесо" }, new float[] { 200, 120, 120 }, new[]
        {
            new[] { "Межосевое расстояние aw, мм", F(g.Aw), "" },
            new[] { "Модуль m, мм; угол β, °", $"{g.Module}; {g.Beta:0.###}", "" },
            new[] { "Число зубьев z", g.Z1.ToString(), g.Z2.ToString() },
            new[] { "Коэффициент смещения x", F(g.X1, "0.###"), F(g.X2, "0.###") },
            new[] { "Делительный диаметр d, мм", F(g.D1), F(g.D2) },
            new[] { "Диаметр вершин da, мм", F(g.Da1), F(g.Da2) },
            new[] { "Диаметр впадин df, мм", F(g.Df1), F(g.Df2) },
            new[] { "Ширина b, мм", F(g.B1, "0"), F(g.B2, "0") },
            new[] { "Коэффициенты перекрытия εα / εβ", $"{g.EpsAlpha:0.00} / {g.EpsBeta:0.00}", "" },
            new[] { "Окружная скорость v, м/с; степень точности", $"{g.V:0.00}; {g.Accuracy}", "" },
            new[] { "Силы Ft / Fr / Fa, Н", $"{g.Ft:0} / {g.Fr:0} / {g.Fa:0}", "" },
            new[] { "KHv / KHβ / KHα", $"{g.KHv:0.00} / {g.KHbeta:0.00} / {g.KHalpha:0.00}", "" },
            new[] { "σH / [σH], МПа", $"{g.SigmaH:0} / {g.AllowH:0}", "" },
            new[] { "σF / [σF], МПа", $"{g.SigmaF1:0} / {g.AllowF1:0}", $"{g.SigmaF2:0} / {g.AllowF2:0}" },
        });
        Paragraph(g.Ok ? "Контактная и изгибная прочность передачи обеспечены." : "Прочность передачи НЕ обеспечена.", red: !g.Ok);
        foreach (var n in g.Notes) Paragraph(n, gray: true);
    }

    private SKImage RenderScheme()
    {
        var v = new ReducerScheme { PrintMode = true, Document = _doc };
        var size = new Size(1000, 620);
        v.Measure(size);
        v.Arrange(new Rect(size));
        using var bitmap = new RenderTargetBitmap(new PixelSize(2000, 1240), new Vector(192, 192));
        bitmap.Render(v);
        using var ms = new MemoryStream();
        bitmap.Save(ms);
        return SKImage.FromEncodedData(ms.ToArray());
    }
}
