using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Sopromat.Core.Model;

namespace Sopromat.Project;

/// <summary>Ошибка чтения файла проекта.</summary>
public sealed class ProjectFormatException : Exception
{
    public ProjectFormatException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>Оболочка файла проекта: формат, версия и сама модель.</summary>
public sealed class ProjectDocument
{
    /// <summary>Пусто по умолчанию: файл без «format» — не файл проекта (при записи заполняется).</summary>
    public string? Format { get; set; }
    public int Version { get; set; } = ProjectFile.CurrentVersion;
    /// <summary>Напоминание для человека, читающего файл: все величины в СИ.</summary>
    public string Units { get; set; } = "SI: m, N, Pa, rad";
    /// <summary>null — в файле нет схемы (ошибка при чтении).</summary>
    public StructuralModel? Model { get; set; }
}

/// <summary>
/// Чтение и запись проекта (*.sopromat.json). Значения хранятся в СИ;
/// перевод в кН, мм и т. п. — забота интерфейса.
/// </summary>
public static class ProjectFile
{
    public const string FormatName = "sopromat";
    public const int CurrentVersion = 1;
    public const string Extension = ".sopromat.json";

    internal static readonly JsonSerializerOptions Options = CreateOptions();

    public static string Serialize(StructuralModel model) =>
        JsonSerializer.Serialize(new ProjectDocument { Format = FormatName, Model = model }, Options);

    public static StructuralModel Deserialize(string json)
    {
        ProjectDocument? doc;
        try
        {
            doc = JsonSerializer.Deserialize<ProjectDocument>(json, Options);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException or ArgumentException)
        {
            // NotSupportedException — например, нагрузка без поля «type» (абстрактный тип не создать).
            throw new ProjectFormatException($"Файл повреждён или имеет неверную структуру: {ex.Message}", ex);
        }
        if (doc is null || doc.Format != FormatName)
            throw new ProjectFormatException("Это не файл проекта Sopromat.");
        if (doc.Version > CurrentVersion)
            throw new ProjectFormatException(
                $"Файл создан более новой версией программы (формат {doc.Version}, поддерживается до {CurrentVersion}).");
        if (doc.Model is null)
            throw new ProjectFormatException("В файле нет расчётной схемы.");
        // Пустые списки в файле ("nodes": null) заменяем пустыми коллекциями.
        var m = doc.Model;
        m.Nodes ??= new(); m.Materials ??= new(); m.Sections ??= new(); m.Bars ??= new(); m.Supports ??= new();
        m.LoadCases ??= new(); m.Combinations ??= new(); m.Design ??= new();
        m.Nodes.RemoveAll(x => x is null); m.Materials.RemoveAll(x => x is null); m.Sections.RemoveAll(x => x is null);
        m.Bars.RemoveAll(x => x is null); m.Supports.RemoveAll(x => x is null);
        m.LoadCases.RemoveAll(x => x is null); m.Combinations.RemoveAll(x => x is null);
        foreach (var lc in m.LoadCases) { lc.Loads ??= new(); lc.Loads.RemoveAll(x => x is null); }
        foreach (var c in m.Combinations) { c.Terms ??= new(); c.Terms.RemoveAll(x => x is null); }
        // "name": null в файле → пустое название (интерфейс и отчёт рассчитывают на строку).
        foreach (var x in m.Materials) x.Name ??= "";
        foreach (var x in m.Sections) x.Name ??= "";
        foreach (var x in m.LoadCases) x.Name ??= "";
        foreach (var x in m.Combinations) x.Name ??= "";
        return m;
    }

    /// <summary>Запись через временный файл: сбой посреди записи не портит существующий проект.</summary>
    public static void Save(StructuralModel model, string path)
    {
        string temp = path + ".tmp";
        File.WriteAllText(temp, Serialize(model));
        File.Move(temp, path, overwrite: true);
    }

    public static StructuralModel Load(string path) => Deserialize(File.ReadAllText(ResolvePath(path)));

    /// <summary>
    /// Путь к существующему файлу. Относительный путь ищется от текущего каталога, а если там файла нет —
    /// от каталога программы и выше (так профили запуска IDE с путём «examples/…» работают
    /// одинаково в Visual Studio и Rider, на Windows и macOS).
    /// </summary>
    public static string ResolvePath(string path)
    {
        if (File.Exists(path) || Path.IsPathRooted(path)) return path;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, path);
            if (File.Exists(candidate)) return candidate;
        }
        return path;
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(info =>
        {
            if (info.Type == typeof(Load))
            {
                info.PolymorphismOptions = new JsonPolymorphismOptions
                {
                    TypeDiscriminatorPropertyName = "type",
                    UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FailSerialization,
                    DerivedTypes =
                    {
                        new JsonDerivedType(typeof(NodalLoad), "nodal"),
                        new JsonDerivedType(typeof(BarPointLoad), "barPoint"),
                        new JsonDerivedType(typeof(BarDistributedLoad), "barDistributed"),
                        new JsonDerivedType(typeof(BarTemperatureLoad), "temperature"),
                        new JsonDerivedType(typeof(SupportDisplacement), "supportDisplacement"),
                    },
                };
            }
            // Вычисляемые свойства (например, Bar.IsTruss) в файл не пишем.
            if (info.Kind == JsonTypeInfoKind.Object)
                foreach (var p in info.Properties.Where(p => p.Set is null && !IsCollection(p.PropertyType)).ToList())
                    info.Properties.Remove(p);
        });

        return new JsonSerializerOptions
        {
            TypeInfoResolver = resolver,
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
    }

    private static bool IsCollection(Type t) => t != typeof(string) && typeof(System.Collections.IEnumerable).IsAssignableFrom(t);
}
