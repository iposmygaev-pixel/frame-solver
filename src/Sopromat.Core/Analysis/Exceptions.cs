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

    public int NodeId { get; }
    public string Direction { get; }
}
