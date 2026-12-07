using System;
using TableTop.Core.Actions;
using TableTop.Core.Identifiers;

namespace SimpleRace.Actions;

public sealed class DiceRolledAction : GameAction
{
    public override bool CanBeRequested => false;

    public int DiceResult { get; }

    public DiceRolledAction(
        PlayerId actorPlayerId,
        int diceResult)
        : base(actorPlayerId)
    {
        if (diceResult is < 1
            or > SimpleRaceConfiguration.DiceSides)
        {
            throw new ArgumentOutOfRangeException(
                nameof(diceResult));
        }

        DiceResult = diceResult;
    }

    public override GameActionData ToData()
    {
        return new DiceRolledActionData(
            ActorPlayerId,
            DiceResult);
    }
}
