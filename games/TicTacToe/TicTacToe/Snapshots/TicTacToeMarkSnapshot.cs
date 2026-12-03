using TableTop.Core.Identifiers;

namespace TicTacToe.Snapshots;

public readonly record struct TicTacToeMarkSnapshot(
    GameObjectId Id,
    PlayerId OwnerPlayerId,
    MarkSymbol Symbol,
    PositionId PositionId);
