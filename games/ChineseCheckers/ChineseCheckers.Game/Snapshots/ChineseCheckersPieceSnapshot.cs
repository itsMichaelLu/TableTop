using TableTop.Core.Identifiers;

namespace ChineseCheckers.Snapshots;

public readonly record struct ChineseCheckersPieceSnapshot(
    GameObjectId Id,
    PlayerId OwnerPlayerId,
    PositionId PositionId);
