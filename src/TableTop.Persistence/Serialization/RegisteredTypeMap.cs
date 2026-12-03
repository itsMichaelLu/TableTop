using System;
using System.Collections.Generic;

namespace TableTop.Persistence.Serialization;

internal sealed class RegisteredTypeMap<TBase>
{
    private readonly Dictionary<string, Type> _typesById = new(StringComparer.Ordinal);
    private readonly Dictionary<Type, string> _idsByType = new();

    public void Register<T>(string typeId) where T : TBase
    {
        var type = typeof(T);
        var expectedBaseType = typeof(TBase);

        if (string.IsNullOrWhiteSpace(typeId))
        {
            throw new ArgumentException("A type identifier is required.", nameof(typeId));
        }

        if (type is null)
        {
            throw new ArgumentNullException(nameof(type));
        }

        if (type.IsAbstract || type.IsInterface || type.ContainsGenericParameters)
        {
            throw new ArgumentException($"Registered type '{type.FullName}' must be a concrete, closed type.", nameof(type));
        }

        if (!expectedBaseType.IsAssignableFrom(type))
        {
            throw new ArgumentException($"Type '{type.FullName}' must derive from '{expectedBaseType.FullName}'.", nameof(type));
        }

        if (_typesById.ContainsKey(typeId))
        {
            throw new InvalidOperationException($"A data type is already registered with identifier '{typeId}'.");
        }

        if (_idsByType.ContainsKey(type))
        {
            throw new InvalidOperationException($"The data type '{type.FullName}' is already registered.");
        }

        _typesById.Add(typeId, type);
        _idsByType.Add(type, typeId);
    }
    public bool TryGetType(string typeId, out Type? type)
    {
        return _typesById.TryGetValue(typeId, out type);
    }

    public bool TryGetId(Type type, out string? typeId)
    {
        return _idsByType.TryGetValue(type, out typeId);
    }
}
