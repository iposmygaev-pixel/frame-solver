using Sopromat.App.Report;

namespace Sopromat.App.Machine;

/// <summary>Раздел отчёта: заголовок, абзацы и, при необходимости, таблица.</summary>
public sealed record ReportBlock(string Heading, IReadOnlyList<string> Lines,
    string[]? Headers = null, float[]? Widths = null, IReadOnlyList<string[]>? Rows = null, bool Bad = false);

/// <summary>Отчёт PDF по расчёту детали: исходные данные, результаты, вывод — разделами.</summary>
public sealed class MachineReport : PdfWriter
{
    private readonly string _caption;
    private readonly IReadOnlyList<ReportBlock> _blocks;

    private MachineReport(Stream s, string title, string caption, IReadOnlyList<ReportBlock> blocks, PdfStamp? stamp, int total)
        : base(s, title, stamp, total)
    {
        _caption = caption;
        _blocks = blocks;
    }

    public static void Write(Stream stream, string title, string caption, IReadOnlyList<ReportBlock> blocks, PdfStamp? stamp = null) =>
        WriteTwoPass(stream, stamp, (s, total) => new MachineReport(s, title, caption, blocks, stamp, total), r => r.Build());

    private void Build()
    {
        NewPage();
        Text(_title, 16, bold: true);
        Paragraph($"Дата: {DateTime.Now:dd.MM.yyyy}. {_caption}", gray: true);
        int n = 1;
        foreach (var b in _blocks)
        {
            Heading($"{n++}. {b.Heading}");
            foreach (var line in b.Lines) Paragraph(line, red: b.Bad && line.StartsWith("НЕ"));
            if (b.Headers is not null && b.Rows is not null)
                Table(b.Headers, b.Widths ?? b.Headers.Select(_ => 1f).ToArray(), b.Rows);
        }
    }
}
