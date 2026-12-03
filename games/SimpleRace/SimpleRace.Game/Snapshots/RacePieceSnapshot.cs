using TableTop.Core.Identifiers;

namespace SimpleRace.Snapshots;

public readonly record struct RacePieceSnapshot(
    GameObjectId Id,
    PlayerId OwnerPlayerId,
    PositionId PositionId);