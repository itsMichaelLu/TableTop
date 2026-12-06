using System;
using System.Collections.Generic;
using System.Linq;
using TableTop.Core;
using TableTop.Core.Actions;
using TableTop.Core.Identifiers;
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

namespace TableTop.Multiplayer.Clients;

public sealed class MultiplayerClient
{
    private readonly Func<GameSnapshot, GameController> _restoreController;

    private readonly Func<
        GameController,
        IReadOnlyList<GamePlayerMapping>,
        IGameMultiplayerAdapter>
        _adapterFactory;

    private Func<LobbyGameConfigurationDescriptor, string?, bool>? _gameConfigurationResolver;
    private Guid? _negotiationVersion;
    private bool _configurationResolved;
    private bool _configurationRequestPending;

    public string? GameConfigurationError { get; private set; }

    public bool IsGameConfigurationConfirmed => LobbyState is { } state
        && (state.GameConfiguration is null || state.Players.Any(player => player.Id == LocalPlayerId
            && player.ConfirmedConfigurationVersion == state.GameConfiguration.Version));

    private ClientLobbyCoordinator? _lobbyCoordinator;

    private ClientActionCoordinator? _actionCoordinator;

    private IReadOnlyList<GamePlayerMapping>
        _playerMappings = Array.Empty<GamePlayerMapping>();
    private const int MaximumStoredChatMessages = 200;

    private readonly List<LobbyChatMessage> _chatMessages = new();

    private long _lastChatSequence;

    public IReadOnlyList<LobbyChatMessage> ChatMessages => _chatMessages.AsReadOnly();
    public ClientId ClientId { get; private set; }

    public LobbyPlayerId? LocalPlayerId => _lobbyCoordinator?.LocalPlayerId;

    public LobbyState? LobbyState => _lobbyCoordinator?.State;

    public Guid? LobbyId => _lobbyCoordinator?.LobbyId;

    public Guid? SessionId => _actionCoordinator?.SessionId;

    public Guid? RoundId => _actionCoordinator?.RoundId;

    public bool IsConnected { get; private set; }

    public bool IsInLobby => _lobbyCoordinator?.IsMember == true;

    public bool IsHost => _lobbyCoordinator?.IsHost == true;

    public bool HasActiveGame => _actionCoordinator is not null && !_actionCoordinator.IsSessionClosed;

    public bool CanStart => IsConnected && !HasActiveGame && _lobbyCoordinator?.CanStart == true;

    public bool HasPendingAction => _actionCoordinator?.HasPendingAction == true;

    public bool RequiresHistory => _actionCoordinator?.RequiresHistory == true;

    public bool RequiresSnapshot => _actionCoordinator?.RequiresSnapshot == true;

    public bool IsSynchronized => IsConnected && _actionCoordinator?.IsSynchronized == true;

    public GameController? ConfirmedController => _actionCoordinator?.ConfirmedController;

    public GameController? PredictedController => _actionCoordinator?.PredictedController;

    public long? ConfirmedRevision => _actionCoordinator?.ConfirmedRevision;

    public long? PredictedRevision => _actionCoordinator?.PredictedRevision;

    public long? LifecycleVersion => _actionCoordinator?.LifecycleVersion;

    public string? LastRejectionReason => _actionCoordinator?.LastRejectionReason;

    public IReadOnlyList<GamePlayerMapping> PlayerMappings => _playerMappings;

    public PlayerId? LocalGamePlayerId
    {
        get
        {
            if (LocalPlayerId is not { } localPlayerId)
                return null;

            foreach (var mapping in _playerMappings)
            {
                if (mapping.LobbyPlayerId == localPlayerId)
                    return mapping.PlayerId;
            }

            return null;
        }
    }

    public MultiplayerClient(
        ClientId clientId,
        Func<GameController> controllerFactory,
        Func<GameController, IReadOnlyList<GamePlayerMapping>, IGameMultiplayerAdapter> adapterFactory)
        : this(
            clientId,
            ClientActionCoordinator.CreateLegacyRestorer(controllerFactory),
            adapterFactory)
    {
    }

    private MultiplayerClient(
        ClientId clientId,
        Func<GameSnapshot, GameController> restoreController,
        Func<GameController, IReadOnlyList<GamePlayerMapping>, IGameMultiplayerAdapter> adapterFactory)
    {
        if (clientId.Value == Guid.Empty)
            throw new ArgumentException("A client ID is required.", nameof(clientId));

        ClientId = clientId;

        _restoreController = restoreController ?? throw new ArgumentNullException(nameof(restoreController));
        _adapterFactory = adapterFactory ?? throw new ArgumentNullException(nameof(adapterFactory));
    }

    public static MultiplayerClient CreateWithSnapshotRestorer(
    ClientId clientId,
    Func<GameSnapshot, GameController> restoreController,
    Func<GameController, IReadOnlyList<GamePlayerMapping>, IGameMultiplayerAdapter> adapterFactory)
    {
        return new MultiplayerClient(clientId, restoreController, adapterFactory);
    }


    #region Gameplay Configuration Negotiation

    // A null payload means a local cache lookup. A supplied payload must be validated.
    // Return true only when a compatible configuration is available.
    public void SetGameConfigurationResolver(Func<LobbyGameConfigurationDescriptor, string?, bool> resolver)
    {
        if (IsConnected) throw new InvalidOperationException("Set the configuration resolver before joining a lobby.");
        _gameConfigurationResolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
    }

    public void RetryGameConfigurationNegotiation()
    {
        _negotiationVersion = null;
        _configurationResolved = false;
        _configurationRequestPending = false;
        GameConfigurationError = null;
    }

    public LobbyCommandRequest? CreateNextGameConfigurationRequest()
    {
        if (!IsConnected || !IsInLobby || HasActiveGame || LobbyState is not { } state
            || state.HasActiveGame || state.GameConfiguration is not { } descriptor || IsGameConfigurationConfirmed)
            return null;

        if (_negotiationVersion != descriptor.Version)
        {
            RetryGameConfigurationNegotiation();
            _negotiationVersion = descriptor.Version;
        }

        if (_configurationRequestPending || GameConfigurationError is not null)
            return null;

        if (_gameConfigurationResolver is null)
        {
            GameConfigurationError = "This client does not support gameplay configuration negotiation.";
            return null;
        }

        try
        {
            if (!_configurationResolved)
                _configurationResolved = _gameConfigurationResolver(descriptor, null);
        }
        catch (Exception exception)
        {
            GameConfigurationError = exception.Message;
            return null;
        }

        _configurationRequestPending = true;
        return new LobbyCommandRequest(state.LobbyId, _configurationResolved
            ? LobbyCommand.ConfirmGameConfiguration : LobbyCommand.RequestGameConfiguration)
        {
            ConfigurationVersion = descriptor.Version
        };
    }

    private void ReceiveGameConfigurationResult(LobbyCommandResult result)
    {
        if (result.ConfigurationVersion is not { } version || version != _negotiationVersion
            || LobbyState?.GameConfiguration is not { } descriptor || descriptor.Version != version
            || !_configurationRequestPending)
            return;

        _configurationRequestPending = false;

        if (!result.IsSuccess)
        {
            GameConfigurationError = result.ErrorMessage ?? "Gameplay configuration negotiation failed.";
            return;
        }

        if (result.State?.LobbyId != LobbyId)
        {
            GameConfigurationError = "The configuration response belongs to a different lobby.";
            return;
        }

        if (result.ConfigurationPayload is not { } payload)
        {
            if (!IsGameConfigurationConfirmed)
                GameConfigurationError = "The host did not confirm the gameplay configuration.";
            return;
        }

        try
        {
            _configurationResolved = _gameConfigurationResolver?.Invoke(descriptor, payload) == true;
            if (!_configurationResolved)
                GameConfigurationError = "The received gameplay configuration is incompatible.";
        }
        catch (Exception exception)
        {
            GameConfigurationError = exception.Message;
        }
    }

    #endregion

    #region Lobby Membership and Commands

    public void EnterLobby(LobbyPlayerId localPlayerId, LobbyState initialState)
    {
        if (_lobbyCoordinator is not null)
        {
            throw new InvalidOperationException("The client already belongs to a lobby.");
        }

        var coordinator = new ClientLobbyCoordinator(localPlayerId, initialState);

        RetryGameConfigurationNegotiation();
        _lobbyCoordinator = coordinator;

        IsConnected = true;
    }

    public bool ReceiveJoinResult(PlayerJoinResult result)
    {
        if (result is null)
            throw new ArgumentNullException(nameof(result));

        if (!result.IsSuccess)
            return false;

        if (result.PlayerId is not { } playerId || result.LobbyState is null)
        {
            throw new InvalidOperationException("The join result is incomplete.");
        }

        EnterLobby(playerId, result.LobbyState);

        return true;
    }

    public bool ReceiveLobbyState(LobbyState state)
    {
        if (!IsConnected || _lobbyCoordinator is null)
        {
            return false;
        }

        if (!_lobbyCoordinator.ReceiveState(state))
            return false;

        if (!_lobbyCoordinator.IsMember)
        {
            Reset();
        }

        return true;
    }

    public LobbyCommandRequest CreateAssignSlotRequest(PlayerSlotId slotId)
    {
        EnsureConnected();

        return GetLobbyCoordinator()
            .CreateAssignSlotRequest(slotId);
    }

    public LobbyCommandRequest CreateSetReadyRequest(bool isReady)
    {
        EnsureConnected();

        return GetLobbyCoordinator()
            .CreateSetReadyRequest(isReady);
    }

    public LobbyCommandRequest CreateSetPlayerSelectionRequest(string? selectionKey)
    {
        EnsureConnected();
        return GetLobbyCoordinator().CreateSetPlayerSelectionRequest(selectionKey);
    }

    public LobbyCommandRequest CreateLeaveRequest()
    {
        EnsureConnected();

        return GetLobbyCoordinator()
            .CreateLeaveRequest();
    }

    public bool ReceiveLobbyCommandResult(LobbyCommandResult result)
    {
        if (result is null)
            throw new ArgumentNullException(nameof(result));

        if (result.IsSuccess && result.State is not null)
            ReceiveLobbyState(result.State);

        ReceiveGameConfigurationResult(result);
        return result.IsSuccess;
    }

    #endregion

    #region Game Start and Actions

    public GameStartRequest CreateStartGameRequest()
    {
        EnsureConnected();

        if (!CanStart)
        {
            throw new InvalidOperationException("The local player cannot start the game.");
        }

        return GetLobbyCoordinator()
            .CreateStartGameRequest();
    }

    public bool ReceiveGameStartResult(GameStartResult result)
    {
        if (result is null)
            throw new ArgumentNullException(nameof(result));

        if (!result.IsSuccess)
            return false;

        if (result.SessionState is null || result.LobbyState is null)
        {
            throw new InvalidOperationException("The game start result is incomplete.");
        }

        if (!ReceiveGameStarted(result.SessionState))
            return false;

        ReceiveLobbyState(result.LobbyState);

        return true;
    }

    public bool ReceiveGameStarted(GameSessionState state)
    {
        if (state is null)
            throw new ArgumentNullException(nameof(state));

        if (!IsConnected || !IsInLobby)
            return false;

        if (state.LobbyId != LobbyId)
            return false;

        if (_actionCoordinator is not null)
            return false;

        if (state.Snapshot.Revision != 0 || state.LifecycleVersion != 0 || state.Snapshot.Status != GameStatus.InProgress)
        {
            return false;
        }

        var localPlayerId = LocalPlayerId!.Value;

        var coordinator = CreateActionCoordinator(localPlayerId, state);

        _playerMappings = state.PlayerMappings;

        _actionCoordinator = coordinator;

        return true;
    }

    public ClientActionSubmissionResult SubmitAction(GameAction action)
    {
        if (!IsConnected)
        {
            return ClientActionSubmissionResult.Failure("The client is disconnected.");
        }

        if (!HasActiveGame)
        {
            return ClientActionSubmissionResult.Failure("There is no active game.");
        }

        return GetActionCoordinator().Submit(action);
    }

    public void ReceiveActionResponse(ActionResponse response)
    {
        if (!IsConnected || !HasActiveGame)
            return;

        GetActionCoordinator()
            .ReceiveResponse(response);
    }

    public void ReceiveCommittedAction(CommittedAction action)
    {
        if (!IsConnected || !HasActiveGame)
            return;

        GetActionCoordinator()
            .ReceiveCommittedAction(action);
    }

    #endregion

    #region State Synchronization

    public HistoryRequest CreateHistoryRequest()
    {
        EnsureConnected();

        return GetActionCoordinator()
            .CreateHistoryRequest();
    }

    public void ReceiveHistoryResponse(HistoryResponse response)
    {
        if (!IsConnected || !HasActiveGame)
            return;

        GetActionCoordinator()
            .ReceiveHistoryResponse(response);
    }

    public SnapshotRequest CreateSnapshotRequest()
    {
        EnsureConnected();

        return GetActionCoordinator()
            .CreateSnapshotRequest();
    }

    public void ReceiveSnapshotResponse(SnapshotResponse response)
    {
        if (!IsConnected || !HasActiveGame)
            return;

        GetActionCoordinator()
            .ReceiveSnapshotResponse(response);
    }

    #endregion

    #region Session Lifecycle

    public SessionLifecycleRequest CreateLifecycleRequest(SessionLifecycleCommand command)
    {
        EnsureConnected();

        if (!IsHost)
        {
            throw new InvalidOperationException("Only the host can change the session lifecycle.");
        }

        return GetActionCoordinator()
            .CreateLifecycleRequest(command);
    }

    public bool ReceiveLifecycleResult(SessionLifecycleResult result)
    {
        if (result is null)
            throw new ArgumentNullException(nameof(result));

        if (!result.IsSuccess || result.State is null)
            return false;

        return ReceiveLifecycleState(result.State);
    }

    public bool ReceiveLifecycleState(SessionLifecycleState state)
    {
        if (!IsConnected || !HasActiveGame)
            return false;

        var coordinator = GetActionCoordinator();

        if (!coordinator.ReceiveLifecycleState(state))
            return false;

        if (coordinator.IsSessionClosed)
        {
            ClearGame();
        }

        return true;
    }

    #endregion

    #region Connection and Reconnection

    public void NotifyDisconnected()
    {
        RetryGameConfigurationNegotiation();
        IsConnected = false;

        // Preserve lobby identity and game state.
        // They may be needed for reconnection.
    }

    public PlayerReconnectRequest CreateReconnectRequest()
    {
        if (IsConnected)
        {
            throw new InvalidOperationException("The client is already connected.");
        }

        if (LobbyId is not { } lobbyId || SessionId is not { } sessionId || LocalPlayerId is not { } playerId)
        {
            throw new InvalidOperationException("There is no previous game session to reconnect to.");
        }

        return new PlayerReconnectRequest(lobbyId, sessionId, playerId);
    }

    public bool ReceiveReconnectResult(ClientId newClientId, PlayerReconnectResult result)
    {
        if (result is null)
            throw new ArgumentNullException(nameof(result));

        if (newClientId.Value == Guid.Empty)
        {
            throw new ArgumentException("A client ID is required.", nameof(newClientId));
        }

        if (IsConnected || !result.IsSuccess)
            return false;

        if (result.PlayerId is not { } playerId || result.LobbyState is not { } lobbyState || result.GameState is not { } gameState)
        {
            return false;
        }

        if (lobbyState.LobbyId != gameState.LobbyId)
            return false;

        if (LobbyId is { } previousLobbyId && previousLobbyId != lobbyState.LobbyId)
        {
            return false;
        }

        if (LocalPlayerId is { } previousPlayerId && previousPlayerId != playerId)
        {
            return false;
        }

        if (SessionId is { } previousSessionId && previousSessionId != gameState.SessionId)
        {
            return false;
        }

        if (LifecycleVersion is { } previousVersion && gameState.LifecycleVersion < previousVersion)
        {
            return false;
        }

        var localPlayer = lobbyState.Players
            .FirstOrDefault(player => player.Id == playerId);

        if (localPlayer is null || localPlayer.Status != Lobbies.Players.LobbyPlayerStatus.Connected)
        {
            return false;
        }

        var lobbyCoordinator = new ClientLobbyCoordinator(playerId, lobbyState);

        var actionCoordinator = CreateActionCoordinator(playerId, gameState);

        // Commit only after both coordinators
        // have been constructed successfully.

        ClientId = newClientId;

        _lobbyCoordinator = lobbyCoordinator;

        _actionCoordinator = actionCoordinator;

        _playerMappings = gameState.PlayerMappings;

        IsConnected = true;

        return true;
    }

    public void NotifyHostClosed()
    {
        Reset();
    }

    public void Reset()
    {
        RetryGameConfigurationNegotiation();
        ClearGame();

        _lobbyCoordinator = null;

        _chatMessages.Clear();

        _lastChatSequence = 0;

        IsConnected = false;
    }

    #endregion

    #region Coordinator Helpers

    private ClientActionCoordinator CreateActionCoordinator(LobbyPlayerId localPlayerId, GameSessionState state)
    {
        var mappings = state.PlayerMappings;

        if (!mappings.Any(mapping => mapping.LobbyPlayerId == localPlayerId))
            throw new InvalidOperationException("The local player is not mapped to the game.");

        return ClientActionCoordinator.CreateWithSnapshotRestorer(
            state.SessionId,
            state.RoundId,
            localPlayerId,
            state.Snapshot,
            _restoreController,
            controller => _adapterFactory(controller, mappings),
            state.LifecycleVersion);
    }

    private void ClearGame()
    {
        _actionCoordinator = null;

        _playerMappings = Array.Empty<GamePlayerMapping>();
    }

    private ClientLobbyCoordinator GetLobbyCoordinator()
    {
        return _lobbyCoordinator ?? throw new InvalidOperationException("The client does not belong to a lobby.");
    }

    private ClientActionCoordinator GetActionCoordinator()
    {
        return _actionCoordinator ?? throw new InvalidOperationException("There is no active game session.");
    }

    private void EnsureConnected()
    {
        if (!IsConnected)
        {
            throw new InvalidOperationException("The client is disconnected.");
        }
    }

    #endregion

    #region Connection Identity and Lobby Communication

    public void AssignConnectionIdentity(ClientId clientId)
    {
        if (clientId == default)
        {
            throw new ArgumentException("A valid client ID is required.", nameof(clientId));
        }

        if (IsConnected)
        {
            throw new InvalidOperationException("The connection identity cannot be changed " + "while connected to a lobby.");
        }

        ClientId = clientId;
    }

    public LobbyCommandRequest CreateKickPlayerRequest(LobbyPlayerId targetPlayerId)
    {
        EnsureConnected();

        if (!IsHost)
        {
            throw new InvalidOperationException("Only the host can kick players.");
        }

        if (HasActiveGame)
        {
            throw new InvalidOperationException("Players cannot be kicked during an active game.");
        }

        if (targetPlayerId == LocalPlayerId)
        {
            throw new InvalidOperationException("The host cannot kick themselves.");
        }

        return new LobbyCommandRequest(LobbyId!.Value, LobbyCommand.KickPlayer, TargetPlayerId: targetPlayerId);
    }

    public LobbyChatRequest CreateChatRequest(string text)
    {
        EnsureConnected();

        if (HasActiveGame)
        {
            throw new InvalidOperationException("Lobby chat is unavailable during an active game.");
        }

        if (string.IsNullOrWhiteSpace(text) || text.Length > HostChatCoordinator.MaximumMessageLength)
        {
            throw new ArgumentException("Invalid chat message.", nameof(text));
        }

        return new LobbyChatRequest(LobbyId!.Value, text.Trim());
    }

    public bool ReceiveChatMessage(LobbyChatMessage message)
    {
        if (message is null)
            throw new ArgumentNullException(nameof(message));

        if (!IsConnected || !IsInLobby || HasActiveGame || message.LobbyId != LobbyId)
        {
            return false;
        }

        if (message.Sequence <= _lastChatSequence)
            return false;

        if (string.IsNullOrWhiteSpace(message.Text) || message.Text.Length > HostChatCoordinator.MaximumMessageLength)
        {
            return false;
        }

        _lastChatSequence = message.Sequence;

        _chatMessages.Add(message);

        if (_chatMessages.Count > MaximumStoredChatMessages)
        {
            _chatMessages.RemoveAt(0);
        }

        return true;
    }

    #endregion

}
