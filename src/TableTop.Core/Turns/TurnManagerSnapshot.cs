using TableTop.Core.Identifiers;

namespace TableTop.Core.Turns;

public readonly record struct TurnManagerSnapshot(
    PlayerId? CurrentPlayerId,
    int TurnNumber);
