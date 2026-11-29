using Sopromat.Core.Analysis;
using Sopromat.Core.Reducers;
using Sopromat.Project;

namespace Sopromat.App.Reducers;

/// <summary>Открытый редуктор: модель, история (снимки JSON), результат. Все изменения — через <see cref="Edit"/>.</summary>
public sealed class ReducerDocument
{
    private readonly List<string> _undo = new(), _redo = new();
    private string _current;

    public ReducerDocument(Reducer? reducer = null)
    {
        Reducer = reducer ?? ReducerAnalysis.Example(1);
        _current = ReducerFile.Serialize(Reducer);
        Recalculate();
    }

    public Reducer Reducer { get; private set; }
    public string? FilePath { get; private set; }
    public bool IsDirty { get; private set; }
    public ReducerResult? Result { get; private set; }
    public string? Error { get; private set; }
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public string Title => (FilePath is null ? "Новый редуктор" : Path.GetFileName(FilePath)) + (IsDirty ? " *" : "");

    public event Action? Changed;
    public event Action<string>? Failed;

    public void Edit(Action<Reducer> change)
    {
        try { change(Reducer); }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IndexOutOfRangeException or ModelValidationException)
        {
            Reducer = ReducerFile.Deserialize(_current);
            Failed?.Invoke("Изменение не выполнено: " + ex.Message);
            Recalculate();
            Changed?.Invoke();
            return;
        }
        string json = ReducerFile.Serialize(Reducer);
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
        Reducer = ReducerFile.Deserialize(_current);
        IsDirty = true;
        Recalculate();
        Changed?.Invoke();
    }

    public void Replace(Reducer r, string? path)
    {
        Reducer = r;
        FilePath = path;
        IsDirty = false;
        _undo.Clear(); _redo.Clear();
        _current = ReducerFile.Serialize(r);
        Recalculate();
        Changed?.Invoke();
    }

    public void Save(string path)
    {
        ReducerFile.Save(Reducer, path);
        FilePath = path;
        IsDirty = false;
        Changed?.Invoke();
    }

    private void Recalculate()
    {
        Result = null; Error = null;
        try { Result = ReducerAnalysis.Run(Reducer); }
        catch (ModelValidationException ex) { Error = string.Join(" ", ex.Errors); }
        catch (ArgumentException ex) { Error = ex.Message; }
        catch (InvalidOperationException ex) { Error = ex.Message; }   // на всякий случай: расчёт не должен ронять окно
    }
}
