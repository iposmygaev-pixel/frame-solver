using Sopromat.Core.Analysis;
using Sopromat.Core.Design;
using Sopromat.Core.Model;
using Sopromat.Core.Results;
using Sopromat.Project;

namespace Sopromat.App.Editor;

/// <summary>Выделенный объект на схеме.</summary>
public abstract record Selection
{
    public sealed record NodeSel(int Id) : Selection;
    public sealed record BarSel(int Id) : Selection;
    /// <summary>Нагрузка: загружение и индекс в его списке.</summary>
    public sealed record LoadSel(int CaseId, int Index) : Selection;
}

/// <summary>
/// Открытый проект: модель, история изменений, результаты расчёта.
/// Все изменения модели идут через <see cref="Edit"/> — это даёт undo/redo и автоматический пересчёт.
/// </summary>
public sealed class EditorDocument
{
    private const int HistoryLimit = 300;
    private readonly List<string> _undo = new();
    private readonly List<string> _redo = new();

    public StructuralModel Model { get; private set; } = DefaultModel();
    /// <summary>Индекс объектов текущей модели; обновляется после каждого изменения.</summary>
    public ModelIndex Index { get; private set; } = null!;
    public string? FilePath { get; private set; }
    public bool IsDirty { get; private set; }

    public AnalysisResult? Result { get; private set; }
    /// <summary>Проверка прочности по огибающей всех загружений и сочетаний.</summary>
    public IReadOnlyList<BarStrength> Strength { get; private set; } = Array.Empty<BarStrength>();
    /// <summary>Сообщение, почему расчёт не выполнен (схема не готова, изменяема и т. п.).</summary>
    public string? Error { get; private set; }

    /// <summary>Отображаемое загружение (id) или сочетание (−id).</summary>
    public int ActiveKey { get; private set; } = 1;
    public Selection? Selected { get; private set; }

    /// <summary>Модель или результаты изменились.</summary>
    public event Action? Changed;
    /// <summary>Сменилось выделение.</summary>
    public event Action? SelectionChanged;
    /// <summary>Модель заменена целиком (новый проект, открытие файла, пример).</summary>
    public event Action? Replaced;
    /// <summary>Изменение отклонено (сообщение для пользователя).</summary>
    public event Action<string>? Failed;

    public EditorDocument()
    {
        Index = new ModelIndex(Model);
        Recalculate();
    }

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    public string Title => (FilePath is null ? "Новый проект" : Path.GetFileName(FilePath)) + (IsDirty ? " *" : "");

    public LoadCase? ActiveLoadCase => ActiveKey > 0 ? Model.LoadCases.FirstOrDefault(c => c.Id == ActiveKey) : null;

    public LoadCaseResult? ActiveResult => Result is null ? null
        : ActiveKey > 0 ? Result.LoadCases.FirstOrDefault(c => c.Id == ActiveKey)
        : Result.Combinations.FirstOrDefault(c => c.Id == -ActiveKey);

    /// <summary>Изменение модели с записью в историю и пересчётом.</summary>
    public void Edit(Action<StructuralModel> change)
    {
        var before = ProjectFile.Serialize(Model);
        try
        {
            change(Model);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or KeyNotFoundException or IndexOutOfRangeException)
        {
            // Изменение не удалось — возвращаем модель в исходное состояние целиком.
            Model = ProjectFile.Deserialize(before);
            Failed?.Invoke("Изменение не выполнено: " + ex.Message);
            AfterModelChange();
            return;
        }
        if (ProjectFile.Serialize(Model) == before) return;
        _undo.Add(before);
        if (_undo.Count > HistoryLimit) _undo.RemoveAt(0);
        _redo.Clear();
        IsDirty = true;
        AfterModelChange();
    }

    public void Undo()
    {
        if (!CanUndo) return;
        _redo.Add(ProjectFile.Serialize(Model));
        Model = ProjectFile.Deserialize(_undo[^1]);
        _undo.RemoveAt(_undo.Count - 1);
        IsDirty = true;
        AfterModelChange();
    }

    public void Redo()
    {
        if (!CanRedo) return;
        _undo.Add(ProjectFile.Serialize(Model));
        Model = ProjectFile.Deserialize(_redo[^1]);
        _redo.RemoveAt(_redo.Count - 1);
        IsDirty = true;
        AfterModelChange();
    }

    public void New() => Replace(DefaultModel(), null);

    public void Open(string path)
    {
        path = Path.GetFullPath(ProjectFile.ResolvePath(path));
        Replace(ProjectFile.Load(path), path);
    }

    public void LoadModel(StructuralModel model) => Replace(model, null);

    public void Save(string path)
    {
        ProjectFile.Save(Model, path);
        FilePath = path;
        IsDirty = false;
        Changed?.Invoke();
    }

    public void SetActive(int key)
    {
        if (key == ActiveKey) return;
        ActiveKey = key;
        Changed?.Invoke();
        if (Selected is Selection.LoadSel) Select(null);
    }

    public void Select(Selection? selection)
    {
        if (selection == Selected) return;
        Selected = selection;
        SelectionChanged?.Invoke();
    }

    /// <summary>Удаляет выделенный объект.</summary>
    public void DeleteSelected()
    {
        switch (Selected)
        {
            case Selection.NodeSel n: Edit(m => Core.Editing.ModelEditing.DeleteNode(m, n.Id)); break;
            case Selection.BarSel b: Edit(m => Core.Editing.ModelEditing.DeleteBar(m, b.Id)); break;
            case Selection.LoadSel l:
                Edit(m =>
                {
                    var lc = m.LoadCases.FirstOrDefault(c => c.Id == l.CaseId);
                    if (lc is not null && l.Index < lc.Loads.Count) lc.Loads.RemoveAt(l.Index);
                });
                break;
        }
        Select(null);
    }

    private void Replace(StructuralModel model, string? path)
    {
        Model = model;
        FilePath = path;
        IsDirty = false;
        _undo.Clear(); _redo.Clear();
        ActiveKey = model.LoadCases.FirstOrDefault()?.Id ?? 0;
        AfterModelChange();
        Replaced?.Invoke();
    }

    private void AfterModelChange()
    {
        Index = new ModelIndex(Model);
        if (ActiveKey > 0 && Model.LoadCases.All(c => c.Id != ActiveKey) ||
            ActiveKey < 0 && Model.Combinations.All(c => c.Id != -ActiveKey))
            ActiveKey = Model.LoadCases.FirstOrDefault()?.Id ?? 0;
        if (!SelectionValid()) { Selected = null; SelectionChanged?.Invoke(); }
        Recalculate();
        Changed?.Invoke();
    }

    private bool SelectionValid() => Selected switch
    {
        Selection.NodeSel n => Model.Nodes.Any(x => x.Id == n.Id),
        Selection.BarSel b => Model.Bars.Any(x => x.Id == b.Id),
        Selection.LoadSel l => Model.LoadCases.FirstOrDefault(c => c.Id == l.CaseId)?.Loads.Count > l.Index,
        _ => true,
    };

    private void Recalculate()
    {
        Result = null;
        Strength = Array.Empty<BarStrength>();
        Error = null;
        if (Model.Bars.Count == 0) { Error = "Схема пуста: начертите стержни (инструмент «Стержень», клавиша B)."; return; }
        if (Model.Supports.Count == 0) { Error = "Не заданы опоры (инструмент «Опора», клавиша S)."; return; }
        try
        {
            Result = StaticAnalysis.Run(Model);
            Strength = StrengthCheck.Run(Model, Result);
            if (Result.Warnings.Count > 0) Error = string.Join(" ", Result.Warnings);
        }
        catch (ModelValidationException ex) { Error = string.Join(" ", ex.Errors); }
        catch (MechanismException ex) { Error = ex.Message; }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or KeyNotFoundException
                                       or IndexOutOfRangeException or NullReferenceException)
        {
            Result = null;
            Strength = Array.Empty<BarStrength>();
            Error = "Внутренняя ошибка расчёта (сообщите разработчику): " + ex.Message;
        }
    }

    /// <summary>Пустой проект с материалом, сечением и одним загружением.</summary>
    public static StructuralModel DefaultModel()
    {
        var m = new StructuralModel();
        m.AddMaterial(Material.Steel());
        m.AddSection(Section.RectangularTube(0, 0.06, 0.06, 0.004));
        m.AddLoadCase("Загружение 1");
        return m;
    }
}
