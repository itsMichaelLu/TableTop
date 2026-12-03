using TableTop.Core.Actions;
using TableTop.Core.Identifiers;

namespace ChineseCheckers.Actions;

public sealed class PassTurnAction : GameAction
{
    public PassTurnAction(PlayerId actorPlayerId)
        : base(actorPlayerId)
    {
    }

    public override GameActionData ToData()
    {
        return new PassTurnActionData(ActorPlayerId);
    }
}
