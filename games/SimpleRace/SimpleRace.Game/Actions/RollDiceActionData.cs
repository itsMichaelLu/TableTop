using System;
using TableTop.Core.Actions;
using TableTop.Core.Identifiers;

namespace SimpleRace.Actions;

public sealed record RollDiceActionData : GameActionData
{
    public const string Type = "simplerace.roll-dice";

    public RollDiceActionData(PlayerId? actorPlayerId)
        : base(Type, 1, actorPlayerId)
    {
        if (!actorPlayerId.HasValue)
        {
            throw new ArgumentNullException(
                nameof(actorPlayerId));
        }
    }
}