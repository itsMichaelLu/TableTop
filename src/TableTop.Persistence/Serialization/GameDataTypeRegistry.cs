using System;
using TableTop.Core.Actions;
using TableTop.Core.Snapshots;

namespace TableTop.Persistence.Serialization;

/// <summary>
/// Explicitly registers game-specific data types used during serialization.
///
/// Type identifiers are stable identifiers stored in save files.
/// Runtime type names and arbitrary type loading are never used.
/// </summary>
public sealed class GameDataTypeRegistry
{
    private readonly RegisteredTypeMap<GameSnapshotData> _snapshotTypes = new();
    private readonly RegisteredTypeMap<GameActionData> _actionTypes = new();
    private readonly RegisteredTypeMap<GamePhaseSnapshotData> _phaseTypes = new();

    public void RegisterSnapshotData<T>(string typeId) where T : GameSnapshotData
    {
        _snapshotTypes.Register<T>(typeId);
    }

    public bool TryGetSnapshotDataType(string typeId, out Type? type)
    {
        return _snapshotTypes.TryGetType(typeId, out type);
    }

    public bool TryGetSnapshotDataId(Type type, out string? typeId)
    {
        return _snapshotTypes.TryGetId(type, out typeId);
    }

    public void RegisterActionData<T>(string typeId) where T : GameActionData
    {
        _actionTypes.Register<T>(typeId);
    }

    public bool TryGetActionDataType(string typeId, out Type? type)
    {
        return _actionTypes.TryGetType(typeId, out type);
    }

    public bool TryGetActionDataId(Type type, out string? typeId)
    {
        return _actionTypes.TryGetId(type, out typeId);
    }

    public void RegisterPhaseData<T>(string typeId) where T : GamePhaseSnapshotData
    {
        _phaseTypes.Register<T>(typeId);
    }

    public bool TryGetPhaseDataType(string typeId, out Type? type)
    {
        return _phaseTypes.TryGetType(typeId, out type);
    }

    public bool TryGetPhaseDataId(Type type, out string? typeId)
    {
        return _phaseTypes.TryGetId(type, out typeId);
    }
}
