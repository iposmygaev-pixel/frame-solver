using Avalonia;
using Avalonia.Media.Imaging;
using SkiaSharp;
using Sopromat.App.Editor;
using Sopromat.Core.Design;
using Sopromat.Core.Model;
using Sopromat.Core.Results;
using static Sopromat.App.Editor.Units;

namespace Sopromat.App.Report;

/// <summary>
/// Отчёт о расчёте в PDF (A4): исходные данные, схемы с эпюрами, реакции и усилия по загружениям,
/// огибающая, проверки прочности и устойчивости. Схемы рисуются тем же холстом, что и в программе,
/// в светлой «печатной» палитре. PDF формируется средствами SkiaSharp (входит в Avalonia).
/// </summary>
public sealed class PdfReport : IDisposable
{
    private const float PageW = 595, PageH = 842, Margin = 40, ContentW = PageW - 2 * Margin, Bottom = PageH - Margin - 18;
    /// <summary>Высота схемы на странице (соотношение сторон кадра 1000×520).</summary>
    private const float ImageHeight = ContentW * 520 / 1000;

    private readonly EditorDocument _doc;
    private readonly string _title;
    private readonly SKDocument _pdf;
    private readonly SKTypeface _regular, _bold;
    private SKCanvas? _canvas;
    private float _y;
    private int _page;

    private PdfReport(Stream stream, EditorDocument doc, string title)
    {
        _doc = doc;
        _title = title;
        _pdf = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
        {
            Title = $"Расчёт: {title}", Creator = "Sopromat", Producer = "Sopromat", Creation = DateTime.Now,
        });
        // Шрифт с кириллицей: системный, подобранный по символу.
        _regular = SKFontManager.Default.MatchCharacter("Arial", SKFontStyle.Normal, null, 'Ж')
                   ?? SKFontManager.Default.MatchCharacter('Ж') ?? SKTypeface.Default;
        _bold = SKFontManager.Default.MatchCharacter("Arial", SKFontStyle.Bold, null, 'Ж') ?? _regular;
    }

    /// <summary>Сформировать отчёт. Расчёт (включая устойчивость) должен быть завершён.</summary>
    public static void Write(Stream stream, EditorDocument doc, string title)
    {
        using var r = new PdfReport(stream, doc, title);
        r.Build();
        r.Finish();
    }

    public void Dispose()
    {
        _pdf.Dispose();
    }

    // ================= Содержание =================

    private void Build()
    {
        var m = _doc.Model;
        var result = _doc.Result ?? throw new InvalidOperationException("Нет результатов расчёта.");
        NewPage();

        Text("Расчёт плоской стержневой системы", 17, bold: true);
        _y += 4;
        Text(_title, 12);
        Text($"Дата: {DateTime.Now:dd.MM.yyyy HH:mm}.  Программа Sopromat, метод перемещений (МКЭ).", 9, gray: true);
        _y += 10;

        // ---- Сводка ----
        Heading("1. Сводка");
        Paragraph($"Узлов {m.Nodes.Count}, стержней {m.Bars.Count}, загружений {m.LoadCases.Count}, сочетаний {m.Combinations.Count}.");
        var strengthChecked = _doc.Strength.Where(s => s.Status != StrengthStatus.NoData).ToList();
        if (strengthChecked.Count > 0)
        {
            var worst = strengthChecked.MaxBy(s => s.Utilization)!;
            int bad = strengthChecked.Count(s => s.Status == StrengthStatus.Exceeded);
            Paragraph($"Прочность ([σ] = σт / n, n = {m.Design.SafetyFactor:0.##}): наибольший коэффициент использования " +
                      $"K = {worst.Utilization:F2} (стержень {worst.BarId}, «{worst.CaseName}»). " +
                      (bad == 0 ? "Прочность всех стержней обеспечена." : $"Не проходят: {bad} стерж."), bad > 0);
        }
        else Paragraph("Прочность: не проверена (не заданы W сечений или σт материалов).");
        double required = m.Design.StabilitySafetyFactor;
        var frame = _doc.Stability.Where(s => s.CriticalFactor.HasValue).ToList();
        int badBuckling = _doc.Buckling.Count(b => b.Status == BucklingStatus.Insufficient);
        string frameText = frame.Count == 0 ? "сжатых элементов нет" : $"наименьший λкр = {frame.Min(s => s.CriticalFactor!.Value):F2}";
        Paragraph($"Устойчивость ([nу] = {required:0.##}): рама — {frameText}; сжатые стержни — " +
                  (badBuckling == 0 ? "устойчивость обеспечена." : $"не проходят {badBuckling}."),
                  badBuckling > 0 || frame.Any(s => s.CriticalFactor < required));

        Image(RenderScheme(m.LoadCases.FirstOrDefault()?.Id, ResultView.None, loads: true, reactions: false), "Расчётная схема");

        // ---- Исходные данные ----
        Heading("2. Исходные данные");
        SubHeading("Материалы");
        Table(new[] { "№", "Название", "E, МПа", "σт, МПа", "σв, МПа", "ρ, кг/м³" }, new float[] { 30, 195, 75, 70, 70, 75 },
            m.Materials.Select(x => new[] { $"{x.Id}", x.Name, F(x.E / MPa, 0), F(x.YieldStrength / MPa, 0), F(x.UltimateStrength / MPa, 0), F(x.Density, 0) }));
        SubHeading("Сечения");
        Table(new[] { "№", "Название", "A, см²", "I, см⁴", "W, см³", "Imin, см⁴" }, new float[] { 30, 195, 70, 75, 70, 75 },
            m.Sections.Select(x => new[] { $"{x.Id}", x.Name, F(x.A / cm2, 2), F(x.I / cm4, 1), F(x.W / cm3, 1), F(x.EffectiveIMin / cm4, 1) }));
        SubHeading("Узлы и опоры");
        Table(new[] { "№", "X, м", "Y, м", "Опора", "Угол, °" }, new float[] { 30, 70, 70, 235, 110 },
            m.Nodes.Select(n =>
            {
                var s = _doc.Index.SupportsByNode.GetValueOrDefault(n.Id);
                return new[] { $"{n.Id}", F(n.X, 3), F(n.Y, 3), s is null ? "" : Tables.SupportRow.KindName(s), s is null || s.Angle == 0 ? "" : F(s.Angle, 1) };
            }));
        SubHeading("Стержни");
        Table(new[] { "№", "Узлы", "L, м", "Сечение", "Материал", "Шарниры", "μ" }, new float[] { 30, 55, 50, 145, 125, 70, 40 },
            m.Bars.Select(b => new[]
            {
                $"{b.Id}", $"{b.StartNodeId}–{b.EndNodeId}", F(_doc.Index.Length(b), 3),
                _doc.Index.Sections.GetValueOrDefault(b.SectionId)?.Name ?? "?", _doc.Index.Materials.GetValueOrDefault(b.MaterialId)?.Name ?? "?",
                b.StartHinge && b.EndHinge ? "оба" : b.StartHinge ? "начало" : b.EndHinge ? "конец" : "", F(b.BucklingFactor, 2),
            }));
        foreach (var lc in m.LoadCases)
        {
            SubHeading($"Нагрузки: загружение {lc.Id}. {lc.Name}" + (lc.SelfWeight ? " (+ собственный вес)" : ""));
            if (lc.Loads.Count == 0) { Paragraph("Нагрузок нет."); continue; }
            Table(new[] { "Вид", "Объект", "Значения" }, new float[] { 120, 90, 305 }, lc.Loads.Select(DescribeLoad));
        }
        if (m.Combinations.Count > 0)
        {
            SubHeading("Сочетания");
            Table(new[] { "№", "Название", "Состав" }, new float[] { 30, 180, 305 }, m.Combinations.Select(c => new[]
            {
                $"{c.Id}", c.Name,
                string.Join(" + ", c.Terms.Select(t => $"{t.Factor:0.###}·«{_doc.Index.LoadCases.GetValueOrDefault(t.LoadCaseId)?.Name}»")),
            }));
        }

        // ---- Результаты ----
        Heading("3. Результаты расчёта");
        Paragraph("Эпюра M построена на растянутом волокне. Знаки: N > 0 — растяжение; Q > 0 вращает отсечённую часть по часовой стрелке. " +
                  "Реакции — в глобальных осях (X вправо, Y вверх, M против часовой стрелки).", gray: true);
        foreach (var c in result.All)
        {
            int key = c.IsCombination ? -c.Id : c.Id;
            Heading($"{(c.IsCombination ? "Сочетание" : "Загружение")} {c.Id}. {c.Name}", 2, keepWithNext: ImageHeight + 20);
            Image(RenderScheme(key, ResultView.M, loads: !c.IsCombination, reactions: true), "Эпюра M, кН·м; нагрузки и реакции");
            SubHeading("Реакции опор");
            Table(new[] { "Узел", "Rx, кН", "Ry, кН", "M, кН·м" }, new float[] { 60, 150, 150, 155 },
                c.Reactions.Select(r => new[] { $"{r.NodeId}", F(r.Rx / kN, 2), F(r.Ry / kN, 2), F(r.Mz / kN, 2) }));
            SubHeading("Усилия в стержнях");
            Table(new[] { "Ст.", "N нач / кон, кН", "Q нач / кон, кН", "M нач / кон, кН·м", "M max (x), кН·м", "M min (x), кН·м", "|w|, мм" },
                new float[] { 30, 85, 85, 90, 80, 80, 45 },
                _doc.SummaryFor(c).Select(b => new[]
                {
                    $"{b.BarId}", $"{F(b.Start.N / kN, 2)} / {F(b.End.N / kN, 2)}", $"{F(b.Start.Q / kN, 2)} / {F(b.End.Q / kN, 2)}",
                    $"{F(b.Start.M / kN, 2)} / {F(b.End.M / kN, 2)}", $"{F(b.M.Max / kN, 2)} ({F(b.M.XMax, 2)})",
                    $"{F(b.M.Min / kN, 2)} ({F(b.M.XMin, 2)})", F(b.MaxDeflection / mm, 2),
                }));
        }
        if (result.All.Count() > 1)
        {
            Heading("Огибающая эпюра M", 2, keepWithNext: ImageHeight + 20);
            Image(RenderScheme(null, ResultView.M, loads: false, reactions: false, envelope: true),
                "Огибающая M по всем загружениям и сочетаниям, кН·м (max — сплошной линией, min — штриховой)");
        }

        // ---- Прочность ----
        Heading("4. Проверка прочности");
        Paragraph($"σ = |N|/A + |M|/W ≤ [σ] = σт / n, n = {m.Design.SafetyFactor:0.##}. Наибольшее σ по длине стержня и по всем загружениям и сочетаниям.");
        Table(new[] { "Ст.", "Сечение", "σmax, МПа", "[σ], МПа", "K", "x, м", "Загружение", "Итог" }, new float[] { 30, 120, 60, 55, 40, 40, 110, 60 },
            _doc.Strength.Select(s => new[]
            {
                $"{s.BarId}", _doc.Index.Sections.GetValueOrDefault(s.SectionId)?.Name ?? "",
                s.Status == StrengthStatus.NoData ? "—" : F(s.SigmaMax / MPa, 1), s.Status == StrengthStatus.NoData ? "—" : F(s.Allowable / MPa, 1),
                s.Status == StrengthStatus.NoData ? "—" : F(s.Utilization, 2), F(s.X, 2), s.CaseName,
                s.Status switch { StrengthStatus.Ok => "OK", StrengthStatus.Exceeded => "превышение", _ => "нет данных" },
            }), highlight: row => row[^1] == "превышение");

        // ---- Устойчивость ----
        Heading("5. Проверка устойчивости");
        Paragraph($"Рама в целом: λкр — во сколько раз нужно увеличить нагрузку до потери устойчивости (линеаризованная постановка, " +
                  $"стержни разбиты на 6 элементов). Требуемый запас [nу] = {required:0.##}.");
        Table(new[] { "Загружение / сочетание", "λкр", "Итог" }, new float[] { 300, 100, 115 },
            _doc.Stability.Select(s => new[]
            {
                s.Name, s.CriticalFactor is { } l ? F(l, 2) : "нет сжатия",
                s.CriticalFactor is { } l2 ? (l2 >= required ? "OK" : "недостаточно") : "—",
            }), highlight: row => row[^1] == "недостаточно");
        var governing = _doc.Stability.Where(s => s.CriticalFactor.HasValue).MinBy(s => s.CriticalFactor!.Value);
        if (governing is not null)
            Image(RenderScheme(governing.IsCombination ? -governing.Id : governing.Id, ResultView.Buckling, loads: false, reactions: false),
                $"Форма потери устойчивости, «{governing.Name}», λкр = {governing.CriticalFactor:F2}");
        Paragraph("Сжатые стержни: λ = μL/i, i = √(Imin/A); σкр по Эйлеру при λ ≥ λпред = π√(E/σпц), " +
                  "линейно от σпц до σт при меньших λ, σт — для коротких; nу = σкр·A/|N|.");
        Table(new[] { "Ст.", "N, кН", "μ", "λ", "σкр, МПа", "Nкр, кН", "nу", "μ по раме", "Итог" }, new float[] { 30, 60, 35, 45, 60, 65, 45, 60, 115 },
            _doc.Buckling.Select(b => b.Status == BucklingStatus.NotCompressed
                ? new[] { $"{b.BarId}", "—", F(b.Mu, 2), F(b.Slenderness, 0), "", "", "", "", "не сжат" }
                : new[]
                {
                    $"{b.BarId}", F(b.N / kN, 2), F(b.Mu, 2), F(b.Slenderness, 0), F(b.CriticalStress / MPa, 1), F(b.CriticalForce / kN, 1),
                    F(b.Safety, 2), b.MuFromFrame is { } mf ? F(mf, 2) : "—", b.Status == BucklingStatus.Ok ? "OK" : "недостаточно",
                }), highlight: row => row[^1] == "недостаточно");

        // ---- Допущения ----
        Heading("6. Принятые допущения");
        Paragraph("Линейно-упругий материал, малые перемещения, стержни Эйлера — Бернулли (без учёта сдвига). " +
                  "Плоская задача; устойчивость из плоскости учитывается только при проверке стержней (по Imin). " +
                  "Касательные напряжения не проверяются. Справочные характеристики материалов и профилей — типовые, " +
                  "для ответственных конструкций их следует сверить с сертификатами.", gray: true);
    }

    private string[] DescribeLoad(Load load) => load switch
    {
        NodalLoad n => new[] { "Сила в узле", $"узел {n.NodeId}", $"Fx = {F(n.Fx / kN, 2)} кН, Fy = {F(n.Fy / kN, 2)} кН, M = {F(n.Mz / kN, 2)} кН·м" },
        BarPointLoad p => new[] { "Сосредоточенная", $"стержень {p.BarId}",
            $"a = {F(p.Position, 3)} м: Fx = {F(p.Fx / kN, 2)}, Fy = {F(p.Fy / kN, 2)} кН, M = {F(p.Mz / kN, 2)} кН·м ({(p.Axes == LoadAxes.Local ? "местные" : "глобальные")} оси)" },
        BarDistributedLoad d => new[] { "Распределённая", $"стержень {d.BarId}",
            $"q = {F(d.Q1 / kN, 2)}…{F(d.Q2 / kN, 2)} кН/м, участок {F(d.Start, 2)}…{(d.End is { } e ? F(e, 2) : "конец")} м, " +
            $"{d.Direction switch { LoadDirection.GlobalX => "по X", LoadDirection.GlobalY => "по Y", LoadDirection.LocalX => "вдоль стержня", _ => "поперёк стержня" }}" +
            (d.Projected ? ", на проекцию" : "") },
        _ => new[] { "", "", "" },
    };

    private static string F(double v, int digits) =>
        double.IsInfinity(v) || double.IsNaN(v) ? "—" : (Math.Abs(v) < 0.5 * Math.Pow(10, -digits) ? 0 : v).ToString("F" + digits, Culture);

    // ================= Схемы =================

    private SKImage RenderScheme(int? caseKey, ResultView view, bool loads, bool reactions, bool envelope = false)
    {
        var v = new SchemeView
        {
            Settings = new ToolSettings(), PrintMode = true, ShowGrid = false, CaseKey = caseKey, View = view,
            ShowLoads = loads, ShowReactions = reactions, ShowEnvelope = envelope, ShowNodeIds = true, ShowBarIds = true,
        };
        v.Document = _doc;
        try
        {
            var size = new Size(1000, 520);
            v.Measure(size);
            v.Arrange(new Rect(size));
            v.FitAll();
            using var bitmap = new RenderTargetBitmap(new PixelSize(2000, 1040), new Vector(192, 192));
            bitmap.Render(v);
            using var ms = new MemoryStream();
            bitmap.Save(ms);
            return SKImage.FromEncodedData(ms.ToArray());
        }
        finally
        {
            v.Document = null;   // отписаться от событий документа
        }
    }

    // ================= Вёрстка =================

    private void NewPage()
    {
        if (_canvas is not null) Footer();
        if (_canvas is not null) _pdf.EndPage();
        _canvas = _pdf.BeginPage(PageW, PageH);
        _page++;
        _y = Margin;
        if (_page > 1)
        {
            using var p = Paint(8, gray: true);
            _canvas.DrawText($"{_title} — расчёт Sopromat", Margin, Margin - 14, p);
            using var line = new SKPaint { Color = new SKColor(200, 200, 200), StrokeWidth = 0.5f };
            _canvas.DrawLine(Margin, Margin - 10, PageW - Margin, Margin - 10, line);
        }
    }

    private void Footer()
    {
        using var p = Paint(8, gray: true);
        string s = $"Страница {_page}";
        _canvas!.DrawText(s, PageW - Margin - p.MeasureText(s), PageH - Margin + 10, p);
    }

    private void Finish()
    {
        Footer();
        _pdf.EndPage();
        _pdf.Close();
    }

    private void Ensure(float height)
    {
        if (_y + height > Bottom) NewPage();
    }

    private SKPaint Paint(float size, bool bold = false, bool gray = false, bool red = false) => new()
    {
        Typeface = bold ? _bold : _regular, TextSize = size, IsAntialias = true,
        Color = red ? new SKColor(180, 30, 30) : gray ? new SKColor(100, 100, 100) : new SKColor(20, 20, 20),
    };

    private void Text(string text, float size, bool bold = false, bool gray = false)
    {
        Ensure(size * 1.5f);
        using var p = Paint(size, bold, gray);
        _y += size;
        _canvas!.DrawText(text, Margin, _y, p);
        _y += size * 0.45f;
    }

    private void Heading(string text, int level = 1, float keepWithNext = 60)
    {
        float size = level == 1 ? 13 : 11;
        Ensure(size * 2 + keepWithNext);   // заголовок не остаётся одиноким внизу страницы
        _y += level == 1 ? 10 : 6;
        Text(text, size, bold: true);
        _y += 2;
    }

    private void SubHeading(string text)
    {
        Ensure(50);
        _y += 4;
        Text(text, 9.5f, bold: true);
    }

    private void Paragraph(string text, bool red = false, bool gray = false)
    {
        using var p = Paint(9, gray: gray, red: red);
        foreach (var line in Wrap(text, p, ContentW))
        {
            Ensure(13);
            _y += 11;
            _canvas!.DrawText(line, Margin, _y, p);
        }
        _y += 4;
    }

    private static IEnumerable<string> Wrap(string text, SKPaint p, float width)
    {
        var line = "";
        foreach (var word in text.Split(' '))
        {
            var candidate = line.Length == 0 ? word : line + " " + word;
            if (p.MeasureText(candidate) > width && line.Length > 0)
            {
                yield return line;
                line = word;
            }
            else line = candidate;
        }
        if (line.Length > 0) yield return line;
    }

    private void Image(SKImage image, string caption)
    {
        float h = ContentW * image.Height / image.Width;
        Ensure(h + 18);
        _canvas!.DrawImage(image, new SKRect(Margin, _y, Margin + ContentW, _y + h));
        using var border = new SKPaint { Color = new SKColor(190, 190, 190), Style = SKPaintStyle.Stroke, StrokeWidth = 0.5f };
        _canvas.DrawRect(new SKRect(Margin, _y, Margin + ContentW, _y + h), border);
        _y += h + 11;
        using var p = Paint(8, gray: true);
        _canvas.DrawText(caption, Margin, _y, p);
        _y += 8;
        image.Dispose();
    }

    /// <summary>Таблица с переносом на следующую страницу и повтором шапки.</summary>
    private void Table(string[] headers, float[] widths, IEnumerable<string[]> rows, Func<string[], bool>? highlight = null)
    {
        const float rowH = 13, size = 7.5f;
        float scale = ContentW / widths.Sum();
        var w = widths.Select(x => x * scale).ToArray();
        using var text = Paint(size);
        using var head = Paint(size, bold: true);
        using var red = Paint(size, red: true);
        using var grid = new SKPaint { Color = new SKColor(185, 185, 185), Style = SKPaintStyle.Stroke, StrokeWidth = 0.4f };
        using var headFill = new SKPaint { Color = new SKColor(232, 236, 241) };
        using var badFill = new SKPaint { Color = new SKColor(250, 228, 228) };

        void Row(string[] cells, SKPaint font, SKPaint? fill)
        {
            float x = Margin;
            if (fill is not null) _canvas!.DrawRect(new SKRect(Margin, _y, Margin + ContentW, _y + rowH), fill);
            for (int i = 0; i < w.Length; i++)
            {
                var rect = new SKRect(x, _y, x + w[i], _y + rowH);
                _canvas!.DrawRect(rect, grid);
                string s = i < cells.Length ? cells[i] : "";
                while (s.Length > 1 && font.MeasureText(s) > w[i] - 5) s = s[..^2] + "…";
                _canvas.DrawText(s, x + 2.5f, _y + rowH - 3.5f, font);
                x += w[i];
            }
            _y += rowH;
        }

        Ensure(rowH * 3);
        Row(headers, head, headFill);
        foreach (var r in rows)
        {
            if (_y + rowH > Bottom)
            {
                NewPage();
                Row(headers, head, headFill);
            }
            bool bad = highlight?.Invoke(r) == true;
            Row(r, bad ? red : text, bad ? badFill : null);
        }
        _y += 6;
    }
}
