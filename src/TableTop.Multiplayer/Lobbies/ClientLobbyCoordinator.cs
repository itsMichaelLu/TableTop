using System;
using System.Linq;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies.Players;
using TableTop.Multiplayer.Lobbies.Commands;
using TableTop.Multiplayer.Sessions;

namespace TableTop.Multiplayer.Lobbies;

public sealed class ClientLobbyCoordinator
{
    public LobbyPlayerId LocalPlayerId { get; }

    public LobbyState State { get; private set; }

    public Guid LobbyId => State.LobbyId;

    public long StateVersion => State.StateVersion;

    public bool IsHost => LocalPlayerId == State.HostPlayerId;

    public LobbyPlayerState? LocalPlayer => State.Players.FirstOrDefault(player => player.Id == LocalPlayerId);

    public bool IsMember => LocalPlayer is not null;

    public bool CanStart => IsHost && IsMember && !State.HasActiveGame && State.CanStart;

    public ClientLobbyCoordinator(LobbyPlayerId localPlayerId, LobbyState initialState)
    {
        State = initialState ?? throw new ArgumentNullException(nameof(initialState));

        LocalPlayerId = localPlayerId;

        if (LocalPlayer is null)
        {
            throw new ArgumentException("The local player is not present in the lobby.", nameof(initialState));
        }
    }

    public bool ReceiveState(LobbyState state)
    {
        if (state is null)
            throw new ArgumentNullException(nameof(state));

        if (state.LobbyId != LobbyId)
            return false;

        if (state.StateVersion <= StateVersion)
            return false;

        State = state;

        return true;
    }

    public LobbyPlayerState? GetPlayer(LobbyPlayerId playerId)
    {
        return State.Players.FirstOrDefault(player => player.Id == playerId);
    }

    public LobbyPlayerState? GetPlayerInSlot(PlayerSlotId slotId)
    {
        return State.Players.FirstOrDefault(player => player.AssignedSlotId == slotId);
    }

    public LobbyCommandRequest CreateAssignSlotRequest(PlayerSlotId slotId)
    {
        return new LobbyCommandRequest(LobbyId, LobbyCommand.AssignSlot, SlotId: slotId)
        {
            ConfigurationVersion = State.GameConfiguration?.Version
        };
    }

    public LobbyCommandRequest CreateSetReadyRequest(bool isReady)
    {
        return new LobbyCommandRequest(LobbyId, LobbyCommand.SetReady, IsReady: isReady)
        {
            ConfigurationVersion = State.GameConfiguration?.Version
        };
    }

    public LobbyCommandRequest CreateSetPlayerSelectionRequest(string? selectionKey)
    {
        return new LobbyCommandRequest(LobbyId, LobbyCommand.SetPlayerSelection)
        {
            ConfigurationVersion = State.GameConfiguration?.Version,
            SelectionKey = selectionKey
        };
    }

    public LobbyCommandRequest CreateLeaveRequest()
    {
        return new LobbyCommandRequest(LobbyId, LobbyCommand.Leave);
    }

    public bool RestoreAfterReconnect(LobbyState state)
    {
        if (state is null)
            throw new ArgumentNullException(nameof(state));

        if (state.LobbyId != LobbyId)
            return false;

        if (state.StateVersion < StateVersion)
            return false;

        var localPlayer = state.Players.FirstOrDefault(player => player.Id == LocalPlayerId);

        if (localPlayer is null)
            return false;

        if (localPlayer.Status != LobbyPlayerStatus.Connected)
        {
            return false;
        }

        State = state;

        return true;
    }

    public GameStartRequest CreateStartGameRequest()
    {
        if (!CanStart)
        {
            throw new InvalidOperationException("The local player cannot start the game.");
        }

        return new GameStartRequest(LobbyId, StateVersion);
    }

}
