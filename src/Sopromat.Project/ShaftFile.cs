using System.Text.Json;
using Sopromat.Core.Model;
using Sopromat.Core.Shafts;

namespace Sopromat.Project;

/// <summary>Оболочка файла вала.</summary>
public sealed class ShaftDocument
{
    public string Format { get; set; } = ShaftFile.FormatName;
    public int Version { get; set; } = ShaftFile.CurrentVersion;
    public string Units { get; set; } = "SI: m, N, Pa, rad";
    public Shaft Shaft { get; set; } = new();
}

/// <summary>Чтение и запись вала (*.shaft.json). Значения — в СИ.</summary>
public static class ShaftFile
{
    public const string FormatName = "sopromat-shaft";
    public const int CurrentVersion = 1;
    public const string Extension = ".shaft.json";

    public static string Serialize(Shaft shaft) => JsonSerializer.Serialize(new ShaftDocument { Shaft = shaft }, ProjectFile.Options);

    public static Shaft Deserialize(string json)
    {
        ShaftDocument? doc;
        try { doc = JsonSerializer.Deserialize<ShaftDocument>(json, ProjectFile.Options); }
        catch (JsonException ex) { throw new ProjectFormatException($"Файл повреждён или имеет неверную структуру: {ex.Message}", ex); }
        if (doc is null || doc.Format != FormatName) throw new ProjectFormatException("Это не файл вала Sopromat.");
        if (doc.Version > CurrentVersion)
            throw new ProjectFormatException($"Файл создан более новой версией программы (формат {doc.Version}, поддерживается до {CurrentVersion}).");
        var s = doc.Shaft ?? throw new ProjectFormatException("В файле нет вала.");
        s.Name ??= "Вал";
        s.Material ??= new Material();
        s.Material.Name ??= "";
        s.Steps ??= new(); s.Joints ??= new(); s.Bearings ??= new(); s.Loads ??= new(); s.Design ??= new();
        s.Steps.RemoveAll(x => x is null); s.Joints.RemoveAll(x => x is null);
        s.Bearings.RemoveAll(x => x is null); s.Loads.RemoveAll(x => x is null);
        foreach (var j in s.Joints) j.Note ??= "";
        foreach (var b in s.Bearings) b.Note ??= "";
        foreach (var l in s.Loads) l.Note ??= "";
        return s;
    }

    /// <summary>Запись через временный файл.</summary>
    public static void Save(Shaft shaft, string path)
    {
        string temp = path + ".tmp";
        File.WriteAllText(temp, Serialize(shaft));
        File.Move(temp, path, overwrite: true);
    }

    public static Shaft Load(string path) => Deserialize(File.ReadAllText(ProjectFile.ResolvePath(path)));

    /// <summary>
    /// Пример: тихоходный вал цилиндрического редуктора. Слева — выходной конец под полумуфту (шпонка),
    /// подшипники ⌀45, колесо на ⌀52 (шпонка, посадка с натягом), буртик ⌀60, канавка под кольцо.
    /// </summary>
    public static Shaft GearboxShaft()
    {
        const double mm = 1e-3, MPa = 1e6;
        var s = new Shaft
        {
            Name = "Тихоходный вал редуктора",
            Material = new Material(1, "Сталь 45 (ГОСТ 1050), улучш.", 2.0e11, 540 * MPa, 780 * MPa, 7850),
            Steps =
            {
                new ShaftStep(60 * mm, 38 * mm, filletRight: 1.5 * mm) { ChamferLeft = 1.5 * mm },
                new ShaftStep(40 * mm, 42 * mm, filletRight: 1.5 * mm),
                new ShaftStep(25 * mm, 45 * mm, filletRight: 2 * mm),
                new ShaftStep(60 * mm, 52 * mm, filletRight: 2 * mm),
                new ShaftStep(10 * mm, 60 * mm, filletRight: 2 * mm) { ChamferLeft = 1 * mm, ChamferRight = 1 * mm },
                new ShaftStep(25 * mm, 45 * mm) { ChamferRight = 1.5 * mm },
            },
            Joints =
            {
                new ShaftJoint { Kind = JointKind.Keyway, Start = 8 * mm, Length = 45 * mm, Width = 10 * mm, Depth = 5 * mm, Note = "под полумуфту" },
                new ShaftJoint { Kind = JointKind.Keyway, Start = 132 * mm, Length = 45 * mm, Width = 16 * mm, Depth = 6 * mm, Note = "под колесо" },
                new ShaftJoint { Kind = JointKind.PressFit, Start = 125 * mm, Length = 60 * mm, Note = "колесо H7/r6" },
            },
            Bearings =
            {
                new ShaftBearing { X = 112.5 * mm, Note = "подшипник 209" },
                new ShaftBearing { X = 207.5 * mm, Axial = true, Note = "подшипник 209" },
            },
            Loads =
            {
                // Полумуфта: подводимый момент и консольная сила от несоосности.
                new ShaftLoad { X = 30 * mm, Fv = -1200, T = 450, Note = "полумуфта" },
                // Косозубое колесо d = 250 мм: Ft = 3600 Н, Fr = 1340 Н, Fa = 900 Н; момент Fa·d/2 = 112.5 Н·м.
                new ShaftLoad { X = 155 * mm, Fv = -1340, Fh = 3600, Fa = 900, Mv = 112.5, T = -450, Note = "колесо" },
            },
        };
        return s;
    }
}
