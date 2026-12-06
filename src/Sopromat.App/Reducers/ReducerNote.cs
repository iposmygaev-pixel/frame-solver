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

    private static string F(double v, string fmt = "0.##") => Fmt.Num(v, fmt, Culture);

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
        if (r.Motor.Length > 0 && Drive.Motors.FirstOrDefault(m => m.Designation == r.Motor) is { } motor)
        {
            try
            {
                var dr = Drive.Select(r.OutputPower, r.OutputSpeed, r.Stages.Select(s => s.Kind).ToList());
                Paragraph($"Мощность на выходном валу Pвых = {r.OutputPower / 1e3:0.##} кВт при nвых = {r.OutputSpeed:0.#} об/мин. КПД привода " +
                          $"η = Πηступ·ηм² = {dr.Efficiency:0.###} (ступени — с парой подшипников, муфты ηм = {Drive.CouplingEfficiency}). " +
                          $"Требуемая мощность двигателя Pтр = Pвых/η = {dr.RequiredPower / 1e3:0.##} кВт.");
                Table(new[] { "nс, об/мин", "Двигатель", "P, кВт", "n, об/мин", "u общее", "u ступеней", "" }, new float[] { 50, 70, 40, 50, 50, 110, 80 },
                    dr.Options.Select(o => new[]
                    {
                        o.Motor.SyncSpeed.ToString(), o.Motor.Designation, F(o.Motor.Power / 1e3, "0.##"), F(o.Motor.Speed, "0"), F(o.U, "0.##"),
                        string.Join(" × ", o.StageRatios.Select(x => F(x, "0.##"))),
                        o.Motor.Designation == motor.Designation ? "принят" : o.Recommended ? "" : o.Feasible ? "вне рекоменд." : "невозможно",
                    }));
                Paragraph($"Принят двигатель {motor.Designation} (ГОСТ 31606): P = {motor.Power / 1e3:0.##} кВт, n = {motor.Speed:0} об/мин, " +
                          $"Tном = {motor.Torque:0.#} Н·м, диаметр конца вала {motor.ShaftD:0} мм, момент инерции ротора {motor.J:0.####} кг·м² (ориентировочно). " +
                          "Передаточные числа ступеней распределены по рекомендациям П. Ф. Дунаева (двухступенчатый цилиндрический — uт = 0.88·√u).");
            }
            catch (ArgumentException) { }
        }
        Paragraph($"Моменты и частоты вращения валов: Tk+1 = Tk·uk·η, nk+1 = nk/uk, η = {r.StageEfficiency:0.###} на ступень (зацепление и пара подшипников). " +
                  $"Общий КПД η = {res.Efficiency:0.###}.");
        Table(new[] { "Вал", "T, Н·м", "n, об/мин", "P, кВт", "ω, рад/с" }, new float[] { 120, 70, 70, 70, 70 },
            res.Kinematics.Select(k => new[] { $"{k.Index + 1} — {r.Shafts[k.Index].Name}", F(k.T, "0.#"), F(k.N, "0.#"), F(k.Power / 1e3, "0.###"), F(k.N * Math.PI / 30, "0.##") }));
        var couplings = new List<string>();
        void Coupling(string where, string name, double t)
        {
            if (Couplings.Sizes.FirstOrDefault(c => c.Designation == name) is not { } c) return;
            couplings.Add($"{where} — {(c.Kind == CouplingKind.Elastic ? "упругая втулочно-пальцевая (ГОСТ 21424)" : "зубчатая (ГОСТ 5006)")} {c.Designation}: " +
                          $"Tном = {c.Torque:0.#} Н·м ≥ Kр·T = {Couplings.ServiceFactor}·{t:0.#} = {Couplings.ServiceFactor * t:0.#} Н·м, отверстия ⌀{c.DMin:0}…{c.DMax:0} мм, " +
                          $"n ≤ {c.MaxSpeed:0} об/мин, крутильная жёсткость ≈ {c.Stiffness:0} Н·м/рад");
        }
        if (r.InputCoupling) Coupling("Входная муфта", r.InputCouplingName, res.Kinematics[0].T);
        if (r.OutputCoupling) Coupling("Выходная муфта", r.OutputCouplingName, res.Kinematics[^1].T);
        if (couplings.Count > 0) Paragraph(string.Join(". ", couplings) + ".");

        Heading("2 Расчёт передач");
        Paragraph("Цилиндрические эвольвентные передачи внешнего зацепления рассчитаны по ГОСТ 21354-87 (упрощённо), конические — по ГОСТ 19624-74, червячные — по ГОСТ 19672-74 и 2144-93: проектировочный расчёт " +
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
        // Ресурс — скорректированный Lnah = a1·a23·Lh (по нему и итог), s0 — статический запас; итог учитывает и угол поворота.
        Table(new[] { "Вал", "Опора", "Подшипник", "Fr, Н", "Fa, Н", "P, Н", "C, кН", "Lnah, ч", "[Lh], ч", "s0", "Итог" },
            new float[] { 26, 32, 56, 42, 38, 42, 36, 50, 42, 30, 50 },
            res.Shafts.SelectMany((sr, i) => sr is null ? Enumerable.Empty<string[]>() : sr.Bearings.Select(b => new[]
            {
                (i + 1).ToString(), b.Name.Split(' ')[0], r.Shafts[i].Bearings[b.Index].Designation, F(b.Fr, "0"), F(b.Fa, "0"), F(b.P, "0"),
                b.C > 0 ? F(b.C / 1e3, "0.#") : "—", double.IsNaN(b.LhAdjusted) ? "—" : double.IsInfinity(b.LhAdjusted) ? "∞" : F(b.LhAdjusted, "0"), F(b.RequiredLh, "0"),
                double.IsInfinity(b.S0) ? "—" : F(b.S0, "0.0"), b.LifeOk && b.SlopeOk ? "OK" : "не проходит",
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

        TorsionSection(res);
        LubricationSection(res);

        Heading("Заключение");
        Paragraph($"Передаточное число редуктора u = {res.TotalRatio:0.###}, КПД η = {res.Efficiency:0.###}; на выходном валу T = {res.Kinematics[^1].T:0.#} Н·м " +
                  $"при n = {res.Kinematics[^1].N:0.#} об/мин.");
        for (int k = 0; k < res.Gears.Count; k++)
        {
            var g = res.Gears[k];
            Paragraph($"Ступень {k + 1} ({g.KindName}): " + (g.Kind == StageKind.Bevel ? $"de2 = {g.Da2:0.#} мм, me = {g.Module:0.###} мм" : $"aw = {g.Aw:0.##} мм, m = {g.Module} мм") +
                      $", z1/z2 = {g.Z1}/{g.Z2}" + (g.Beta > 0 ? $", β = {g.Beta:0.###}°" : "") +
                      $" — {(g.Ok ? "контактная и изгибная прочность обеспечены" : "прочность НЕ обеспечена")}.", red: !g.Ok);
        }
        for (int i = 0; i < res.Shafts.Count; i++)
        {
            var sr = res.Shafts[i];
            Paragraph($"Вал {i + 1}: " + (sr is null ? "не рассчитан — " + res.ShaftErrors[i]
                : sr.AllOk ? $"все проверки пройдены, наименьший запас выносливости S = {sr.Critical?.S:0.00}."
                : "есть непройденные проверки — см. раздел 3." + (i + 1) + "."), red: sr is not { AllOk: true });
        }
        Paragraph(res.TorsionOk ? "Собственные частоты крутильных колебаний отстроены от возбуждающих." : "Есть опасность крутильного резонанса — см. раздел 6.", red: !res.TorsionOk);
        Paragraph(res.AllOk ? "Редуктор удовлетворяет условиям прочности, выносливости, долговечности подшипников, жёсткости и отсутствия резонанса."
            : "Редуктор требует доработки по указанным пунктам.", red: !res.AllOk);

        Heading("Список использованных источников");
        foreach (var src in new[]
        {
            "1. ГОСТ 2.105-2019. ЕСКД. Общие требования к текстовым документам.",
            "2. ГОСТ 21354-87. Передачи зубчатые цилиндрические эвольвентные внешнего зацепления. Расчёт на прочность.",
            "3. ГОСТ 16532-70. Передачи зубчатые цилиндрические эвольвентные внешнего зацепления. Расчёт геометрии.",
            "4. ГОСТ 19624-74. Передачи зубчатые конические с прямыми зубьями. Расчёт геометрии.",
            "5. ГОСТ 19672-74, ГОСТ 2144-93. Передачи червячные цилиндрические.",
            "6. ГОСТ 25.504-82. Расчёты и испытания на прочность. Методы расчёта характеристик сопротивления усталости.",
            "7. ГОСТ 23360-78. Соединения шпоночные с призматическими шпонками.",
            "8. ГОСТ 18855-2013 (ISO 281). Подшипники качения. Динамическая грузоподъёмность и номинальный ресурс.",
            "9. ГОСТ 3325-85. Подшипники качения. Поля допусков и технические требования к посадочным поверхностям.",
            "10. ГОСТ 16162-93. Редукторы общемашиностроительного применения. Общие технические условия.",
            "11. Дунаев П. Ф., Леликов О. П. Конструирование узлов и деталей машин. — М.: Академия.",
            "12. Чернавский С. А. и др. Курсовое проектирование деталей машин. — М.: Машиностроение.",
            "13. Иванов М. Н., Финогенов В. А. Детали машин. — М.: Высшая школа.",
            "14. Вейц В. Л. Динамика машинных агрегатов. — Л.: Машиностроение.",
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
        var sr = res.Gears[k];
        var kin = res.Kinematics[k];
        string Mat(GearMaterial m) => m.Treatment switch
        {
            GearTreatment.Improvement => $"улучшение, {m.Hardness:0} HB",
            GearTreatment.Hardening => $"объёмная закалка, {m.Hardness:0} HRC",
            GearTreatment.SurfaceHardening => $"закалка ТВЧ, {m.Hardness:0} HRC",
            _ => $"цементация, {m.Hardness:0} HRC",
        };
        Heading($"2.{k + 1} Ступень {k + 1} — {sr.KindName} передача", 2);
        switch (sr.Kind)
        {
            case StageKind.Bevel when sr.Bevel is { } b:
                Paragraph($"Нагрузка: T1 = {kin.T:0.##} Н·м, n1 = {kin.N:0.#} об/мин, u = {st.U:0.###}. Шестерня — {Mat(st.Pinion)}; колесо — {Mat(st.Wheel)}. " +
                          "Расчёт по эквивалентной цилиндрической передаче в среднем сечении (zv = z/cos δ, uv = u²) с ϑH = ϑF = 0.85 (ГОСТ 19624-74).");
                Table(new[] { "Параметр", "Шестерня", "Колесо" }, new float[] { 200, 120, 120 }, new[]
                {
                    new[] { "Внешний окружной модуль me, мм", F(b.Me, "0.###"), "" },
                    new[] { "Число зубьев z", b.Z1.ToString(), b.Z2.ToString() },
                    new[] { "Угол делительного конуса δ, °", F(b.Delta1, "0.###"), F(b.Delta2, "0.###") },
                    new[] { "Внешний делительный диаметр de, мм", F(b.De1, "0.#"), F(b.De2, "0.#") },
                    new[] { "Внешнее конусное расстояние Re, мм", F(b.Re, "0.#"), "" },
                    new[] { "Ширина венца b, мм; средний модуль mm, мм", $"{b.B:0}; {b.Mm:0.###}", "" },
                    new[] { "Окружная скорость v, м/с", F(b.V), "" },
                    new[] { "Силы Ft / Fr / Fa, Н", $"{b.Ft:0} / {b.Fr1:0} / {b.Fa1:0}", $"{b.Ft:0} / {b.Fa1:0} / {b.Fr1:0}" },
                    new[] { "σH / [σH], МПа (KH)", $"{b.SigmaH:0} / {b.AllowH:0} ({b.KH:0.00})", "" },
                    new[] { "σF / [σF], МПа", $"{b.SigmaF1:0} / {b.AllowF1:0}", $"{b.SigmaF2:0} / {b.AllowF2:0}" },
                });
                break;
            case StageKind.Worm when sr.Worm is { } w:
                Paragraph($"Нагрузка: T1 = {kin.T:0.##} Н·м на червяке, n1 = {kin.N:0.#} об/мин, u = {st.U:0.###}. Червяк — сталь, закалка HRC ≥ 45, шлифование; " +
                          $"венец колеса — {(st.WormMaterial switch { WormWheelMaterial.TinBronze => "оловянная бронза БрО10Ф1", WormWheelMaterial.AluminiumBronze => "безоловянная бронза БрА9Ж3Л", _ => "чугун СЧ15" })}. " +
                          "σH = (170/(z2/q))·√(T2·K·(z2/q + 1)³/aw³), σF = 0.7·YF·Ft2·K/(b2·m); КПД η = 0.95·tg γ / tg(γ + ρ′).");
                Table(new[] { "Параметр", "Червяк", "Колесо" }, new float[] { 200, 120, 120 }, new[]
                {
                    new[] { "Межосевое расстояние aw, мм; смещение x", $"{w.Aw:0.#}; {w.X:0.###}", "" },
                    new[] { "Модуль m, мм; коэффициент q", $"{w.Module}; {w.Q}", "" },
                    new[] { "Число заходов / зубьев", w.Z1.ToString(), w.Z2.ToString() },
                    new[] { "Делительный диаметр d, мм", F(w.D1, "0.#"), F(w.D2, "0.#") },
                    new[] { "Диаметр вершин da, мм", F(w.Da1, "0.#"), F(w.Da2, "0.#") },
                    new[] { "Ширина венца колеса b2, мм", "", F(w.B2, "0") },
                    new[] { "Угол подъёма γ, °; скорость скольжения vs, м/с", $"{w.Gamma:0.##}; {w.Vs:0.00}", "" },
                    new[] { "КПД; тепловые потери, Вт", $"{w.Efficiency:0.###}; {w.HeatLoss:0}", "" },
                    new[] { "Силы Ft / Fr / Fa, Н", $"{w.Ft1:0} / {w.Fr:0} / {w.Ft2:0}", $"{w.Ft2:0} / {w.Fr:0} / {w.Ft1:0}" },
                    new[] { "σH / [σH], МПа", $"{w.SigmaH:0} / {w.AllowH:0}", "" },
                    new[] { "σF / [σF], МПа", "", $"{w.SigmaF:0} / {w.AllowF:0}" },
                });
                break;
            case StageKind.Cylindrical when sr.Cylindrical is { } g:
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
                break;
        }
        Paragraph(sr.Ok ? "Контактная и изгибная прочность передачи обеспечены." : "Прочность передачи НЕ обеспечена.", red: !sr.Ok);
        foreach (var n in sr.Notes) Paragraph(n, gray: true);
    }

    private void LubricationSection(ReducerResult res)
    {
        Heading("7 Смазка и тепловой режим");
        if (res.Lubrication is not { } l) return;
        Paragraph("Смазка зацеплений — окунанием в масляную ванну. Требуемая кинематическая вязкость при 40 °C — по контактному напряжению " +
                  "и окружной скорости (червячные — по скорости скольжения) (П. Ф. Дунаев, О. П. Леликов); масло — одно на редуктор, по " +
                  "наибольшему требованию.");
        Table(new[] { "Ступень", "Вид", "v, м/с", "σH, МПа", "ν40, мм²/с" }, new float[] { 60, 130, 80, 80, 90 },
            l.Stages.Select(s => new[] { s.Stage.ToString(), Drive.KindName(s.Kind) + (s.Kind == StageKind.Worm ? " (vs)" : ""), F(s.Speed, "0.##"), F(s.SigmaH, "0"), F(s.Viscosity, "0") }));
        Paragraph($"Масло {l.Oil} (ГОСТ 17479.4, ν40 ≈ {l.OilGradeViscosity:0} мм²/с). Объём ванны {l.Volume.min:0.#}…{l.Volume.max:0.#} л " +
                  $"(0.4…0.8 л на 1 кВт передаваемой мощности на ступень). Колесо тихоходной ступени погружено на {l.Immersion.min:0}…{l.Immersion.max:0} мм.");
        if (l.Thermal is { } t)
            Paragraph($"Тепловой расчёт червячного редуктора: потери P1·(1 − η) = {t.Loss:0} Вт, площадь теплоотдачи корпуса A ≈ 20·aw^1.7 = {t.Area:0.###} м²; " +
                      $"t = t0 + P1·(1 − η)/(Kt·A·(1 + ψ)) = {Lubrication.Ambient:0} + {t.Loss:0}/({Lubrication.Kt}·{t.Area:0.###}·{1 + Lubrication.Psi}) = {t.Temperature:0} °C " +
                      (t.Ok ? $"≤ [t] = {t.Allowable:0} °C." : $"> [t] = {t.Allowable:0} °C; с вентилятором на валу червяка — {t.TemperatureWithFan:0} °C."), red: !t.Ok);
        foreach (var n in l.Notes) Paragraph(n, red: !l.Ok);
    }

    private void TorsionSection(ReducerResult res)
    {
        Heading("6 Крутильные колебания привода");
        if (res.Torsion is not { } t) { Paragraph("Расчёт не выполнен: " + res.TorsionError, red: true); return; }
        Paragraph("Цепная модель «двигатель — муфта — валы и зацепления — муфта — машина» приведена к входному валу: J/i², k/i², i — передаточное " +
                  "число от входного вала. Жёсткость участка вала k = G·Ip/l; зацепления считаются жёсткими. Собственные частоты — из K·φ = ω²·J; " +
                  $"возбуждение — частоты вращения валов и зубцовые частоты z1·n/60; требуемая отстройка не менее {100 * t.RequiredMargin:0} %.");
        Table(new[] { "Масса", "J, кг·м²" }, new float[] { 300, 140 }, t.Masses.Select(m => new[] { m.Name, m.J.ToString("0.######", Culture) }));
        Table(new[] { "Упругое звено", "k, Н·м/рад" }, new float[] { 300, 140 }, t.Springs.Select(k => new[] { k.Name, k.K.ToString("0.###e0", Culture) }));
        Table(new[] { "№", "f, Гц", "Ближайшее возбуждение", "f возб., Гц", "Отстройка" }, new float[] { 30, 60, 230, 70, 60 },
            t.Modes.Select(m => new[]
            {
                m.Number.ToString(), F(m.Frequency, "0.#"), m.Nearest?.Name ?? "—", m.Nearest is { } e ? F(e.Frequency, "0.##") : "—",
                m.Nearest is { } e2 ? $"{100 * e2.Margin:0} %" : "—",
            }), row => row[^1].EndsWith('%') && double.TryParse(row[^1].TrimEnd('%', ' '), out double p) && p < 100 * t.RequiredMargin);
        Paragraph(t.Ok ? "Резонансов нет." : "Есть совпадения собственных и возбуждающих частот:", red: !t.Ok);
        foreach (var x in t.Resonances) Paragraph(x, red: true);
        if (t.Warnings.Count > 0)
            Paragraph("Совпадения с частотами вращения валов (слабое возбуждение — биение, погрешности изготовления; на вывод не влияют, " +
                      "но при повышенной вибрации отстройте жёсткостью муфты): " + string.Join(" ", t.Warnings), gray: true);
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
