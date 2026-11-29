using System.Text.Json;
using Sopromat.Core.Model;
using Sopromat.Core.Shafts;

namespace Sopromat.Project;

/// <summary>Оболочка файла вала.</summary>
public sealed class ShaftFileDocument
{
    /// <summary>Пусто по умолчанию: файл без «format» — не файл вала (при записи заполняется).</summary>
    public string? Format { get; set; }
    public int Version { get; set; } = ShaftFile.CurrentVersion;
    public string Units { get; set; } = "SI: m, N, Pa, rad";
    public Shaft? Shaft { get; set; }
}

/// <summary>Чтение и запись вала (*.shaft.json). Значения — в СИ.</summary>
public static class ShaftFile
{
    public const string FormatName = "sopromat-shaft";
    public const int CurrentVersion = 1;
    public const string Extension = ".shaft.json";

    public static string Serialize(Shaft shaft) => JsonSerializer.Serialize(new ShaftFileDocument { Format = FormatName, Shaft = shaft }, ProjectFile.Options);

    public static Shaft Deserialize(string json)
    {
        ShaftFileDocument? doc;
        try { doc = JsonSerializer.Deserialize<ShaftFileDocument>(json, ProjectFile.Options); }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException or ArgumentException)
        { throw new ProjectFormatException($"Файл повреждён или имеет неверную структуру: {ex.Message}", ex); }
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
    /// Пример: тихоходный вал цилиндрического редуктора, n = 190 об/мин. Слева — выходной конец ⌀45 под полумуфту (шпонка),
    /// конические подшипники 7211 враспор (⌀55), колесо на ⌀62 (шпонка и посадка с натягом), буртик ⌀70.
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
                new ShaftStep(80 * mm, 45 * mm, filletRight: 1.5 * mm) { ChamferLeft = 1.5 * mm },
                new ShaftStep(40 * mm, 50 * mm, filletRight: 2 * mm),
                new ShaftStep(25 * mm, 55 * mm, filletRight: 2 * mm),
                new ShaftStep(60 * mm, 62 * mm, filletRight: 2.5 * mm),
                new ShaftStep(10 * mm, 70 * mm, filletRight: 2.5 * mm) { ChamferLeft = 1 * mm, ChamferRight = 1 * mm },
                new ShaftStep(25 * mm, 55 * mm) { ChamferRight = 1.5 * mm },
            },
            Joints =
            {
                new ShaftJoint { Kind = JointKind.Keyway, Start = 5 * mm, Length = 70 * mm, Width = 14 * mm, Depth = 5.5 * mm, Note = "под полумуфту" },
                new ShaftJoint { Kind = JointKind.Keyway, Start = 150 * mm, Length = 50 * mm, Width = 18 * mm, Depth = 7 * mm, Note = "под колесо" },
                new ShaftJoint { Kind = JointKind.PressFit, Start = 145 * mm, Length = 60 * mm, Note = "колесо" },
            },
            Bearings =
            {
                // Конические роликовые 7211 враспор — под осевую силу косозубого колеса.
                new ShaftBearing { X = 132.5 * mm, Kind = BearingKind.TaperedRoller, Designation = "7211", C = 84200, C0 = 61000, E = 0.41, Y = 1.46 },
                new ShaftBearing { X = 227.5 * mm, Axial = true, Kind = BearingKind.TaperedRoller, Designation = "7211", C = 84200, C0 = 61000, E = 0.41, Y = 1.46 },
            },
            Loads =
            {
                // Полумуфта: подводимый момент и консольная сила от несоосности.
                new ShaftLoad { X = 40 * mm, Fv = -1200, T = 450, Mass = 4, Note = "полумуфта" },
                // Косозубое колесо d = 250 мм: Ft = 3600 Н, Fr = 1340 Н, Fa = 900 Н; момент Fa·d/2 = 112.5 Н·м.
                new ShaftLoad { X = 175 * mm, Fv = -1340, Fh = 3600, Fa = 900, Mv = 112.5, T = -450, Mass = 12, Module = 2.5 * mm, Note = "колесо" },
            },
            // Режимы: 30 % времени — полная нагрузка, 50 % — 0.7, 20 % — 0.3; пуск — Kп = 2.
            Design = new ShaftDesign { Speed = 190, PeakFactor = 2, Modes = { new(30, 1), new(50, 0.7), new(20, 0.3) } },
        };
        return s;
    }
}
