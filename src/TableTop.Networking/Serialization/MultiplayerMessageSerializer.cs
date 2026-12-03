using System;
using System.Buffers;
using System.Text.Json;
using System.Text.Json.Serialization;
using TableTop.Networking.Protocol;
using TableTop.Persistence.Serialization;

namespace TableTop.Networking.Serialization;

public sealed class MultiplayerMessageSerializer
{
    private readonly MessageTypeRegistry _registry;

    private readonly JsonSerializerOptions _options;

    public int MaximumMessageSizeBytes { get; }

    public MultiplayerMessageSerializer(
        MessageTypeRegistry messageRegistry,
        GameDataTypeRegistry gameDataRegistry,
        int maximumMessageSizeBytes =
            MultiplayerProtocol.DefaultMaximumMessageSizeBytes)
    {
        _registry = messageRegistry
            ?? throw new ArgumentNullException(nameof(messageRegistry));

        if (gameDataRegistry is null)
            throw new ArgumentNullException(nameof(gameDataRegistry));

        if (maximumMessageSizeBytes < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumMessageSizeBytes));
        }

        MaximumMessageSizeBytes = maximumMessageSizeBytes;

        _options = GameDataJsonOptions.Configure(
            gameDataRegistry,
            new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = false,

                WriteIndented = false,

                MaxDepth = 64,

                UnmappedMemberHandling =
                    JsonUnmappedMemberHandling.Disallow
            });

        _registry.Freeze();
    }

    public byte[] Serialize(object message)
    {
        if (message is null)
            throw new ArgumentNullException(nameof(message));

        var type = message.GetType();

        if (!_registry.TryGetMessageTypeId(type, out var messageType))
        {
            throw new InvalidOperationException($"Message type '{type.Name}' is not registered.");
        }

        var buffer = new ArrayBufferWriter<byte>();

        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();

            writer.WriteNumber("ProtocolVersion", MultiplayerProtocol.Version);

            writer.WriteString("MessageType", messageType);

            writer.WritePropertyName("Payload");

            JsonSerializer.Serialize(writer, message, type, _options);

            writer.WriteEndObject();

            writer.Flush();
        }

        if (buffer.WrittenCount
            > MaximumMessageSizeBytes)
        {
            throw new JsonException("The serialized message exceeds the maximum size.");
        }

        return buffer.WrittenSpan.ToArray();
    }

    public object Deserialize(ReadOnlyMemory<byte> message)
    {
        if (message.IsEmpty)
        {
            throw new JsonException("The message is empty.");
        }

        if (message.Length > MaximumMessageSizeBytes)
        {
            throw new JsonException("The message exceeds the maximum size.");
        }

        using var document = JsonDocument.Parse(
            message,
            new JsonDocumentOptions
            {
                MaxDepth = 64,

                AllowTrailingCommas = false,

                CommentHandling =
                    JsonCommentHandling.Disallow
            });

        var root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("The message envelope must be an object.");
        }

        var versionFound = false;
        var messageTypeFound = false;
        var payloadFound = false;

        var protocolVersion = 0;

        string? messageType = null;

        JsonElement payload = default;

        foreach (var property in root.EnumerateObject())
        {
            switch (property.Name)
            {
                case "ProtocolVersion":

                    if (versionFound)
                    {
                        throw new JsonException("Duplicate protocol version.");
                    }

                    versionFound = true;

                    if (property.Value.ValueKind
                            != JsonValueKind.Number
                        || !property.Value.TryGetInt32(
                            out protocolVersion))
                    {
                        throw new JsonException("The protocol version is invalid.");
                    }

                    break;

                case "MessageType":

                    if (messageTypeFound)
                    {
                        throw new JsonException("Duplicate message type.");
                    }

                    messageTypeFound = true;

                    if (property.Value.ValueKind
                        != JsonValueKind.String)
                    {
                        throw new JsonException("The message type is invalid.");
                    }

                    messageType = property.Value.GetString();

                    break;

                case "Payload":

                    if (payloadFound)
                    {
                        throw new JsonException("Duplicate message payload.");
                    }

                    payloadFound = true;

                    payload = property.Value;

                    break;

                default:

                    throw new JsonException($"Unknown envelope property '{property.Name}'.");
            }
        }

        if (!versionFound
            || !messageTypeFound
            || !payloadFound)
        {
            throw new JsonException("The message envelope is incomplete.");
        }

        if (protocolVersion
            != MultiplayerProtocol.Version)
        {
            throw new JsonException($"Unsupported protocol version '{protocolVersion}'.");
        }

        if (string.IsNullOrWhiteSpace(messageType))
        {
            throw new JsonException("A message type is required.");
        }

        if (!_registry.TryGetMessageType(messageType!, out var type) || type is null)
        {
            throw new JsonException($"Unknown message type '{messageType}'.");
        }

        if (payload.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("The message payload must be an object.");
        }

        object? result;

        try
        {
            result = JsonSerializer.Deserialize(payload.GetRawText(), type, _options);
        }
        catch (Exception exception)
            when (exception is ArgumentException
                || exception is InvalidOperationException)
        {
            throw new JsonException($"Invalid payload for message '{messageType}'.", exception);
        }

        return result
            ?? throw new JsonException("The message payload deserialized to null.");
    }

    public T Deserialize<T>(ReadOnlyMemory<byte> message)
        where T : class
    {
        var result = Deserialize(message);

        if (result is not T typedResult)
        {
            throw new JsonException($"Expected message type '{typeof(T).Name}', " + $"but received '{result.GetType().Name}'.");
        }

        return typedResult;
    }
}
