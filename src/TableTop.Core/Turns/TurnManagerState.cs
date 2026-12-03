using TableTop.Core.Identifiers;

namespace TableTop.Core.Turns;

internal readonly record struct TurnManagerState(
    PlayerId? CurrentPlayerId,
    int TurnNumber);