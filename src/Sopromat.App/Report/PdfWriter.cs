using SkiaSharp;

namespace Sopromat.App.Report;

/// <summary>
/// Вёрстка отчёта PDF (A4): страницы с колонтитулами, заголовки, абзацы с переносом, рисунки,
/// таблицы с переносом на следующую страницу. Общая для отчётов по схеме и по валу.
/// </summary>
public abstract class PdfWriter : IDisposable
{
    protected const float PageW = 595, PageH = 842, Margin = 40, ContentW = PageW - 2 * Margin, Bottom = PageH - Margin - 18;

    protected readonly string _title;
    private readonly SKDocument _pdf;
    private readonly SKTypeface _regular, _bold;
    protected SKCanvas? _canvas;
    protected float _y;
    private int _page;

    protected PdfWriter(Stream stream, string title)
    {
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

    public void Dispose() => _pdf.Dispose();

    // ================= Вёрстка =================

    protected void NewPage()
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

    protected void Footer()
    {
        using var p = Paint(8, gray: true);
        string s = $"Страница {_page}";
        _canvas!.DrawText(s, PageW - Margin - p.MeasureText(s), PageH - Margin + 10, p);
    }

    protected void Finish()
    {
        Footer();
        _pdf.EndPage();
        _pdf.Close();
    }

    protected void Ensure(float height)
    {
        if (_y + height > Bottom) NewPage();
    }

    protected SKPaint Paint(float size, bool bold = false, bool gray = false, bool red = false) => new()
    {
        Typeface = bold ? _bold : _regular, TextSize = size, IsAntialias = true,
        Color = red ? new SKColor(180, 30, 30) : gray ? new SKColor(100, 100, 100) : new SKColor(20, 20, 20),
    };

    protected void Text(string text, float size, bool bold = false, bool gray = false)
    {
        Ensure(size * 1.5f);
        using var p = Paint(size, bold, gray);
        _y += size;
        _canvas!.DrawText(text, Margin, _y, p);
        _y += size * 0.45f;
    }

    protected void Heading(string text, int level = 1, float keepWithNext = 60)
    {
        float size = level == 1 ? 13 : 11;
        Ensure(size * 2 + keepWithNext);   // заголовок не остаётся одиноким внизу страницы
        _y += level == 1 ? 10 : 6;
        Text(text, size, bold: true);
        _y += 2;
    }

    protected void SubHeading(string text)
    {
        Ensure(50);
        _y += 4;
        Text(text, 9.5f, bold: true);
    }

    protected void Paragraph(string text, bool red = false, bool gray = false)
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

    protected void Image(SKImage image, string caption)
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
    protected void Table(string[] headers, float[] widths, IEnumerable<string[]> rows, Func<string[], bool>? highlight = null)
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
