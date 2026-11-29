using System.Text;

namespace Sopromat.Project;

/// <summary>
/// Запись файла «всё или ничего»: сначала во временный файл рядом, затем замена. Если запись или формирование
/// содержимого прервались, прежний файл остаётся нетронутым, а временный удаляется.
/// </summary>
public static class AtomicFile
{
    public static void Write(string path, Action<Stream> write)
    {
        string temp = path + ".tmp";
        try
        {
            using (var stream = File.Create(temp)) write(stream);
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw;
        }
    }

    public static void WriteText(string path, string text, Encoding? encoding = null) =>
        Write(path, s =>
        {
            var e = encoding ?? new UTF8Encoding(false);
            var pre = e.GetPreamble();
            s.Write(pre, 0, pre.Length);
            var bytes = e.GetBytes(text);
            s.Write(bytes, 0, bytes.Length);
        });

    /// <summary>Имя файла без запрещённых символов (для имени по умолчанию в диалоге сохранения).</summary>
    public static string SafeName(string name)
    {
        var bad = Path.GetInvalidFileNameChars().Concat(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' }).ToHashSet();
        var s = new string(name.Select(c => bad.Contains(c) || char.IsControl(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
        return s.Length == 0 ? "Без имени" : s;
    }
}
