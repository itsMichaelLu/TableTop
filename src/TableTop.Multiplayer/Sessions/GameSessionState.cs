using System;
using System.Collections.Generic;
using TableTop.Core.Snapshots;
using TableTop.Multiplayer.Adapters;
using TableTop.Multiplayer.Identifiers;

namespace TableTop.Multiplayer.Sessions;

public sealed record GameSessionState
{
    public Guid LobbyId { get; }

    public Guid SessionId { get; }

    public Guid RoundId { get; }

    public long LifecycleVersion { get; }

    public GameSnapshot Snapshot { get; }

    public IReadOnlyList<GamePlayerMapping> PlayerMappings
    {
        get;
    }

    public GameSessionState(
        Guid lobbyId,
        Guid sessionId,
        Guid roundId,
        long lifecycleVersion,
        GameSnapshot snapshot,
        IReadOnlyList<GamePlayerMapping> playerMappings)
    {
        if (lobbyId == Guid.Empty)
            throw new ArgumentException("A lobby ID is required.", nameof(lobbyId));

        if (sessionId == Guid.Empty)
            throw new ArgumentException("A session ID is required.", nameof(sessionId));

        if (roundId == Guid.Empty)
            throw new ArgumentException("A round ID is required.", nameof(roundId));

        if (lifecycleVersion < 0)
            throw new ArgumentOutOfRangeException(nameof(lifecycleVersion));

        if (playerMappings is null)
            throw new ArgumentNullException(nameof(playerMappings));

        LobbyId = lobbyId;
        SessionId = sessionId;
        RoundId = roundId;
        LifecycleVersion = lifecycleVersion;

        Snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));

        PlayerMappings = new List<GamePlayerMapping>(playerMappings).AsReadOnly();
    }
}
