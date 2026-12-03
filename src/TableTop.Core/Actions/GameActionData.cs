using System;
using TableTop.Core.Identifiers;

namespace TableTop.Core.Actions;

/// <summary>
/// Immutable, serialisable representation of a game action.
///
/// Derived classes should contain only immutable values and should
/// defensively copy any collection data.
/// </summary>
public abstract record GameActionData
{
    public string ActionType { get; }

    public int Version { get; }

    public PlayerId? ActorPlayerId { get; }

    protected GameActionData(string actionType, int version, PlayerId? actorPlayerId)
    {
        if (string.IsNullOrWhiteSpace(actionType))
            throw new ArgumentException("An action type is required.", nameof(actionType));

        if (version < 1)
            throw new ArgumentOutOfRangeException(nameof(version));

        ActionType = actionType;
        Version = version;
        ActorPlayerId = actorPlayerId;
    }
}
