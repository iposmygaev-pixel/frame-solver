using System.Text.Json;
using Sopromat.Core.Model;

namespace Sopromat.Project;

/// <summary>
/// История изменений модели для отмены и повтора. Хранит не копии всей модели, а только изменившиеся объекты:
/// модель раскладывается на записи «ключ → JSON объекта» (каждый узел, стержень, сечение, материал, опора,
/// загружение со своими нагрузками, сочетание, параметры проверки, система единиц, а также порядок объектов в списках).
/// Шаг истории — список изменившихся записей (было / стало). Перенос одного узла занимает сотни байт,
/// а не размер всей модели.
/// </summary>
public sealed class ModelHistory
{
    private readonly record struct Change(string Key, string? Before, string? After);

    private Dictionary<string, string> _state;
    private readonly List<Change[]> _undo = new();
    private readonly List<Change[]> _redo = new();

    public ModelHistory(StructuralModel model, int limit = 500)
    {
        Limit = limit;
        _state = Capture(model);
    }

    /// <summary>Наибольшее число шагов отмены.</summary>
    public int Limit { get; }
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public int UndoCount => _undo.Count;

    /// <summary>Объём, занимаемый шагами истории (символов JSON) — для диагностики.</summary>
    public long StoredChars => _undo.Concat(_redo).SelectMany(s => s)
        .Sum(c => (long)(c.Before?.Length ?? 0) + (c.After?.Length ?? 0) + c.Key.Length);

    /// <summary>Начать историю заново с данной модели.</summary>
    public void Reset(StructuralModel model)
    {
        _state = Capture(model);
        _undo.Clear();
        _redo.Clear();
    }

    /// <summary>
    /// Зафиксировать изменение: сравнить модель с последним сохранённым состоянием.
    /// Возвращает false, если модель не изменилась (шаг не создаётся).
    /// </summary>
    public bool Commit(StructuralModel model)
    {
        var now = Capture(model);
        var changes = Diff(_state, now);
        if (changes.Length == 0) return false;
        _undo.Add(changes);
        if (_undo.Count > Limit) _undo.RemoveAt(0);
        _redo.Clear();
        _state = now;
        return true;
    }

    /// <summary>Модель в последнем зафиксированном состоянии (для отката неудачного изменения).</summary>
    public StructuralModel Current() => Build(_state);

    public StructuralModel Undo()
    {
        if (!CanUndo) throw new InvalidOperationException("Нечего отменять.");
        var step = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        foreach (var c in step) Set(c.Key, c.Before);
        _redo.Add(step);
        return Build(_state);
    }

    public StructuralModel Redo()
    {
        if (!CanRedo) throw new InvalidOperationException("Нечего повторять.");
        var step = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        foreach (var c in step) Set(c.Key, c.After);
        _undo.Add(step);
        return Build(_state);
    }

    private void Set(string key, string? value)
    {
        if (value is null) _state.Remove(key);
        else _state[key] = value;
    }

    private static Change[] Diff(Dictionary<string, string> before, Dictionary<string, string> after)
    {
        var list = new List<Change>();
        foreach (var (key, value) in after)
            if (!before.TryGetValue(key, out var old) || old != value) list.Add(new Change(key, old, value));
        foreach (var (key, value) in before)
            if (!after.ContainsKey(key)) list.Add(new Change(key, value, null));
        return list.ToArray();
    }

    // ---------- Разложение модели на записи и сборка обратно ----------

    private const string Order = "order:";

    private static Dictionary<string, string> Capture(StructuralModel m)
    {
        var state = new Dictionary<string, string>();
        Add(state, "N", m.Nodes, x => x.Id);
        Add(state, "M", m.Materials, x => x.Id);
        Add(state, "S", m.Sections, x => x.Id);
        Add(state, "B", m.Bars, x => x.Id);
        Add(state, "P", m.Supports, x => x.NodeId);
        Add(state, "C", m.LoadCases, x => x.Id);
        Add(state, "K", m.Combinations, x => x.Id);
        state["D"] = JsonSerializer.Serialize(m.Design, ProjectFile.Options);
        state["U"] = JsonSerializer.Serialize(m.Units, ProjectFile.Options);
        return state;
    }

    /// <summary>Записи коллекции и её порядок. Повтор номера (ошибочная модель) не теряет объект: ключ получает суффикс.</summary>
    private static void Add<T>(Dictionary<string, string> state, string prefix, List<T> items, Func<T, int> id)
    {
        var keys = new List<string>(items.Count);
        foreach (var item in items)
        {
            string key = $"{prefix}:{id(item)}";
            for (int k = 1; state.ContainsKey(key); k++) key = $"{prefix}:{id(item)}#{k}";
            state[key] = JsonSerializer.Serialize(item, ProjectFile.Options);
            keys.Add(key);
        }
        state[Order + prefix] = string.Join("|", keys);
    }

    private static StructuralModel Build(Dictionary<string, string> state) => new()
    {
        Nodes = Read<Node>(state, "N"),
        Materials = Read<Material>(state, "M"),
        Sections = Read<Section>(state, "S"),
        Bars = Read<Bar>(state, "B"),
        Supports = Read<Support>(state, "P"),
        LoadCases = Read<LoadCase>(state, "C"),
        Combinations = Read<LoadCombination>(state, "K"),
        Design = JsonSerializer.Deserialize<DesignOptions>(state["D"], ProjectFile.Options)!,
        Units = JsonSerializer.Deserialize<UnitPreset>(state["U"], ProjectFile.Options),
    };

    private static List<T> Read<T>(Dictionary<string, string> state, string prefix)
    {
        var order = state.GetValueOrDefault(Order + prefix, "");
        if (order.Length == 0) return new List<T>();
        return order.Split('|').Select(k => JsonSerializer.Deserialize<T>(state[k], ProjectFile.Options)!).ToList();
    }
}
