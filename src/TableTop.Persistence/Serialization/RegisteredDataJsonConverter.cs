using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TableTop.Persistence.Serialization;

/// <summary>
/// Serializes registered game-specific data using a stable type identifier.
/// </summary>
internal sealed class RegisteredDataJsonConverter<TBase>
    : JsonConverter<TBase>
    where TBase : class
{
    private readonly Func<Type, string?> _getTypeId;
    private readonly Func<string, Type?> _getType;

    public RegisteredDataJsonConverter(Func<Type, string?> getTypeId, Func<string, Type?> getType)
    {
        _getTypeId = getTypeId ?? throw new ArgumentNullException(nameof(getTypeId));

        _getType = getType ?? throw new ArgumentNullException(nameof(getType));
    }

    public override TBase Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);

        var root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("Registered data must be a JSON object.");
        }


        JsonElement typeElement = default;
        JsonElement dataElement = default;

        var hasType = false;
        var hasData = false;

        foreach (var property in root.EnumerateObject())
        {
            switch (property.Name)
            {
                case "type":
                    if (hasType)
                    {
                        throw new JsonException("Registered data contains duplicate type properties.");
                    }

                    hasType = true;
                    typeElement = property.Value;
                    break;

                case "data":
                    if (hasData)
                    {
                        throw new JsonException("Registered data contains duplicate data properties.");
                    }

                    hasData = true;
                    dataElement = property.Value;
                    break;

                default:
                    throw new JsonException($"Unexpected registered data property '{property.Name}'.");
            }
        }

        if (!hasType || typeElement.ValueKind != JsonValueKind.String)
        {
            throw new JsonException("Registered data is missing its type identifier.");
        }

        if (!hasData || dataElement.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("Registered data is missing its object payload.");
        }

        var typeId = typeElement.GetString();

        if (string.IsNullOrWhiteSpace(typeId))
        {
            throw new JsonException("Registered data has an invalid type identifier.");
        }


        var concreteType = _getType(typeId);

        if (concreteType is null)
        {
            throw new JsonException($"The data type '{typeId}' is not registered.");
        }

        if (!typeToConvert.IsAssignableFrom(concreteType))
        {
            throw new JsonException($"Registered type '{typeId}' is not compatible with '{typeToConvert.FullName}'.");
        }

        try
        {
            var value = JsonSerializer.Deserialize(dataElement.GetRawText(), concreteType, options);

            if (value is not TBase result)
            {
                throw new JsonException($"Could not deserialize registered data type '{typeId}'.");
            }

            return result;
        }
        catch (JsonException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new JsonException($"Failed to deserialize registered data type '{typeId}'.", exception);
        }
    }

    public override void Write(Utf8JsonWriter writer, TBase value, JsonSerializerOptions options)
    {
        if (value is null)
        {
            throw new JsonException("Registered data cannot be null.");
        }

        var concreteType = value.GetType();
        var typeId = _getTypeId(concreteType);

        if (string.IsNullOrWhiteSpace(typeId))
        {
            throw new JsonException($"The data type '{concreteType.FullName}' is not registered.");
        }

        writer.WriteStartObject();

        writer.WriteString("type", typeId);

        writer.WritePropertyName("data");

        JsonSerializer.Serialize(writer, value, concreteType, options);

        writer.WriteEndObject();
    }
}
