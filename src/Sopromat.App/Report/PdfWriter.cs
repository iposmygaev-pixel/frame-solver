using SkiaSharp;

namespace Sopromat.App.Report;

/// <summary>
/// Основная надпись по ГОСТ 2.104 (текстовый документ): обозначение, наименование, организация,
/// подписи. Пустые поля остаются пустыми — их можно заполнить от руки.
/// </summary>
public sealed record PdfStamp
{
    public string Designation { get; init; } = "";
    public string Title { get; init; } = "";
    public string Organization { get; init; } = "";
    public string Developer { get; init; } = "";
    public string Checker { get; init; } = "";
    public string TechControl { get; init; } = "";
    public string NormControl { get; init; } = "";
    public string Approver { get; init; } = "";
    /// <summary>Литера документа (например, «О», «А»).</summary>
    public string Letter { get; init; } = "";
}

/// <summary>
/// Вёрстка отчёта PDF (A4): страницы с колонтитулами, заголовки, абзацы с переносом, рисунки,
/// таблицы с переносом на следующую страницу. Общая для отчётов по схеме и по валу.
/// С основной надписью (<see cref="PdfStamp"/>) — рамка по ГОСТ 2.301 (поле 20 мм слева, 5 мм с остальных сторон),
/// основная надпись по форме 2 на первом листе и 2а на последующих, номер листа и число листов.
/// </summary>
public abstract class PdfWriter : IDisposable
{
    protected const float PageW = 595, PageH = 842;
    private const float Mm = 72f / 25.4f;

    protected readonly string _title;
    private readonly SKDocument _pdf;
    private readonly SKTypeface _regular, _bold;
    private readonly PdfStamp? _stamp;
    private readonly int _totalPages;
    protected SKCanvas? _canvas;
    protected float _y;
    private int _page;

    /// <summary>Число листов отчёта (после <see cref="Finish"/>).</summary>
    public int Pages => _page;

    /// <summary>Левый край текста, ширина поля текста, верх и низ поля текста на текущем листе.</summary>
    protected float Left => _stamp is null ? 40 : 20 * Mm + 5 * Mm;
    protected float ContentW => _stamp is null ? PageW - 80 : PageW - 5 * Mm - 5 * Mm - Left;
    private float Top => _stamp is null ? 40 : 5 * Mm + 8 * Mm;
    protected float Bottom => _stamp is null ? PageH - 40 - 18 : PageH - 5 * Mm - (_page <= FirstFramedPage ? 40 : 15) * Mm - 4 * Mm;

    /// <summary>Лист с основной надписью формы 2 (пояснительная записка: 2 — после титульного листа).</summary>
    protected int FirstFramedPage { get; init; } = 1;
    private bool _plainPage;
    protected bool HasStamp => _stamp is not null;

    /// <summary>Титульный лист (ГОСТ 2.105): без рамки и основной надписи, но входит в число листов.</summary>
    protected internal void NewTitlePage()
    {
        _plainPage = true;
        try { NewPage(); } finally { _plainPage = false; }
    }

    /// <param name="stamp">Основная надпись (null — простой отчёт с колонтитулами).</param>
    /// <param name="totalPages">Число листов для графы «Листов» (известно со второго прохода; 0 — не печатать).</param>
    protected PdfWriter(Stream stream, string title, PdfStamp? stamp = null, int totalPages = 0)
    {
        _title = title;
        _stamp = stamp;
        _totalPages = totalPages;
        _pdf = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
        {
            Title = $"Расчёт: {title}", Creator = "Sopromat", Producer = "Sopromat", Creation = DateTime.Now,
        });
        // Шрифт с кириллицей: системный, подобранный по символу.
        _regular = SKFontManager.Default.MatchCharacter("Arial", SKFontStyle.Normal, null, 'Ж')
                   ?? SKFontManager.Default.MatchCharacter('Ж') ?? SKTypeface.Default;
        _bold = SKFontManager.Default.MatchCharacter("Arial", SKFontStyle.Bold, null, 'Ж') ?? _regular;
    }

    public void Dispose() => _pdf.Dispose();

    /// <summary>
    /// Символы, которых нет в основных шрифтах PDF (Arial): знак диаметра «⌀» печатается как «Ø»,
    /// корни ∛, ∜ — как «³√», «⁴√»; иначе на их месте — пустой квадрат.
    /// </summary>
    protected static string Pdf(string s) => s.Replace('⌀', 'Ø').Replace("∛", "³√").Replace("∜", "⁴√");

    /// <summary>Высота рисунка на ширину поля текста (для «не отрывать заголовок от рисунка»).</summary>
    protected internal float ImageHeightFor(int width, int height) => ContentW * height / width;

    /// <summary>
    /// Записать отчёт; с основной надписью — в два прохода: первый считает листы для графы «Листов».
    /// </summary>
    protected static void WriteTwoPass<T>(Stream stream, PdfStamp? stamp, Func<Stream, int, T> make, Action<T> build, bool always = false) where T : PdfWriter
    {
        int total = 0;
        if (stamp is not null || always)
        {
            using var probe = new MemoryStream();
            using var first = make(probe, 0);
            build(first);
            first.Finish();
            total = first.Pages;
            FirstPass = first.Headings.ToList();
        }
        using var w = make(stream, total);
        build(w);
        w.Finish();
        FirstPass = null;
    }

    /// <summary>Заголовки первого прохода — во втором проходе по ним строится содержание.</summary>
    [ThreadStatic] protected static List<(string text, int level, int page)>? FirstPass;

    // ================= Вёрстка =================

    protected internal void NewPage()
    {
        if (_canvas is not null) Footer();
        if (_canvas is not null) _pdf.EndPage();
        _canvas = _pdf.BeginPage(PageW, PageH);
        _page++;
        _y = Top;
        if (_stamp is not null)
        {
            if (!_plainPage) DrawFrame();
            return;
        }
        if (_plainPage) return;
        if (_page > 1)
        {
            using var p = Paint(8, gray: true);
            _canvas.DrawText(Pdf($"{_title} — расчёт Sopromat"), Left, Top - 14, p);
            using var line = new SKPaint { Color = new SKColor(200, 200, 200), StrokeWidth = 0.5f };
            _canvas.DrawLine(Left, Top - 10, PageW - 40, Top - 10, line);
        }
    }

    protected void Footer()
    {
        if (_stamp is not null) return;   // номер листа — в основной надписи
        using var p = Paint(8, gray: true);
        string s = $"Страница {_page}";
        _canvas!.DrawText(s, PageW - 40 - p.MeasureText(s), PageH - 40 + 10, p);
    }

    protected void Finish()
    {
        Footer();
        _pdf.EndPage();
        _pdf.Close();
    }

    // ---- Рамка и основная надпись (ГОСТ 2.104, формы 2 и 2а) ----

    private void DrawFrame()
    {
        var st = _stamp!;
        var c = _canvas!;
        using var thick = new SKPaint { Color = SKColors.Black, Style = SKPaintStyle.Stroke, StrokeWidth = 0.7f * Mm / 1.4f, IsAntialias = true };
        using var thin = new SKPaint { Color = SKColors.Black, Style = SKPaintStyle.Stroke, StrokeWidth = 0.35f * Mm / 1.4f, IsAntialias = true };
        float x0 = 20 * Mm, y0 = 5 * Mm, x1 = PageW - 5 * Mm, y1 = PageH - 5 * Mm;
        c.DrawRect(new SKRect(x0, y0, x1, y1), thick);

        bool first = _page == FirstFramedPage;
        float h = (first ? 40 : 15) * Mm, bx = x1 - 185 * Mm, by = y1 - h;
        c.DrawRect(new SKRect(bx, by, x1, y1), thick);

        void Cell(float x, float y, float w, float hh, string text, float size, bool center = false, SKPaint? border = null)
        {
            if (border is not null) c.DrawRect(new SKRect(x, y, x + w, y + hh), border);
            if (text.Length == 0) return;
            using var p = Paint(size);
            string t = text;
            while (t.Length > 1 && p.MeasureText(t) > w - 3) t = t[..^1];
            float tx = center ? x + (w - p.MeasureText(t)) / 2 : x + 1.5f;
            c.DrawText(Pdf(t), tx, y + hh / 2 + size * 0.35f, p);
        }

        // Левая часть: графы изменений и подписей; колонки 7, 10, 23, 15, 10 мм.
        float[] cols = { 7 * Mm, 10 * Mm, 23 * Mm, 15 * Mm, 10 * Mm };
        float row = 5 * Mm, lx = bx;
        int rows = first ? 8 : 3;
        const int header = 2;   // строки 0–1 — изменения, 2 — шапка, далее — подписи
        for (int r = 0; r < rows; r++)
        {
            float cy = by + r * row;
            // Строки подписей: «Разраб.» и т. п. занимают первые две графы (7 + 10 мм).
            float[] widths = first && r > header ? new[] { cols[0] + cols[1], cols[2], cols[3], cols[4] } : cols;
            var pen = r is header or header + 1 ? thick : thin;
            float cx = lx;
            foreach (var w in widths)
            {
                c.DrawRect(new SKRect(cx, cy, cx + w, cy + row), pen);
                cx += w;
            }
        }
        var heads = new[] { "Изм.", "Лист", "№ докум.", "Подп.", "Дата" };
        float hx = lx;
        for (int k = 0; k < 5; k++) { Cell(hx, by + header * row, cols[k], row, heads[k], 6.5f, center: true); hx += cols[k]; }
        if (first)
        {
            var people = new[] { ("Разраб.", st.Developer), ("Пров.", st.Checker), ("Т. контр.", st.TechControl), ("Н. контр.", st.NormControl), ("Утв.", st.Approver) };
            for (int i = 0; i < people.Length; i++)
            {
                float yy = by + (header + 1 + i) * row;
                Cell(lx, yy, cols[0] + cols[1], row, people[i].Item1, 6.5f);
                Cell(lx + cols[0] + cols[1], yy, cols[2], row, people[i].Item2, 6.5f);
            }
        }

        float rx = bx + 65 * Mm, rw = 120 * Mm;
        if (first)
        {
            // Обозначение (15 мм), наименование (70 мм) и графы «Лит.», «Лист», «Листов», организация.
            Cell(rx, by, rw, 15 * Mm, st.Designation, 13, center: true, border: thick);
            Cell(rx, by + 15 * Mm, 70 * Mm, 25 * Mm, st.Title.Length > 0 ? st.Title : _title, 10, center: true, border: thick);
            float gx = rx + 70 * Mm, gy = by + 15 * Mm;
            Cell(gx, gy, 15 * Mm, row, "Лит.", 6.5f, true, thick);
            Cell(gx + 15 * Mm, gy, 15 * Mm, row, "Лист", 6.5f, true, thick);
            Cell(gx + 30 * Mm, gy, 20 * Mm, row, "Листов", 6.5f, true, thick);
            for (int k = 0; k < 3; k++) Cell(gx + k * 5 * Mm, gy + row, 5 * Mm, row, k == 0 ? st.Letter : "", 7, true, thin);
            Cell(gx + 15 * Mm, gy + row, 15 * Mm, row, _page.ToString(), 7, true, thin);
            Cell(gx + 30 * Mm, gy + row, 20 * Mm, row, _totalPages > 0 ? _totalPages.ToString() : "", 7, true, thin);
            Cell(gx, gy + 2 * row, 50 * Mm, 15 * Mm, st.Organization, 9, center: true, border: thick);
        }
        else
        {
            Cell(rx, by, 110 * Mm, 15 * Mm, st.Designation, 13, center: true, border: thick);
            Cell(rx + 110 * Mm, by, 10 * Mm, 7 * Mm, "Лист", 6.5f, true, thick);
            Cell(rx + 110 * Mm, by + 7 * Mm, 10 * Mm, 8 * Mm, _page.ToString(), 8, true, thick);
        }
    }

    protected internal void Ensure(float height)
    {
        if (_y + height > Bottom) NewPage();
    }

    protected SKPaint Paint(float size, bool bold = false, bool gray = false, bool red = false) => new()
    {
        Typeface = bold ? _bold : _regular, TextSize = size, IsAntialias = true,
        Color = red ? new SKColor(180, 30, 30) : gray ? new SKColor(100, 100, 100) : new SKColor(20, 20, 20),
    };

    protected internal void Text(string text, float size, bool bold = false, bool gray = false)
    {
        Ensure(size * 1.5f);
        using var p = Paint(size, bold, gray);
        _y += size;
        _canvas!.DrawText(Pdf(text), Left, _y, p);
        _y += size * 0.45f;
    }

    /// <summary>Заголовки с номерами листов — для содержания (собираются при каждом проходе).</summary>
    public List<(string text, int level, int page)> Headings { get; } = new();

    protected internal void Heading(string text, int level = 1, float keepWithNext = 60)
    {
        float size = level == 1 ? 13 : 11;
        Ensure(size * 2 + keepWithNext);   // заголовок не остаётся одиноким внизу страницы
        Headings.Add((text, level, _page));
        _y += level == 1 ? 10 : 6;
        Text(text, size, bold: true);
        _y += 2;
    }

    protected internal void SubHeading(string text)
    {
        Ensure(50);
        _y += 4;
        Text(text, 9.5f, bold: true);
    }

    protected internal void Paragraph(string text, bool red = false, bool gray = false)
    {
        using var p = Paint(9, gray: gray, red: red);
        foreach (var line in Wrap(text, p, ContentW))
        {
            Ensure(13);
            _y += 11;
            _canvas!.DrawText(Pdf(line), Left, _y, p);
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

    protected internal void Image(SKImage image, string caption)
    {
        float h = ContentW * image.Height / image.Width;
        Ensure(h + 18);
        _canvas!.DrawImage(image, new SKRect(Left, _y, Left + ContentW, _y + h));
        using var border = new SKPaint { Color = new SKColor(190, 190, 190), Style = SKPaintStyle.Stroke, StrokeWidth = 0.5f };
        _canvas.DrawRect(new SKRect(Left, _y, Left + ContentW, _y + h), border);
        _y += h + 2;
        using var p = Paint(8, gray: true);
        foreach (var line in Wrap(caption, p, ContentW))
        {
            _y += 9;
            _canvas.DrawText(Pdf(line), Left, _y, p);
        }
        _y += 8;
        image.Dispose();
    }

    /// <summary>Таблица с переносом на следующую страницу и повтором шапки.</summary>
    protected internal void Table(string[] headers, float[] widths, IEnumerable<string[]> rows, Func<string[], bool>? highlight = null)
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
            float x = Left;
            if (fill is not null) _canvas!.DrawRect(new SKRect(Left, _y, Left + ContentW, _y + rowH), fill);
            for (int i = 0; i < w.Length; i++)
            {
                var rect = new SKRect(x, _y, x + w[i], _y + rowH);
                _canvas!.DrawRect(rect, grid);
                string s = i < cells.Length ? cells[i] : "";
                while (s.Length > 1 && font.MeasureText(s) > w[i] - 5) s = s[..^2] + "…";
                _canvas.DrawText(Pdf(s), x + 2.5f, _y + rowH - 3.5f, font);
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
