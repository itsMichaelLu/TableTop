using System;
using System.Text.Json;
using TableTop.Core.Actions;
using TableTop.Core.Snapshots;

namespace TableTop.Persistence.Serialization;

/// <summary>
/// Configures JSON serialization for registered game-specific data.
/// </summary>
public static class GameDataJsonOptions
{
    public static JsonSerializerOptions Configure(GameDataTypeRegistry registry, JsonSerializerOptions? options = null)
    {
        if (registry is null)
        {
            throw new ArgumentNullException(nameof(registry));
        }

        options ??= new JsonSerializerOptions();

        options.Converters.Add(new RegisteredDataJsonConverter<GameSnapshotData>(type =>
                    registry.TryGetSnapshotDataId(type, out var id) ? id
                        : null, id =>
                    registry.TryGetSnapshotDataType(id, out var type) ? type
                        : null));

        options.Converters.Add(new RegisteredDataJsonConverter<GameActionData>(type =>
                    registry.TryGetActionDataId(type, out var id) ? id
                        : null, id =>
                    registry.TryGetActionDataType(id, out var type) ? type
                        : null));

        options.Converters.Add(new RegisteredDataJsonConverter<GamePhaseSnapshotData>(type =>
                    registry.TryGetPhaseDataId(type, out var id) ? id
                        : null, id =>
                    registry.TryGetPhaseDataType(id, out var type) ? type
                        : null));

        return options;
    }
}
