using System;
using TableTop.Core.Actions;
using TableTop.Core.Identifiers;

namespace SimpleRace.Actions;

public sealed record DiceRolledActionData : GameActionData
{
    public const string Type = "simplerace.dice-rolled";

    public int DiceResult { get; }

    public DiceRolledActionData(
        PlayerId? actorPlayerId,
        int diceResult)
        : base(Type, 1, actorPlayerId)
    {
        if (!actorPlayerId.HasValue)
        {
            throw new ArgumentNullException(
                nameof(actorPlayerId));
        }

        if (diceResult is < 1
            or > SimpleRaceConfiguration.DiceSides)
        {
            throw new ArgumentOutOfRangeException(
                nameof(diceResult));
        }

        DiceResult = diceResult;
    }
}