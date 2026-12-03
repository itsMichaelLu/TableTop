using TableTop.Core.Actions;
using TableTop.Core.Identifiers;

namespace SimpleRace.Actions;

public sealed class RollDiceAction : GameAction
{
    public override bool RequiresResolution => true;

    public RollDiceAction(PlayerId actorPlayerId)
        : base(actorPlayerId)
    {
    }

    public override GameActionData ToData()
    {
        return new RollDiceActionData(ActorPlayerId);
    }

    public override bool MatchesResolvedData(
        GameActionData resolvedData)
    {
        return resolvedData is DiceRolledActionData rolled
            && rolled.ActorPlayerId == ActorPlayerId
            && rolled.Version == 1
            && rolled.DiceResult is >= 1
                and <= SimpleRaceConfiguration.DiceSides;
    }
}