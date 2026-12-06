using System;
using System.Collections.Generic;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies.Configuration;
using TableTop.Multiplayer.Lobbies.Players;

namespace TableTop.Multiplayer.Lobbies;

public sealed record LobbyState
{
    public Guid LobbyId { get; }

    public long StateVersion { get; }

    public LobbyPlayerId HostPlayerId { get; }

    public IReadOnlyList<PlayerSlotDefinition> Slots { get; }

    public IReadOnlyList<LobbyPlayerState> Players { get; }

    public bool CanStart { get; }

    public bool HasActiveGame { get; init; }

    public string LobbyName { get; init; } = "Game Lobby";

    public LobbyVisibility Visibility { get; init; }
        = LobbyVisibility.Public;

    public bool RequiresPassword { get; init; }

    public LobbyGameConfigurationDescriptor? GameConfiguration { get; init; }

    public LobbyPlayerSelection? PlayerSelection { get; init; }

    public LobbyState(
        Guid lobbyId,
        long stateVersion,
        LobbyPlayerId hostPlayerId,
        IReadOnlyList<PlayerSlotDefinition> slots,
        IReadOnlyList<LobbyPlayerState> players,
        bool canStart)
    {
        if (lobbyId == Guid.Empty)
        {
            throw new ArgumentException("A lobby ID is required.", nameof(lobbyId));
        }

        if (stateVersion < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(stateVersion));
        }

        if (slots is null)
            throw new ArgumentNullException(nameof(slots));

        if (players is null)
            throw new ArgumentNullException(nameof(players));

        LobbyId = lobbyId;
        StateVersion = stateVersion;
        HostPlayerId = hostPlayerId;
        CanStart = canStart;

        Slots = new List<PlayerSlotDefinition>(slots).AsReadOnly();

        Players = new List<LobbyPlayerState>(players).AsReadOnly();
    }
}
