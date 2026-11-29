using System.Text.Json;
using Avalonia.Controls;

namespace Sopromat.App.Report;

/// <summary>
/// Оформление отчёта: спросить перед сохранением, оформлять ли по ЕСКД и чем заполнить основную надпись.
/// Последние значения запоминаются в профиле пользователя (обозначение и наименование — свои у каждого отчёта).
/// </summary>
public static class ReportOptions
{
    private sealed record Saved(bool UseEskd, PdfStamp Stamp);

    public static string StorePath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Sopromat", "stamp.json");

    /// <summary>Диалог оформления. null — отмена; (false, null) — простой отчёт; (true, надпись) — по ЕСКД.</summary>
    public static async Task<(bool ok, PdfStamp? stamp)> AskAsync(Window owner, string defaultTitle)
    {
        var saved = Load();
        var st = saved.Stamp;
        var r = await Dialogs.Form(owner, "Отчёт PDF",
            "По ЕСКД: рамка по ГОСТ 2.301, основная надпись по ГОСТ 2.104 (форма 2 на первом листе, 2а — на остальных), «Лист» и «Листов». " +
            "Пустые графы остаются пустыми — их можно заполнить от руки.",
            new[]
            {
                new Dialogs.FormField("Обозначение документа", st.Designation),
                new Dialogs.FormField("Наименование", defaultTitle),
                new Dialogs.FormField("Организация", st.Organization),
                new Dialogs.FormField("Разработал", st.Developer),
                new Dialogs.FormField("Проверил", st.Checker),
                new Dialogs.FormField("Т. контроль", st.TechControl),
                new Dialogs.FormField("Н. контроль", st.NormControl),
                new Dialogs.FormField("Утвердил", st.Approver),
                new Dialogs.FormField("Литера", st.Letter),
            },
            checks: new[] { new Dialogs.FormCheck("Оформить по ЕСКД (рамка и основная надпись)", saved.UseEskd) });
        if (r is null) return (false, null);
        var v = r.Values;
        var stamp = new PdfStamp
        {
            Designation = v[0].Trim(), Title = v[1].Trim(), Organization = v[2].Trim(), Developer = v[3].Trim(), Checker = v[4].Trim(),
            TechControl = v[5].Trim(), NormControl = v[6].Trim(), Approver = v[7].Trim(), Letter = v[8].Trim(),
        };
        bool eskd = r.Checks[0];
        Store(new Saved(eskd, stamp with { Title = "" }));
        return (true, eskd ? stamp : null);
    }

    private static Saved Load()
    {
        try
        {
            if (File.Exists(StorePath) && JsonSerializer.Deserialize<Saved>(File.ReadAllText(StorePath)) is { Stamp: not null } s) return s;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        return new Saved(false, new PdfStamp());
    }

    private static void Store(Saved s)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
            File.WriteAllText(StorePath, JsonSerializer.Serialize(s));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
