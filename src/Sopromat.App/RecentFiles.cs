using System.Text.Json;

namespace Sopromat.App;

/// <summary>
/// Последние открытые и сохранённые файлы (схемы и валы) — общий список для всех окон.
/// Хранится в профиле пользователя; при недоступности хранилища список просто не запоминается.
/// </summary>
public static class RecentFiles
{
    private const int Max = 8;
    private static List<string>? _items;

    /// <summary>Путь к файлу списка; в тестах подменяется, чтобы не трогать профиль.</summary>
    public static string StorePath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Sopromat", "recent.json");

    public static IReadOnlyList<string> Items => _items ??= Load();

    /// <summary>Поднять файл в начало списка.</summary>
    public static void Add(string path)
    {
        var list = (_items ??= Load());
        path = Path.GetFullPath(path);
        list.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        list.Insert(0, path);
        if (list.Count > Max) list.RemoveRange(Max, list.Count - Max);
        Store(list);
    }

    public static void Remove(string path)
    {
        var list = (_items ??= Load());
        list.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        Store(list);
    }

    /// <summary>Сбросить кэш (после смены <see cref="StorePath"/>).</summary>
    public static void Reload() => _items = null;

    private static List<string> Load()
    {
        try
        {
            return File.Exists(StorePath) ? JsonSerializer.Deserialize<List<string>>(File.ReadAllText(StorePath)) ?? new() : new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    private static void Store(List<string> list)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
            File.WriteAllText(StorePath, JsonSerializer.Serialize(list));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* список — удобство, не обязанность */ }
    }
}
