using System.Collections.Concurrent;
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
/// Малые модели считаются сразу; большие — в фоне на копии модели, интерфейс не блокируется,
/// устаревший результат (если модель успели изменить) отбрасывается.
/// </summary>
public sealed class EditorDocument
{
    private readonly ModelHistory _history;
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private int _calcVersion;
    private ConcurrentDictionary<LoadCaseResult, IReadOnlyList<BarSummary>> _summaries = new();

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
    /// <summary>Система изменяема: узел, где не хватает связи (подсвечивается на схеме), иначе null.</summary>
    public int? MechanismNode { get; private set; }
    /// <summary>Расчёт не выполнен из-за изменяемости системы.</summary>
    public bool IsMechanism => MechanismNode is not null;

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
        _history = new ModelHistory(Model);
        Index = new ModelIndex(Model);
        Recalculate();
    }

    public bool CanUndo => _history.CanUndo;
    public bool CanRedo => _history.CanRedo;

    /// <summary>Идёт фоновый расчёт; результаты появятся по его завершении (событие <see cref="Changed"/>).</summary>
    public bool IsCalculating { get; private set; }

    /// <summary>С какого числа степеней свободы считать в фоне (меньшие модели считаются за миллисекунды).</summary>
    public int BackgroundThresholdDof { get; set; } = 1500;

    /// <summary>
    /// Устойчивость — в фоне (по умолчанию). Тесты интерфейса выключают это: иначе фоновый результат приходит в
    /// случайный момент и перестраивает дерево и «Подробности» посреди проверки (под нагрузкой тесты «моргали»).
    /// </summary>
    public bool BackgroundStability { get; set; } = DefaultBackgroundStability;
    internal static bool DefaultBackgroundStability = true;

    /// <summary>Сводки по стержням для результата загружения (считаются один раз и кэшируются).</summary>
    public IReadOnlyList<BarSummary> SummaryFor(LoadCaseResult result) => _summaries.GetOrAdd(result, BarSummary.Of);

    public string Title => (FilePath is null ? "Новый проект" : Path.GetFileName(FilePath)) + (IsDirty ? " *" : "");

    public LoadCase? ActiveLoadCase => ActiveKey > 0 ? Model.LoadCases.FirstOrDefault(c => c.Id == ActiveKey) : null;

    public LoadCaseResult? ActiveResult => Result is null ? null
        : ActiveKey > 0 ? Result.LoadCases.FirstOrDefault(c => c.Id == ActiveKey)
        : Result.Combinations.FirstOrDefault(c => c.Id == -ActiveKey);

    /// <summary>Изменение модели с записью в историю и пересчётом.</summary>
    public void Edit(Action<StructuralModel> change)
    {
        try
        {
            change(Model);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or KeyNotFoundException or IndexOutOfRangeException)
        {
            // Изменение не удалось — возвращаем модель в последнее зафиксированное состояние целиком.
            Model = _history.Current();
            Failed?.Invoke("Изменение не выполнено: " + ex.Message);
            AfterModelChange();
            return;
        }
        if (!_history.Commit(Model)) return;   // ничего не изменилось
        IsDirty = true;
        AfterModelChange();
    }

    public void Undo()
    {
        if (!CanUndo) return;
        Model = _history.Undo();
        IsDirty = true;
        AfterModelChange();
    }

    public void Redo()
    {
        if (!CanRedo) return;
        Model = _history.Redo();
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
        if (selection == Selected && SelectionCount == (selection is Selection.NodeSel or Selection.BarSel ? 1 : 0)) return;
        _selNodes.Clear(); _selBars.Clear();
        if (selection is Selection.NodeSel n) _selNodes.Add(n.Id);
        if (selection is Selection.BarSel b) _selBars.Add(b.Id);
        Selected = selection;
        SelectionChanged?.Invoke();
    }

    // ---- Множественное выделение узлов и стержней ----
    private readonly HashSet<int> _selNodes = new();
    private readonly HashSet<int> _selBars = new();

    public IReadOnlyCollection<int> SelectedNodes => _selNodes;
    public IReadOnlyCollection<int> SelectedBars => _selBars;
    public int SelectionCount => _selNodes.Count + _selBars.Count;
    public bool IsNodeSelected(int id) => _selNodes.Contains(id);
    public bool IsBarSelected(int id) => _selBars.Contains(id);

    /// <summary>Выделить группу (рамкой). add — добавить к текущему выделению.</summary>
    public void SelectGroup(IEnumerable<int> nodes, IEnumerable<int> bars, bool add = false)
    {
        if (!add || Selected is Selection.LoadSel) { _selNodes.Clear(); _selBars.Clear(); }
        _selNodes.UnionWith(nodes);
        _selBars.UnionWith(bars);
        UpdateSingle();
        SelectionChanged?.Invoke();
    }

    /// <summary>Добавить объект к выделению или убрать из него (щелчок с Shift).</summary>
    public void Toggle(Selection item)
    {
        if (Selected is Selection.LoadSel) { _selNodes.Clear(); _selBars.Clear(); }
        switch (item)
        {
            case Selection.NodeSel n: if (!_selNodes.Remove(n.Id)) _selNodes.Add(n.Id); break;
            case Selection.BarSel b: if (!_selBars.Remove(b.Id)) _selBars.Add(b.Id); break;
            default: return;
        }
        UpdateSingle();
        SelectionChanged?.Invoke();
    }

    /// <summary>Одиночный объект в <see cref="Selected"/>, если выделен ровно один узел или стержень.</summary>
    private void UpdateSingle() => Selected =
        SelectionCount != 1 ? null
        : _selNodes.Count == 1 ? new Selection.NodeSel(_selNodes.First())
        : new Selection.BarSel(_selBars.First());

    /// <summary>Удаляет выделенный объект.</summary>
    public void DeleteSelected()
    {
        if (SelectionCount > 1)
        {
            var nodes = _selNodes.ToList(); var bars = _selBars.ToList();
            Edit(m => Core.Editing.GroupEditing.DeleteGroup(m, nodes, bars));
            Select(null);
            return;
        }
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
        _history.Reset(model);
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
        int before = SelectionCount;
        _selNodes.RemoveWhere(id => !Index.Nodes.ContainsKey(id));
        _selBars.RemoveWhere(id => !Index.Bars.ContainsKey(id));
        if (Selected is Selection.LoadSel ? !SelectionValid() : SelectionCount != before)
        {
            if (Selected is Selection.LoadSel) Selected = null; else UpdateSingle();
            SelectionChanged?.Invoke();
        }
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

    private sealed record Outcome(
        AnalysisResult? Result,
        IReadOnlyList<BarStrength> Strength,
        string? Error,
        IReadOnlyDictionary<LoadCaseResult, IReadOnlyList<BarSummary>>? Summaries,
        IReadOnlyList<BarBuckling>? Buckling = null,
        int? MechanismNode = null);

    private CancellationTokenSource? _stabilityCancel;

    /// <summary>Устойчивость рамы по загружениям и сочетаниям (считается в фоне после статики).</summary>
    public IReadOnlyList<StabilityResult> Stability { get; private set; } = Array.Empty<StabilityResult>();
    /// <summary>Проверка устойчивости сжатых стержней по гибкости.</summary>
    public IReadOnlyList<BarBuckling> Buckling { get; private set; } = Array.Empty<BarBuckling>();
    private Dictionary<int, BarBuckling>? _bucklingByBar;
    private IReadOnlyList<BarBuckling>? _bucklingSource;

    /// <summary>Проверка устойчивости стержня по номеру или null.</summary>
    public BarBuckling? BucklingOf(int barId)
    {
        if (!ReferenceEquals(_bucklingSource, Buckling))
        {
            _bucklingSource = Buckling;
            _bucklingByBar = Buckling.ToDictionary(b => b.BarId);
        }
        return _bucklingByBar!.GetValueOrDefault(barId);
    }

    /// <summary>Идёт расчёт устойчивости рамы.</summary>
    public bool IsStabilityCalculating { get; private set; }
    /// <summary>Сообщение, если расчёт устойчивости не удался.</summary>
    public string? StabilityError { get; private set; }

    public StabilityResult? ActiveStability => Stability.FirstOrDefault(s =>
        ActiveKey > 0 ? !s.IsCombination && s.Id == ActiveKey : s.IsCombination && s.Id == -ActiveKey);

    private void Recalculate()
    {
        int version = ++_calcVersion;    // результат более раннего расчёта будет отброшен
        _stabilityCancel?.Cancel();
        Stability = Array.Empty<StabilityResult>();
        IsStabilityCalculating = false;
        StabilityError = null;
        Apply(new Outcome(null, Array.Empty<BarStrength>(), null, null));
        IsCalculating = false;
        if (Model.Bars.Count == 0) { Error = "Схема пуста: начертите стержни (инструмент «Стержень», клавиша B)."; return; }
        if (Model.Supports.Count == 0) { Error = "Не заданы опоры (инструмент «Опора», клавиша S)."; return; }

        if (3 * Model.Nodes.Count < BackgroundThresholdDof || _ui is null)
        {
            Apply(Compute(Model, precomputeSummaries: false));
            StartStability(version, Model.Clone());
            return;
        }

        // Большая модель: считаем копию в фоне, интерфейс остаётся отзывчивым.
        IsCalculating = true;
        var snapshot = Model.Clone();
        Task.Run(() => Compute(snapshot, precomputeSummaries: true)).ContinueWith(task =>
        {
            var outcome = task.IsFaulted
                ? new Outcome(null, Array.Empty<BarStrength>(), "Внутренняя ошибка расчёта: " + task.Exception?.GetBaseException().Message, null)
                : task.Result;
            _ui.Post(_ =>
            {
                if (version != _calcVersion) return;   // модель уже изменилась — этот результат устарел
                Apply(outcome);
                IsCalculating = false;
                StartStability(version, snapshot);
                Changed?.Invoke();
            }, null);
        }, TaskScheduler.Default);
    }

    /// <summary>
    /// Устойчивость рамы — всегда в фоне (тяжелее статики): задача на собственные значения для каждого
    /// загружения. Устаревший расчёт отменяется при следующей правке.
    /// </summary>
    private void StartStability(int version, StructuralModel snapshot)
    {
        var result = Result;
        if (result is null) return;
        var cts = _stabilityCancel = new CancellationTokenSource();
        var token = cts.Token;
        IsStabilityCalculating = true;

        (IReadOnlyList<StabilityResult>, IReadOnlyList<BarBuckling>, string?) Work()
        {
            try
            {
                var st = StabilityAnalysis.Run(snapshot, result, token);
                return (st, BucklingCheck.Run(snapshot, result, st), null);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) when (ex is MechanismException or InvalidOperationException or ArgumentException
                                           or KeyNotFoundException or IndexOutOfRangeException)
            {
                return (Array.Empty<StabilityResult>(), BucklingCheck.Run(snapshot, result), "Расчёт устойчивости не выполнен: " + ex.Message);
            }
        }

        void Deliver((IReadOnlyList<StabilityResult> st, IReadOnlyList<BarBuckling> bk, string? error) o)
        {
            if (version != _calcVersion || token.IsCancellationRequested) return;
            Stability = o.st;
            Buckling = o.bk;
            StabilityError = o.error;
            IsStabilityCalculating = false;
            Changed?.Invoke();
        }

        if (_ui is null || !BackgroundStability)
        {
            Deliver(Work());
            return;
        }
        Task.Run(Work, token).ContinueWith(t =>
        {
            if (t.IsCanceled) return;
            var o = t.IsFaulted
                ? ((IReadOnlyList<StabilityResult>)Array.Empty<StabilityResult>(), (IReadOnlyList<BarBuckling>)Array.Empty<BarBuckling>(),
                   "Расчёт устойчивости не выполнен: " + t.Exception?.GetBaseException().Message)
                : t.Result;
            _ui.Post(_ => Deliver(o), null);
        }, TaskScheduler.Default);
    }

    private void Apply(Outcome o)
    {
        Result = o.Result;
        Strength = o.Strength;
        Buckling = o.Buckling ?? Array.Empty<BarBuckling>();
        Error = o.Error;
        MechanismNode = o.MechanismNode;
        _summaries = o.Summaries is null ? new() : new(o.Summaries);
    }

    /// <summary>Расчёт, проверка прочности и (для фонового режима) сводки. Не трогает состояние документа.</summary>
    private static Outcome Compute(StructuralModel model, bool precomputeSummaries)
    {
        try
        {
            var result = StaticAnalysis.Run(model);
            var strength = StrengthCheck.Run(model, result);
            var buckling = BucklingCheck.Run(model, result);
            var summaries = precomputeSummaries ? result.All.ToDictionary(c => c, BarSummary.Of) : null;
            string? error = result.Warnings.Count > 0 ? string.Join(" ", result.Warnings) : null;
            return new Outcome(result, strength, error, summaries, buckling);
        }
        catch (ModelValidationException ex) { return Failure(string.Join(" ", ex.Errors)); }
        catch (MechanismException ex) { return Failure(ex.Message) with { MechanismNode = ex.NodeId }; }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or KeyNotFoundException
                                       or IndexOutOfRangeException or NullReferenceException)
        {
            return Failure("Внутренняя ошибка расчёта (сообщите разработчику): " + ex.Message);
        }

        static Outcome Failure(string message) => new(null, Array.Empty<BarStrength>(), message, null);
    }

    /// <summary>Пустой проект с материалом, сечением и одним загружением.</summary>
    public static StructuralModel DefaultModel()
    {
        var m = new StructuralModel();
        // Машиностроительный проект по умолчанию: мм, Н, Н·м; сталь 45, круг ⌀40 (вал).
        m.Units = UnitPreset.Mechanical;
        m.AddMaterial(Sopromat.Core.Catalogs.Catalog.Materials.First(x => x.Name.StartsWith("Сталь 45")).Clone());
        m.AddSection(Section.Circle(0, 0.04));
        m.AddLoadCase("Загружение 1");
        return m;
    }
}
