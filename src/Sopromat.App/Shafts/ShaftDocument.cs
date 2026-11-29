using Sopromat.Core.Analysis;
using Sopromat.Core.Shafts;
using Sopromat.Project;

namespace Sopromat.App.Shafts;

/// <summary>
/// Открытый вал: модель, история изменений (снимки в JSON — вал небольшой), результаты.
/// Все изменения — через <see cref="Edit"/>: отмена, пересчёт, откат при ошибке.
/// </summary>
public sealed class ShaftDocument
{
    private readonly List<string> _undo = new(), _redo = new();
    private string _current;

    public ShaftDocument(Shaft? shaft = null)
    {
        Shaft = shaft ?? Empty();
        _current = ShaftFile.Serialize(Shaft);
        Recalculate();
    }

    public Shaft Shaft { get; private set; }
    public string? FilePath { get; private set; }
    public bool IsDirty { get; private set; }
    public ShaftResult? Result { get; private set; }
    /// <summary>Почему расчёт не выполнен.</summary>
    public string? Error { get; private set; }

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public string Title => (FilePath is null ? "Новый вал" : Path.GetFileName(FilePath)) + (IsDirty ? " *" : "");

    public event Action? Changed;
    public event Action<string>? Failed;

    public void Edit(Action<Shaft> change)
    {
        try { change(Shaft); }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IndexOutOfRangeException)
        {
            Shaft = ShaftFile.Deserialize(_current);
            Failed?.Invoke("Изменение не выполнено: " + ex.Message);
            Recalculate();
            Changed?.Invoke();
            return;
        }
        string json = ShaftFile.Serialize(Shaft);
        if (json == _current) return;
        _undo.Add(_current);
        _redo.Clear();
        _current = json;
        IsDirty = true;
        Recalculate();
        Changed?.Invoke();
    }

    public void Undo() => Step(_undo, _redo);
    public void Redo() => Step(_redo, _undo);

    private void Step(List<string> from, List<string> to)
    {
        if (from.Count == 0) return;
        to.Add(_current);
        _current = from[^1];
        from.RemoveAt(from.Count - 1);
        Shaft = ShaftFile.Deserialize(_current);
        IsDirty = true;
        Recalculate();
        Changed?.Invoke();
    }

    public void Replace(Shaft shaft, string? path)
    {
        Shaft = shaft;
        FilePath = path;
        IsDirty = false;
        _undo.Clear(); _redo.Clear();
        _current = ShaftFile.Serialize(shaft);
        Recalculate();
        Changed?.Invoke();
    }

    public void Open(string path) => Replace(ShaftFile.Load(path), Path.GetFullPath(path));

    public void Save(string path)
    {
        ShaftFile.Save(Shaft, path);
        FilePath = path;
        IsDirty = false;
        Changed?.Invoke();
    }

    private void Recalculate()
    {
        Result = null;
        Error = null;
        try { Result = ShaftAnalysis.Run(Shaft); }
        catch (ModelValidationException ex) { Error = string.Join(" ", ex.Errors); }
        catch (MechanismException ex) { Error = ex.Message; }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or KeyNotFoundException or IndexOutOfRangeException)
        {
            Error = "Внутренняя ошибка расчёта (сообщите разработчику): " + ex.Message;
        }
    }

    /// <summary>Новый вал: одна ступень ⌀40 × 200 мм на двух опорах, сталь 45.</summary>
    public static Shaft Empty()
    {
        const double mm = 1e-3;
        return new Shaft
        {
            Material = Core.Catalogs.Catalog.Materials.First(m => m.Name.StartsWith("Сталь 45")).Clone(),
            Steps = { new ShaftStep(200 * mm, 40 * mm) { ChamferLeft = 1 * mm, ChamferRight = 1 * mm } },
            Bearings = { new ShaftBearing { X = 20 * mm, Axial = true }, new ShaftBearing { X = 180 * mm } },
        };
    }
}
