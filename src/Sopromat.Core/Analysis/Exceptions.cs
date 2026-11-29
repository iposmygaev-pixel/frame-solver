namespace Sopromat.Core.Analysis;

/// <summary>Ошибки в исходных данных модели. Сообщения адресованы пользователю.</summary>
public sealed class ModelValidationException : Exception
{
    public ModelValidationException(IReadOnlyList<string> errors)
        : base("Ошибки в расчётной схеме:\n" + string.Join("\n", errors.Select(e => " • " + e)))
    {
        Errors = errors;
    }

    public IReadOnlyList<string> Errors { get; }
}

/// <summary>Система геометрически изменяема (механизм): решение невозможно.</summary>
public sealed class MechanismException : Exception
{
    public MechanismException(int nodeId, string direction)
        : base($"Система геометрически изменяема: не закреплено {direction} узла {nodeId}. " +
               "Проверьте опоры и шарниры.")
    {
        NodeId = nodeId; Direction = direction;
    }

    /// <summary>Изменяемость, найденная не по конкретному узлу (по невязке равновесия).</summary>
    public MechanismException(string message) : base(message) { Direction = ""; }

    /// <summary>Узел, по которому найдена изменяемость (0 — не определён).</summary>
    public int NodeId { get; }
    public string Direction { get; }
}
