using System;
using System.Collections.Generic;
using System.Linq;
using TableTop.Core;
using TableTop.Core.Snapshots;
using TableTop.Multiplayer.Actions;
using TableTop.Multiplayer.Adapters;
using TableTop.Multiplayer.Chat;
using TableTop.Multiplayer.Connections;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies;
using TableTop.Multiplayer.Lobbies.Commands;
using TableTop.Multiplayer.Lobbies.Configuration;
using TableTop.Multiplayer.Sessions;
using TableTop.Multiplayer.Synchronization;

namespace TableTop.Multiplayer.Hosting;

public sealed class MultiplayerHost
{
    private readonly object _sync = new();

    private readonly SessionManager _sessionManager;

    private readonly HostLobbyCoordinator _lobbyCoordinator;

    private readonly HostSessionCoordinator _sessionCoordinator;

    private readonly HostConnectionCoordinator
        _connectionCoordinator;
    private readonly HostChatCoordinator _chatCoordinator;

    private HostActionCoordinator? _actionCoordinator;

    private readonly int _maxCachedRequests;

    public Guid LobbyId => _sessionManager.Lobby.Id;

    public LobbyPlayerId HostPlayerId => _sessionManager.Lobby.HostPlayerId;

    public ClientId HostClientId { get; }

    public bool IsClosed
    {
        get
        {
            lock (_sync)
                return _connectionCoordinator.IsClosed;
        }
    }

    public bool HasActiveGame
    {
        get
        {
            lock (_sync)
                return _sessionManager.HasActiveGame;
        }
    }

    public MultiplayerHost(
        LobbyConfiguration configuration,
        string hostDisplayName,
        ClientId hostClientId,
        Func<GameController> gameControllerFactory,
        Func<GameController, Lobby, IGameMultiplayerAdapter>
            adapterFactory,
        int maxCachedRequests = 4096)
        : this(configuration, hostDisplayName, hostClientId,
            SessionManager.AdaptControllerFactory(gameControllerFactory), adapterFactory, maxCachedRequests)
    {
    }

    public static MultiplayerHost CreateWithLobbyControllerFactory(
        LobbyConfiguration configuration, string hostDisplayName, ClientId hostClientId,
        Func<Lobby, GameController> gameControllerFactory,
        Func<GameController, Lobby, IGameMultiplayerAdapter> adapterFactory, int maxCachedRequests = 4096)
    {
        return new MultiplayerHost(configuration, hostDisplayName, hostClientId, gameControllerFactory, adapterFactory, maxCachedRequests);
    }

    private MultiplayerHost(
        LobbyConfiguration configuration, string hostDisplayName, ClientId hostClientId,
        Func<Lobby, GameController> gameControllerFactory,
        Func<GameController, Lobby, IGameMultiplayerAdapter> adapterFactory, int maxCachedRequests)
    {
        if (hostClientId.Value == Guid.Empty)
        {
            throw new ArgumentException("A host client ID is required.", nameof(hostClientId));
        }

        if (maxCachedRequests < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxCachedRequests));
        }

        HostClientId = hostClientId;

        _maxCachedRequests = maxCachedRequests;

        var lobby = new Lobby(configuration, hostDisplayName, hostClientId);

        _sessionManager = new SessionManager(lobby, gameControllerFactory, adapterFactory);

        _chatCoordinator = new HostChatCoordinator(_sessionManager);

        _lobbyCoordinator = new HostLobbyCoordinator(_sessionManager);

        _sessionCoordinator = new HostSessionCoordinator(_sessionManager);

        _connectionCoordinator = new HostConnectionCoordinator(_sessionManager);
    }

    #region State Capture

    public LobbyState CaptureLobbyState()
    {
        lock (_sync)
        {
            return _lobbyCoordinator.CaptureState();
        }
    }

    public GameSessionState CaptureGameState(ClientId clientId)
    {
        lock (_sync)
        {
            ThrowIfClosed();

            var lifecycleState = _sessionCoordinator.CaptureCurrentState(clientId);

            var session = GetActiveSession();

            return CreateGameSessionState(session, lifecycleState.Snapshot!);
        }
    }

    #endregion

    #region Connection Management

    public PlayerJoinResult Join(ClientId clientId, string displayName, string? password = null)
    {
        lock (_sync)
        {
            return _connectionCoordinator.Join(clientId, displayName, password);
        }
    }
    public PlayerDisconnectResult Disconnect(ClientId clientId)
    {
        lock (_sync)
        {
            var result = _connectionCoordinator.Disconnect(clientId);

            if (!_sessionManager.HasActiveGame)
                _actionCoordinator = null;

            _chatCoordinator.RemoveDepartedPlayers();

            return result;
        }
    }

    public PlayerReconnectResult Reconnect(ClientId clientId, PlayerReconnectRequest request)
    {
        lock (_sync)
        {
            var result = _connectionCoordinator.Reconnect(clientId, request);

            if (!result.IsSuccess)
                return result;

            var session = GetActiveSession();

            var snapshot = result.SessionState?.Snapshot
                ?? throw new InvalidOperationException("A successful reconnection must contain a snapshot.");

            return result with
            {
                GameState = CreateGameSessionState(session, snapshot)
            };
        }
    }

    #endregion

    #region Lobby and Game Start

    // Host-process operation, not a network command. Clients cannot submit executable factories.
    public LobbyState UpdateGameSettings(IEnumerable<PlayerSlotDefinition> slots, LobbyGameConfiguration configuration,
        LobbyPlayerSelection? selection, Func<Lobby, GameController> controllerFactory)
    {
        lock (_sync)
        {
            ThrowIfClosed();
            _sessionManager.UpdateGameSettings(slots, configuration, selection, controllerFactory);
            return _lobbyCoordinator.CaptureState();
        }
    }

    public LobbyCommandResult ReceiveLobbyCommand(ClientId clientId, LobbyCommandRequest request)
    {
        lock (_sync)
        {
            if (_connectionCoordinator.IsClosed)
            {
                return LobbyCommandResult.Failure("The lobby has been closed.");
            }

            var result = _lobbyCoordinator.ReceiveCommand(clientId, request);

            if (result.IsSuccess)
            {
                _chatCoordinator.RemoveDepartedPlayers();
            }

            return result;
        }
    }

    public GameStartResult StartGame(ClientId clientId, GameStartRequest request)
    {
        if (request is null)
            throw new ArgumentNullException(nameof(request));

        lock (_sync)
        {
            if (_connectionCoordinator.IsClosed)
            {
                return GameStartResult.Failure("The lobby has been closed.");
            }

            var lobby = _sessionManager.Lobby;

            if (request.LobbyId != lobby.Id)
            {
                return GameStartResult.Failure("The request belongs to a different lobby.");
            }

            var player = lobby.GetPlayerByClient(clientId);

            if (player is null)
            {
                return GameStartResult.Failure("The client is not connected to the lobby.");
            }

            if (player.Id != lobby.HostPlayerId)
            {
                return GameStartResult.Failure("Only the host can start the game.");
            }

            if (_sessionManager.HasActiveGame)
            {
                return GameStartResult.Failure("A game is already active.");
            }

            if (request.ExpectedLobbyVersion != lobby.StateVersion)
            {
                return GameStartResult.Failure("The lobby state has changed.");
            }

            if (!lobby.CanStart)
            {
                return GameStartResult.Failure("The lobby is not ready to start.");
            }

            var session = _sessionManager.StartGame();

            try
            {
                var snapshot = session.Controller.CaptureSnapshot();

                var sessionState = CreateGameSessionState(session, snapshot);

                _actionCoordinator = new HostActionCoordinator(session, lobby, _maxCachedRequests);

                return GameStartResult.Success(_lobbyCoordinator.CaptureState(), sessionState);
            }
            catch
            {
                _actionCoordinator = null;

                _sessionManager.CancelGame();

                throw;
            }
        }
    }
    public LobbyChatResult ReceiveChatRequest(ClientId clientId, LobbyChatRequest request)
    {
        lock (_sync)
        {
            if (_connectionCoordinator.IsClosed)
            {
                return LobbyChatResult.Failure("The lobby has been closed.");
            }

            return _chatCoordinator.ReceiveRequest(clientId, request);
        }
    }

    #endregion

    #region Gameplay and Synchronization

    public HostActionDispatch ReceiveActionRequest(ClientId clientId, ActionRequest request)
    {
        if (request is null)
            throw new ArgumentNullException(nameof(request));

        lock (_sync)
        {
            if (_connectionCoordinator.IsClosed || _actionCoordinator is null)
            {
                var result = ActionSubmissionResult.Rejected(0, "There is no active game session.");

                var response = new ActionResponse(request.SessionId, request.RoundId, request.RequestId, result);

                return new HostActionDispatch(clientId, response, null);
            }

            return _actionCoordinator
                .ReceiveActionRequest(clientId, request);
        }
    }

    public HistoryResponse ReceiveHistoryRequest(ClientId clientId, HistoryRequest request)
    {
        lock (_sync)
        {
            ThrowIfClosed();

            return GetActionCoordinator()
                .ReceiveHistoryRequest(clientId, request);
        }
    }

    public SnapshotResponse ReceiveSnapshotRequest(ClientId clientId, SnapshotRequest request)
    {
        lock (_sync)
        {
            ThrowIfClosed();

            return GetActionCoordinator()
                .ReceiveSnapshotRequest(clientId, request);
        }
    }

    public SessionLifecycleResult ReceiveLifecycleRequest(ClientId clientId, SessionLifecycleRequest request)
    {
        lock (_sync)
        {
            if (_connectionCoordinator.IsClosed)
            {
                return SessionLifecycleResult.Failure("The lobby has been closed.");
            }

            var result = _sessionCoordinator.ReceiveRequest(clientId, request);

            if (!_sessionManager.HasActiveGame)
                _actionCoordinator = null;

            _chatCoordinator.RemoveDepartedPlayers();

            return result;
        }
    }

    #endregion

    #region Shutdown and Reconnection

    public PlayerDisconnectResult Close()
    {
        return Disconnect(HostClientId);
    }

    public ReconnectSlotsResult GetReconnectableSlots(ReconnectSlotsRequest request)
    {
        lock (_sync)
        {
            return _connectionCoordinator
                .GetReconnectableSlots(request);
        }
    }

    #endregion

    #region Session Helpers

    private GameSessionState CreateGameSessionState(GameSession session, GameSnapshot snapshot)
    {
        var mappings = session.Adapter.PlayerMappings
            .Select(mapping => new GamePlayerMapping(mapping.Key, mapping.Value))
            .ToArray();

        return new GameSessionState(LobbyId, session.Id, session.RoundId, session.LifecycleVersion, snapshot, mappings);
    }

    private GameSession GetActiveSession()
    {
        return _sessionManager.ActiveGameSession ?? throw new InvalidOperationException("There is no active game session.");
    }

    private HostActionCoordinator GetActionCoordinator()
    {
        return _actionCoordinator ?? throw new InvalidOperationException("There is no active action coordinator.");
    }

    private void ThrowIfClosed()
    {
        if (_connectionCoordinator.IsClosed)
        {
            throw new InvalidOperationException("The lobby has been closed.");
        }
    }

    #endregion

}
