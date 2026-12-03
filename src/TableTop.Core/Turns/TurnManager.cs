using System;
using TableTop.Core.Identifiers;

namespace TableTop.Core.Turns;

public sealed class TurnManager
{
    public PlayerId? CurrentPlayerId { get; private set; }

    public int TurnNumber { get; private set; }

    public bool IsTurnActive => CurrentPlayerId.HasValue;

    internal void StartTurn(PlayerId playerId)
    {
        if (IsTurnActive)
            throw new InvalidOperationException("A turn is already active.");

        CurrentPlayerId = playerId;
        TurnNumber++;
    }

    internal void EndTurn()
    {
        if (!IsTurnActive)
            throw new InvalidOperationException("There is no active turn.");

        CurrentPlayerId = null;
    }

    internal TurnManagerState CaptureState() => new(CurrentPlayerId, TurnNumber);

    internal void RestoreState(TurnManagerState state)
    {
        CurrentPlayerId = state.CurrentPlayerId;
        TurnNumber = state.TurnNumber;
    }

    public TurnManagerSnapshot CaptureSnapshot() => new(CurrentPlayerId, TurnNumber);

    public void RestoreSnapshot(TurnManagerSnapshot snapshot)
    {
        if (snapshot.TurnNumber < 0)
            throw new ArgumentOutOfRangeException(nameof(snapshot), "Turn number cannot be negative.");

        CurrentPlayerId = snapshot.CurrentPlayerId;
        TurnNumber = snapshot.TurnNumber;
    }

}
