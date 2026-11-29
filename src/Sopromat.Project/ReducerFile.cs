using System.Text.Json;
using Sopromat.Core.Reducers;

namespace Sopromat.Project;

/// <summary>Оболочка файла редуктора.</summary>
public sealed class ReducerFileDocument
{
    public string? Format { get; set; }
    public int Version { get; set; } = ReducerFile.CurrentVersion;
    public string Units { get; set; } = "SI: m, N, Pa, rad; T — Н·м, n — об/мин";
    public Reducer? Reducer { get; set; }
}

/// <summary>Чтение и запись редуктора (*.reducer.json): кинематика, ступени, валы целиком.</summary>
public static class ReducerFile
{
    public const string FormatName = "sopromat-reducer";
    public const int CurrentVersion = 1;
    public const string Extension = ".reducer.json";

    public static string Serialize(Reducer r) =>
        JsonSerializer.Serialize(new ReducerFileDocument { Format = FormatName, Reducer = r }, ProjectFile.Options);

    public static Reducer Deserialize(string json)
    {
        ReducerFileDocument? doc;
        try { doc = JsonSerializer.Deserialize<ReducerFileDocument>(json, ProjectFile.Options); }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException or ArgumentException)
        { throw new ProjectFormatException($"Файл повреждён или имеет неверную структуру: {ex.Message}", ex); }
        if (doc is null || doc.Format != FormatName) throw new ProjectFormatException("Это не файл редуктора Sopromat.");
        if (doc.Version > CurrentVersion)
            throw new ProjectFormatException($"Файл создан более новой версией программы (формат {doc.Version}, поддерживается до {CurrentVersion}).");
        var r = doc.Reducer ?? throw new ProjectFormatException("В файле нет редуктора.");
        r.Name ??= "Редуктор";
        r.Stages ??= new(); r.Shafts ??= new();
        r.Stages.RemoveAll(x => x is null); r.Shafts.RemoveAll(x => x is null);
        // Валы — через тот же разбор, что и файл вала (пустые списки, примечания).
        r.Shafts = r.Shafts.Select(s => ShaftFile.Deserialize(ShaftFile.Serialize(s))).ToList();
        return r;
    }

    public static void Save(Reducer r, string path)
    {
        string temp = path + ".tmp";
        File.WriteAllText(temp, Serialize(r));
        File.Move(temp, path, overwrite: true);
    }

    public static Reducer Load(string path) => Deserialize(File.ReadAllText(ProjectFile.ResolvePath(path)));
}
