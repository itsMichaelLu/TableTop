using TableTop.Core.Actions;
using TableTop.Core.Identifiers;

namespace TicTacToe.Actions;

public sealed class PlaceMarkAction : GameAction
{
    public PositionId PositionId { get; }

    public PlaceMarkAction(
        PlayerId actorPlayerId,
        PositionId positionId)
        : base(actorPlayerId)
    {
        PositionId = positionId;
    }

    public override GameActionData ToData()
    {
        return new PlaceMarkActionData(
            ActorPlayerId!.Value,
            PositionId);
    }
}