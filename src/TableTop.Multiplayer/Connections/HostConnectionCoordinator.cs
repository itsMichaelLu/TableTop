using System;
using System.Collections.Generic;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies;
using TableTop.Multiplayer.Lobbies.Players;
using TableTop.Multiplayer.Sessions;

namespace TableTop.Multiplayer.Connections;

public sealed class HostConnectionCoordinator
{
    private readonly SessionManager _sessionManager;

    private readonly HostSessionCoordinator
        _sessionCoordinator;

    public Lobby Lobby => _sessionManager.Lobby;

    public bool IsClosed { get; private set; }

    public HostConnectionCoordinator(SessionManager sessionManager)
    {
        _sessionManager = sessionManager ?? throw new ArgumentNullException(nameof(sessionManager));

        _sessionCoordinator = new HostSessionCoordinator(sessionManager);
    }

    #region Connection Operations

    public PlayerJoinResult Join(ClientId clientId, string displayName, string? password = null)
    {
        if (IsClosed)
        {
            return JoinFailure("The lobby has been closed.");
        }

        if (!Lobby.Configuration.ValidatePassword(password))
        {
            return JoinFailure("The lobby password is incorrect.");
        }

        if (clientId.Value == Guid.Empty)
        {
            return JoinFailure("A client ID is required.");
        }

        if (_sessionManager.HasActiveGame)
        {
            return JoinFailure("A game is already in progress.");
        }

        try
        {
            var player = Lobby.AddPlayer(displayName, clientId);

            return new PlayerJoinResult(true, player.Id, CaptureLobbyState(), null);
        }
        catch (ArgumentException exception)
        {
            return JoinFailure(exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return JoinFailure(exception.Message);
        }
    }

    public PlayerDisconnectResult Disconnect(ClientId clientId)
    {
        if (IsClosed)
            return DisconnectFailure();

        var player = Lobby.GetPlayerByClient(clientId);

        if (player is null)
            return DisconnectFailure();

        var session = _sessionManager.ActiveGameSession;

        if (player.IsHost)
        {
            if (session is not null)
                _sessionManager.CancelGame();

            Lobby.SetDisconnected(player.Id);

            IsClosed = true;

            var sessionState = session is null
                ? null
                : new SessionLifecycleState(session.Id, session.RoundId, session.LifecycleVersion, session.Status, true, null);

            return new PlayerDisconnectResult(true, player.Id, true, false, CaptureLobbyState(), sessionState);
        }

        if (session is null)
        {
            Lobby.RemovePlayer(player.Id);

            return new PlayerDisconnectResult(true, player.Id, false, false, CaptureLobbyState(), null);
        }

        Lobby.SetDisconnected(player.Id);

        return new PlayerDisconnectResult(true, player.Id, false, true, CaptureLobbyState(), null);
    }

    public PlayerReconnectResult Reconnect(ClientId newClientId, PlayerReconnectRequest request)
    {
        if (request is null)
            throw new ArgumentNullException(nameof(request));

        if (IsClosed)
        {
            return ReconnectFailure("The lobby has been closed.");
        }

        if (!Lobby.Configuration.ValidatePassword(request.Password))
        {
            return ReconnectFailure("The lobby password is incorrect.");
        }

        if (newClientId.Value == Guid.Empty)
        {
            return ReconnectFailure("A client ID is required.");
        }

        if (request.LobbyId != Lobby.Id)
        {
            return ReconnectFailure("The request belongs to a different lobby.");
        }

        var session = _sessionManager.ActiveGameSession;

        if (session is null)
        {
            return ReconnectFailure("There is no active game to reconnect to.");
        }

        if (request.SessionId != session.Id)
        {
            return ReconnectFailure("The request belongs to a different game session.");
        }

        var player = Lobby.GetPlayer(request.PlayerId);

        if (player is null)
        {
            return ReconnectFailure("The requested player does not exist.");
        }

        if (player.IsHost)
        {
            return ReconnectFailure("The host cannot reconnect to a closed host session.");
        }

        if (player.Status != LobbyPlayerStatus.Disconnected)
        {
            return ReconnectFailure("The requested player is already connected.");
        }

        if (!session.Adapter.TryGetGamePlayerId(player.Id, out _))
        {
            return ReconnectFailure("The player is not assigned to the active game.");
        }

        if (!Lobby.ReconnectPlayer(player.Id, newClientId))
        {
            return ReconnectFailure("The player could not be reconnected.");
        }

        try
        {
            var sessionState = _sessionCoordinator.CaptureCurrentState(newClientId);

            return new PlayerReconnectResult(true, player.Id, CaptureLobbyState(), sessionState, null);
        }
        catch
        {
            Lobby.SetDisconnected(player.Id);

            throw;
        }
    }

    #endregion

    #region Connection Result Helpers

    private static PlayerJoinResult JoinFailure(string errorMessage)
    {
        return new PlayerJoinResult(false, null, null, errorMessage);
    }

    private static PlayerDisconnectResult DisconnectFailure()
    {
        return new PlayerDisconnectResult(false, null, false, false, null, null);
    }

    private static PlayerReconnectResult ReconnectFailure(string errorMessage)
    {
        return new PlayerReconnectResult(false, null, null, null, errorMessage);
    }

    private LobbyState CaptureLobbyState()
    {
        return Lobby.CaptureState() with
        {
            HasActiveGame = _sessionManager.HasActiveGame
        };
    }

    #endregion

    #region Reconnectable Slots

    public ReconnectSlotsResult GetReconnectableSlots(ReconnectSlotsRequest request)
    {
        if (request is null)
            throw new ArgumentNullException(nameof(request));

        if (IsClosed)
        {
            return ReconnectSlotsResult.Failure(request.LobbyId, "The lobby has been closed.");
        }

        if (request.LobbyId != Lobby.Id)
        {
            return ReconnectSlotsResult.Failure(request.LobbyId, "The requested lobby does not exist.");
        }

        if (!Lobby.Configuration.ValidatePassword(request.Password))
        {
            return ReconnectSlotsResult.Failure(request.LobbyId, "The lobby password is incorrect.");
        }

        var session = _sessionManager.ActiveGameSession;

        if (session is null)
        {
            return ReconnectSlotsResult.Failure(request.LobbyId, "There is no active game to reconnect to.");
        }

        var slots = new List<ReconnectablePlayerSlot>();

        foreach (var player in Lobby.Players)
        {
            if (player.IsHost || player.Status != LobbyPlayerStatus.Disconnected || player.AssignedSlotId is not { } slotId)
            {
                continue;
            }

            if (!session.Adapter.TryGetGamePlayerId(player.Id, out _))
            {
                continue;
            }

            slots.Add(new ReconnectablePlayerSlot(player.Id, slotId, player.DisplayName));
        }

        slots.Sort((first, second) => first.SlotId.Value.CompareTo(second.SlotId.Value));

        return new ReconnectSlotsResult(true, Lobby.Id, session.Id, slots.AsReadOnly(), null);
    }

    #endregion

}
