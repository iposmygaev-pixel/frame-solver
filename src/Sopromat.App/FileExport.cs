using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Sopromat.Project;

namespace Sopromat.App;

/// <summary>
/// Экспорт в файл из любого окна: диалог сохранения (имя по умолчанию очищается от запрещённых символов),
/// атомарная запись и одно сообщение об итоге. Любая ошибка формирования или записи — сообщение пользователю,
/// а не тихо потерянное исключение фоновой задачи; недописанный файл не остаётся.
/// </summary>
internal static class FileExport
{
    public static readonly FilePickerFileType Pdf = new("PDF") { Patterns = new[] { "*.pdf" } };
    public static readonly FilePickerFileType Dxf = new("DXF (AutoCAD R12)") { Patterns = new[] { "*.dxf" } };
    public static readonly FilePickerFileType Csv = new("CSV (Excel)") { Patterns = new[] { "*.csv" } };

    /// <summary>Путь из диалога сохранения или null, если пользователь отказался.</summary>
    public static async Task<string?> AskPath(TopLevel owner, string title, FilePickerFileType type, string suggestedName)
    {
        string ext = type.Patterns?.FirstOrDefault()?.TrimStart('*', '.') ?? "";
        string name = AtomicFile.SafeName(suggestedName);
        if (ext.Length > 0 && !name.EndsWith("." + ext, StringComparison.OrdinalIgnoreCase)) name += "." + ext;
        var f = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title, DefaultExtension = ext, SuggestedFileName = name, FileTypeChoices = new[] { type },
        });
        return f?.TryGetLocalPath();
    }

    /// <summary>Записать файл; null — успешно, иначе текст ошибки.</summary>
    public static string? TryWrite(string path, Action<Stream> write)
    {
        try { AtomicFile.Write(path, write); return null; }
        catch (Exception ex) { return ex.Message; }
    }

    /// <summary>
    /// Диалог, запись, сообщение. <paramref name="done"/> — начало сообщения об успехе («Отчёт сохранён»),
    /// <paramref name="show"/> — строка состояния окна (текст, ошибка).
    /// </summary>
    public static async Task<bool> Export(TopLevel owner, string title, FilePickerFileType type, string suggestedName,
        Action<Stream> write, Action<string, bool> show, string done)
    {
        if (await AskPath(owner, title, type, suggestedName) is not { } path) return false;
        string? error = TryWrite(path, write);
        show(error is null ? $"{done}: {path}" : $"Не удалось сохранить: {error}", error is not null);
        return error is null;
    }
}
