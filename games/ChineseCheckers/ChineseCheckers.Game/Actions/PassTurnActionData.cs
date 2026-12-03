using System;
using TableTop.Core.Actions;
using TableTop.Core.Identifiers;

namespace ChineseCheckers.Actions;

public sealed record PassTurnActionData : GameActionData
{
    public const string Type = "chinesecheckers.pass-turn";

    public PassTurnActionData(PlayerId? actorPlayerId)
        : base(Type, 1, actorPlayerId)
    {
        if (!actorPlayerId.HasValue)
            throw new ArgumentNullException(nameof(actorPlayerId));
    }
}
