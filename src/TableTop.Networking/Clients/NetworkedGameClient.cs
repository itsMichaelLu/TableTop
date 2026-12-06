using System;
using System.Diagnostics;
using System.Text.Json;
using TableTop.Core.Actions;
using TableTop.Multiplayer.Actions;
using TableTop.Multiplayer.Clients;
using TableTop.Multiplayer.Connections;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Sessions;
using TableTop.Multiplayer.Synchronization;
using TableTop.Networking.Messages;
using TableTop.Networking.Routing;
using TableTop.Networking.Serialization;
using TableTop.Networking.Transports;

namespace TableTop.Networking.Clients;

public sealed class NetworkedGameClient : IDisposable
{
    private enum SynchronizationRequest
    {
        None,

        History,

        Snapshot
    }

    private readonly Stopwatch _pendingActionTimer = new();

    public TimeSpan ActionResponseTimeout { get; }

    private readonly MultiplayerClient _client;

    private readonly MultiplayerMessageSerializer
        _serializer;

    private readonly IClientTransport _transport;

    private readonly ClientMessageRouter _router;

    private readonly Stopwatch
        _synchronizationTimer = new();

    private readonly Stopwatch
        _admissionTimer = new();

    private object? _admissionRequest;

    private ClientId? _connectionClientId;

    private SynchronizationRequest
        _pendingSynchronization;

    private bool _isDisposed;

    private bool _isUpdating;

    private bool _hostClosed;

    private int _synchronizationAttempts;

    public int MaximumSynchronizationAttempts { get; }

    public MultiplayerClient Client => _client;

    public TransportConnectionState TransportState => _transport.State;

    public ClientId? ConnectionClientId => _connectionClientId;

    public bool IsConnected
        => _transport.State
            == TransportConnectionState.Connected
            && _client.IsConnected;

    public bool IsJoining => _admissionRequest is not null;

    public string? LastErrorMessage
    {
        get;
        private set;
    }

    public TimeSpan SynchronizationTimeout
    {
        get;
    }

    public TimeSpan AdmissionTimeout
    {
        get;
    }

    public event Action? JoinedLobby;

    public event Action? Reconnected;

    public event Action<string>? NetworkError;

    public event Action<TransportDisconnectInfo>?
        Disconnected;

    public event Action? HostClosed;

    public event Action<string>? Kicked;

    public ReconnectSlotsResult? ReconnectSlots
    {
        get;
        private set;
    }

    public bool IsDiscoveringReconnectSlots => _admissionRequest is ReconnectSlotsRequest;

    public event Action<ReconnectSlotsResult>? ReconnectSlotsReceived;

    public NetworkedGameClient(
        MultiplayerClient client,
        MultiplayerMessageSerializer serializer,
        IClientTransport transport,
        TimeSpan? synchronizationTimeout = null,
        TimeSpan? admissionTimeout = null,
        TimeSpan? actionResponseTimeout = null,
        int maximumSynchronizationAttempts = 3)
    {
        _client = client
            ?? throw new ArgumentNullException(nameof(client));

        _serializer = serializer
            ?? throw new ArgumentNullException(nameof(serializer));

        _transport = transport
            ?? throw new ArgumentNullException(nameof(transport));

        if (_serializer.MaximumMessageSizeBytes
            > _transport.MaximumMessageSizeBytes)
        {
            throw new ArgumentException(
                "The serializer message size limit exceeds " +
                "the transport message size limit.",
                nameof(serializer));
        }

        if (maximumSynchronizationAttempts < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumSynchronizationAttempts));
        }

        MaximumSynchronizationAttempts = maximumSynchronizationAttempts;

        SynchronizationTimeout =
            synchronizationTimeout
                ?? TimeSpan.FromSeconds(5);

        AdmissionTimeout =
            admissionTimeout
                ?? TimeSpan.FromSeconds(15);

        ActionResponseTimeout =
            actionResponseTimeout
                ?? TimeSpan.FromSeconds(10);

        if (SynchronizationTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(synchronizationTimeout));
        }

        if (AdmissionTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(admissionTimeout));
        }

        if (ActionResponseTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(actionResponseTimeout));
        }

        _router = new ClientMessageRouter(_client);

        _transport.Connected
            += OnTransportConnected;

        _transport.Disconnected
            += OnTransportDisconnected;

        _transport.MessageReceived
            += OnMessageReceived;

        _transport.TransportError
            += OnTransportError;
    }

    #region Connection and Admission

    public void Join(string address, int port, string displayName, string? password = null)
    {
        ThrowIfDisposed();

        if (string.IsNullOrWhiteSpace(displayName))
        {
            throw new ArgumentException("A display name is required.", nameof(displayName));
        }

        EnsureCanConnect();

        if (_client.IsInLobby)
        {
            throw new InvalidOperationException("Reset the existing lobby state before joining " + "a new lobby.");
        }

        BeginConnection(address, port, new JoinRequest(displayName, password));
    }

    public void Reconnect(string address, int port, string? password = null)
    {
        ThrowIfDisposed();

        EnsureCanConnect();

        var request = _client.CreateReconnectRequest()
            with
        {
            Password = password
        };

        BeginConnection(address, port, request);
    }

    public void Reconnect(string address, int port, PlayerReconnectRequest request)
    {
        ThrowIfDisposed();

        if (request is null)
        {
            throw new ArgumentNullException(nameof(request));
        }

        EnsureCanConnect();

        BeginConnection(address, port, request);
    }

    private void BeginConnection(string address, int port, object admissionRequest)
    {
        LastErrorMessage = null;

        _hostClosed = false;

        _connectionClientId = null;

        _admissionRequest = admissionRequest;

        _admissionTimer.Restart();

        _pendingActionTimer.Reset();

        ClearSynchronizationRequest();

        try
        {
            _transport.Connect(address, port);
        }
        catch
        {
            _admissionRequest = null;

            _admissionTimer.Reset();

            throw;
        }
    }

    #endregion

    #region Update and Action Submission

    public void Update()
    {
        ThrowIfDisposed();

        if (_isUpdating)
        {
            throw new InvalidOperationException("Client updates cannot be reentrant.");
        }

        _isUpdating = true;

        try
        {
            _transport.Update();

            if (_admissionRequest is not null
                && _admissionTimer.Elapsed
                    >= AdmissionTimeout)
            {
                FailConnection("The connection handshake timed out.");

                return;
            }

            if (IsConnected)
            {
                ProcessPendingAction();
            }

            if (IsConnected)
            {
                if (_client.CreateNextGameConfigurationRequest() is { } configurationRequest)
                    SendInternal(configurationRequest);

                ProcessSynchronization();
            }
        }
        finally
        {
            _isUpdating = false;
        }
    }

    public void Send(object message)
    {
        ThrowIfDisposed();

        if (!IsConnected)
        {
            throw new InvalidOperationException("The client has not joined a lobby.");
        }

        SendInternal(message);
    }

    public ClientActionSubmissionResult SubmitAction(GameAction action)
    {
        ThrowIfDisposed();

        if (!IsConnected)
        {
            return ClientActionSubmissionResult.Failure("The client is not connected.");
        }

        var result = _client.SubmitAction(action);

        if (!result.IsSuccess)
            return result;

        try
        {
            SendInternal(result.Request!);
            _pendingActionTimer.Restart();
        }
        catch (Exception exception)
            when (exception is JsonException
                || exception is ArgumentException
                || exception is InvalidOperationException)
        {
            // The client has already predicted this action.
            // Disconnect rather than continue with a pending
            // action that may never receive a response.

            FailConnection($"Unable to submit action: {exception.Message}");

            return ClientActionSubmissionResult.Failure("The action could not be transmitted.");
        }

        return result;
    }

    #endregion

    #region Slot Discovery and Reconnection

    public void ReconnectToSlot(string address, int port, PlayerSlotId slotId, string? password = null)
    {
        ThrowIfDisposed();

        EnsureCanConnect();

        if (ReconnectSlots is not
            {
                IsSuccess: true,
                SessionId: { } sessionId
            } result)
        {
            throw new InvalidOperationException("Discover reconnectable slots first.");
        }

        ReconnectablePlayerSlot? selectedSlot = null;

        foreach (var slot in result.Slots)
        {
            if (slot.SlotId == slotId)
            {
                selectedSlot = slot;

                break;
            }
        }

        if (selectedSlot is null)
        {
            throw new ArgumentException("The selected slot is not available.", nameof(slotId));
        }

        if (_client.IsInLobby
            && (_client.LobbyId != result.LobbyId
                || _client.SessionId != sessionId
                || _client.LocalPlayerId != selectedSlot.PlayerId))
        {
            _client.Reset();
        }

        var request = new PlayerReconnectRequest(result.LobbyId, sessionId, selectedSlot.PlayerId, password);

        Reconnect(address, port, request);
    }

    private void SendInternal(object message)
    {
        var bytes = _serializer.Serialize(message);

        _transport.Send(bytes, DeliveryMode.ReliableOrdered);
    }

    public void DiscoverReconnectSlots(string address, int port, Guid lobbyId, string? password = null)
    {
        ThrowIfDisposed();

        EnsureCanConnect();

        if (lobbyId == Guid.Empty)
        {
            throw new ArgumentException("A lobby ID is required.", nameof(lobbyId));
        }

        ReconnectSlots = null;

        BeginConnection(address, port, new ReconnectSlotsRequest(lobbyId, password));
    }

    #endregion

    #region Message and Admission Handling

    private void OnTransportConnected()
    {
        // Wait for ConnectionAcceptedMessage.
        //
        // A transport connection alone does not mean
        // that we have joined a lobby.
    }

    private void OnMessageReceived(ReadOnlyMemory<byte> bytes, DeliveryMode deliveryMode)
    {
        if (_transport.State != TransportConnectionState.Connected)
            return;

        if (deliveryMode != DeliveryMode.ReliableOrdered)
        {
            FailConnection("Invalid protocol delivery mode.");
            return;
        }

        object message;

        try
        {
            message = _serializer.Deserialize(bytes);
        }
        catch (JsonException exception)
        {
            FailConnection($"Invalid host message: {exception.Message}");
            return;
        }

        if (message is ConnectionAcceptedMessage accepted)
        {
            ReceiveConnectionAccepted(accepted);
            return;
        }

        if (_connectionClientId is not { } clientId)
        {
            FailConnection("A message was received before the handshake.");
            return;
        }

        if (message is HostClosedMessage closed)
        {
            ReceiveHostClosed(clientId, closed);

            return;
        }

        if (_admissionRequest is not null)
        {
            ReceiveAdmissionResult(clientId, message);

            return;
        }

        if (!IsConnected)
            return;

        if (message is PlayerKickedMessage kicked)
        {
            _router.Route(clientId, kicked);

            LastErrorMessage = kicked.Reason;

            Disconnect();

            Kicked?.Invoke(kicked.Reason);

            return;
        }

        // Admission responses are only valid during
        // the admission handshake.

        if (message is PlayerJoinResult
            or PlayerReconnectResult)
        {
            FailConnection("Unexpected admission response.");
            return;
        }

        var handled =
            _router.Route(clientId, message);

        if (message is HistoryResponse
            or SnapshotResponse
            or SessionLifecycleState
            or SessionLifecycleResult
            or GameStartedMessage
            or GameStartResult)
        {
            _pendingSynchronization = SynchronizationRequest.None;

            _synchronizationTimer.Reset();

            if (_client.IsSynchronized
                || !_client.HasActiveGame)
            {
                _synchronizationAttempts = 0;
            }
        }

        if (!handled
            && _router.LastErrorMessage is { } error)
        {
            LastErrorMessage = error;
        }

        if (!_client.IsInLobby)
        {
            // A successful leave command removes
            // the client from the lobby.

            Disconnect();
        }
    }

    private void ReceiveConnectionAccepted(ConnectionAcceptedMessage message)
    {
        if (_connectionClientId is not null
            || _admissionRequest is null
            || message.ClientId == default)
        {
            FailConnection("Invalid connection handshake.");

            return;
        }

        _connectionClientId = message.ClientId;

        if (_admissionRequest is JoinRequest)
        {
            _client.AssignConnectionIdentity(message.ClientId);
        }

        SendInternal(_admissionRequest);
    }

    private void ReceiveAdmissionResult(ClientId clientId, object message)
    {
        if (message is ProtocolErrorMessage error)
        {
            FailConnection(error.ErrorMessage);

            return;
        }

        if (_admissionRequest is ReconnectSlotsRequest slotsRequest)
        {
            ReceiveReconnectSlotsResult(slotsRequest, message);
            return;
        }

        var isJoin = _admissionRequest is JoinRequest;

        var isReconnect = _admissionRequest is PlayerReconnectRequest;

        if ((isJoin && message is not PlayerJoinResult)
            || (isReconnect
                && message is not PlayerReconnectResult))
        {
            FailConnection("Unexpected connection admission response.");

            return;
        }

        if (_admissionRequest
                is PlayerReconnectRequest request
            && message
                is PlayerReconnectResult
            {
                IsSuccess: true
            } result)
        {
            if (result.PlayerId != request.PlayerId
                || result.GameState?.SessionId
                    != request.SessionId
                || result.LobbyState?.LobbyId
                    != request.LobbyId)
            {
                FailConnection("The reconnection identity does not match.");

                return;
            }
        }

        var success =
            _router.Route(clientId, message);

        _admissionRequest = null;

        _admissionTimer.Reset();

        if (!success)
        {
            FailConnection(_router.LastErrorMessage ?? "The host rejected the connection.");

            return;
        }

        ReconnectSlots = null;

        if (isJoin)
        {
            JoinedLobby?.Invoke();
        }
        else
        {
            Reconnected?.Invoke();
        }
    }

    private void ReceiveReconnectSlotsResult(ReconnectSlotsRequest slotsRequest, object message)
    {
        if (message is not ReconnectSlotsResult slotsResult)
        {
            FailConnection("Unexpected reconnection slot response.");

            return;
        }

        if (slotsResult.LobbyId != slotsRequest.LobbyId)
        {
            FailConnection("The reconnection lobby identity does not match.");

            return;
        }

        if (slotsResult.IsSuccess
            && (slotsResult.SessionId is null
                || slotsResult.SessionId == Guid.Empty
                || slotsResult.Slots is null))
        {
            FailConnection("The reconnection slot response is invalid.");

            return;
        }

        ReconnectSlots = slotsResult;

        LastErrorMessage = slotsResult.ErrorMessage;

        Disconnect();

        ReconnectSlotsReceived?.Invoke(slotsResult);

        return;
    }

    #endregion

    #region Action Timeout and Synchronization

    private void ProcessPendingAction()
    {
        if (!_client.HasPendingAction)
        {
            _pendingActionTimer.Reset();

            return;
        }

        if (!_pendingActionTimer.IsRunning)
        {
            _pendingActionTimer.Start();
        }

        if (_pendingActionTimer.Elapsed
            >= ActionResponseTimeout)
        {
            FailConnection("The host did not confirm the pending action.");
        }
    }

    private void ProcessSynchronization()
    {
        if (!_client.HasActiveGame
            || _client.IsSynchronized)
        {
            ClearSynchronizationRequest();

            return;
        }

        if (_pendingSynchronization
            != SynchronizationRequest.None)
        {
            if (_synchronizationTimer.Elapsed
                < SynchronizationTimeout)
            {
                return;
            }

            _pendingSynchronization = SynchronizationRequest.None;

            _synchronizationTimer.Reset();
        }

        if (!_client.RequiresSnapshot
            && !_client.RequiresHistory)
        {
            return;
        }

        if (_synchronizationAttempts
            >= MaximumSynchronizationAttempts)
        {
            FailConnection("Unable to synchronize with the host.");

            return;
        }

        try
        {
            if (_client.RequiresSnapshot)
            {
                SendInternal(_client.CreateSnapshotRequest());

                _pendingSynchronization = SynchronizationRequest.Snapshot;
            }
            else
            {
                SendInternal(_client.CreateHistoryRequest());

                _pendingSynchronization = SynchronizationRequest.History;
            }

            _synchronizationAttempts++;

            _synchronizationTimer.Restart();
        }
        catch (Exception exception)
            when (exception is JsonException
                || exception is ArgumentException
                || exception is InvalidOperationException)
        {
            FailConnection($"Synchronization failed: {exception.Message}");
        }
    }

    private void ClearSynchronizationRequest()
    {
        _pendingSynchronization = SynchronizationRequest.None;

        _synchronizationAttempts = 0;

        _synchronizationTimer.Reset();
    }
    #endregion

    #region Disconnection and Disposal

    private void ReceiveHostClosed(ClientId clientId, HostClosedMessage message)
    {
        _hostClosed = true;

        LastErrorMessage = message.Reason;

        _router.Route(clientId, message);

        Disconnect();

        HostClosed?.Invoke();
    }

    private void OnTransportDisconnected(TransportDisconnectInfo info)
    {

        ClearConnectionState();

        if (!_hostClosed)
        {
            _router.NotifyDisconnected();
        }

        Disconnected?.Invoke(info);
    }

    private void OnTransportError(string error)
    {
        LastErrorMessage = error;

        NetworkError?.Invoke(error);
    }

    private void FailConnection(string reason)
    {
        LastErrorMessage = reason;

        NetworkError?.Invoke(reason);

        Disconnect();
    }

    public void Disconnect()
    {
        ThrowIfDisposed();

        ClearConnectionState();

        if (!_hostClosed)
        {
            _client.NotifyDisconnected();
        }

        _transport.Disconnect();
    }

    public void Reset()
    {
        ThrowIfDisposed();

        if (_transport.State
            != TransportConnectionState.Disconnected)
        {
            throw new InvalidOperationException("Disconnect before resetting the client.");
        }

        _client.Reset();

        ClearConnectionState();

        ReconnectSlots = null;

        LastErrorMessage = null;

        _hostClosed = false;

    }

    private void ClearConnectionState()
    {
        _admissionRequest = null;
        _admissionTimer.Reset();
        _pendingActionTimer.Reset();
        _connectionClientId = null;
        ClearSynchronizationRequest();
    }

    private void EnsureCanConnect()
    {
        if (_transport.State
                != TransportConnectionState.Disconnected
            || _client.IsConnected
            || _admissionRequest is not null)
        {
            throw new InvalidOperationException("The client is already connected or connecting.");
        }
    }

    private void ThrowIfDisposed()
    {
        if (_isDisposed)
        {
            throw new ObjectDisposedException(nameof(NetworkedGameClient));
        }
    }

    public void Dispose()
    {
        if (_isDisposed)
            return;

        try
        {
            Disconnect();
        }
        finally
        {
            _transport.Connected
                -= OnTransportConnected;

            _transport.Disconnected
                -= OnTransportDisconnected;

            _transport.MessageReceived
                -= OnMessageReceived;

            _transport.TransportError
                -= OnTransportError;

            _transport.Dispose();

            _isDisposed = true;
        }
    }

    #endregion
}
