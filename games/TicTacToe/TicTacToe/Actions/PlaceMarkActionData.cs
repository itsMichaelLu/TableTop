using TableTop.Core.Actions;
using TableTop.Core.Identifiers;

namespace TicTacToe.Actions;

public sealed record PlaceMarkActionData : GameActionData
{
    public const string Type = "tictactoe.place-mark";

    public PositionId PositionId { get; }

    public PlaceMarkActionData(
        PlayerId? actorPlayerId,
        PositionId positionId)
        : base(Type, 1, actorPlayerId)
    {
        PositionId = positionId;
    }
}