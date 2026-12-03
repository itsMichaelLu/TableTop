using System;
using System.Collections.Generic;

namespace TableTop.Networking.Protocol;

public sealed class MessageTypeRegistry
{
    private readonly Dictionary<string, Type>
        _typesById = new(StringComparer.Ordinal);

    private readonly Dictionary<Type, string>
        _idsByType = new();

    private bool _isFrozen;

    public void Register<T>(string messageType)
        where T : class
    {
        if (_isFrozen)
        {
            throw new InvalidOperationException("The message registry is frozen.");
        }

        if (string.IsNullOrWhiteSpace(messageType))
        {
            throw new ArgumentException("A message type identifier is required.", nameof(messageType));
        }

        var type = typeof(T);

        if (type.IsAbstract || type.IsInterface)
        {
            throw new ArgumentException("Message types must be concrete classes.");
        }

        if (_typesById.ContainsKey(messageType))
        {
            throw new InvalidOperationException($"Message type '{messageType}' is already registered.");
        }

        if (_idsByType.ContainsKey(type))
        {
            throw new InvalidOperationException($"CLR type '{type.Name}' is already registered.");
        }

        _typesById.Add(messageType, type);
        _idsByType.Add(type, messageType);
    }

    public bool TryGetMessageType(string messageType, out Type? type)
    {
        return _typesById.TryGetValue(messageType, out type);
    }

    public bool TryGetMessageTypeId(Type type, out string? messageType)
    {
        return _idsByType.TryGetValue(type, out messageType);
    }

    public void Freeze()
    {
        _isFrozen = true;
    }
}
