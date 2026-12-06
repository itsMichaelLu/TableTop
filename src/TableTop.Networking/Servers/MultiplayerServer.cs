using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using TableTop.Core;
using TableTop.Multiplayer.Lobbies;
using TableTop.Multiplayer.Lobbies.Configuration;
using TableTop.Multiplayer.Clients;
using TableTop.Multiplayer.Connections;
using TableTop.Multiplayer.Hosting;
using TableTop.Multiplayer.Identifiers;
using TableTop.Multiplayer.Lobbies.Commands;
using TableTop.Networking.Messages;
using TableTop.Networking.Routing;
using TableTop.Networking.Serialization;
using TableTop.Networking.Transports;

namespace TableTop.Networking.Servers;

public sealed class MultiplayerServer : IDisposable
{
    private readonly MultiplayerHost _host;

    private readonly MultiplayerClient _localClient;

    private readonly HostMessageRouter _hostRouter;

    private readonly ClientMessageRouter _localRouter;

    private readonly MultiplayerMessageSerializer _serializer;

    private readonly IHostTransport _transport;

    private readonly HashSet<ClientId>
        _remoteConnections = new();

    private readonly HashSet<ClientId>
        _lobbyMembers = new();

    private readonly Queue<object>
        _localRequests = new();

    private bool _isDisposed;

    private bool _hasStarted;

    private bool _isUpdating;

    private bool _isStopping;

    private readonly Stopwatch _shutdownTimer = new();

    private TimeSpan _shutdownTimeout;

    private readonly Dictionary<ClientId, long>
    _pendingAdmissions = new();

    private readonly Stopwatch _clock = Stopwatch.StartNew();

    public TimeSpan AdmissionTimeout { get; }

    public bool IsStopping => _isStopping;

    public event Action? Stopped;

    public MultiplayerHost Host => _host;

    public MultiplayerClient LocalClient => _localClient;

    public bool IsRunning => _transport.IsRunning && !_host.IsClosed;

    public int LocalPort => _transport.LocalPort;

    public IReadOnlyCollection<ClientId>
        RemoteConnections => _remoteConnections.ToArray();

    public IReadOnlyCollection<ClientId>
        LobbyMembers => _lobbyMembers.ToArray();

    public event Action<string>? NetworkError;

    public event Action<ClientId>? RemoteClientConnected;

    public event Action<ClientId, TransportDisconnectInfo>?
        RemoteClientDisconnected;

    public MultiplayerServer(
        MultiplayerHost host,
        MultiplayerClient localClient,
        MultiplayerMessageSerializer serializer,
        IHostTransport transport,
        TimeSpan? admissionTimeout = null)
    {
        _host = host
            ?? throw new ArgumentNullException(nameof(host));

        _localClient = localClient
            ?? throw new ArgumentNullException(nameof(localClient));

        _serializer = serializer
            ?? throw new ArgumentNullException(nameof(serializer));

        _transport = transport
            ?? throw new ArgumentNullException(nameof(transport));

        if (_host.HostClientId
            != _localClient.ClientId)
        {
            throw new ArgumentException("The local client must use the host client ID.", nameof(localClient));
        }

        if (_serializer.MaximumMessageSizeBytes
            > _transport.MaximumMessageSizeBytes)
        {
            throw new ArgumentException(
                "The serializer message size limit exceeds " +
                "the transport message size limit.",
                nameof(serializer));
        }

        _hostRouter = new HostMessageRouter(_host);

        _localRouter = new ClientMessageRouter(_localClient);

        AdmissionTimeout = admissionTimeout ?? TimeSpan.FromSeconds(15);

        if (AdmissionTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(admissionTimeout));
        }

        _transport.ClientConnected += OnClientConnected;

        _transport.ClientDisconnected += OnClientDisconnected;

        _transport.MessageReceived += OnMessageReceived;

        _transport.TransportError += OnTransportError;
    }

    #region Server Operation

    public void Start(int port)
    {
        ThrowIfDisposed();

        if (_hasStarted || _host.IsClosed)
        {
            throw new InvalidOperationException("This multiplayer server cannot be restarted.");
        }

        if (_localClient.IsInLobby)
        {
            throw new InvalidOperationException("The local client is already in a lobby.");
        }

        _transport.Start(port);

        try
        {
            _localClient.EnterLobby(_host.HostPlayerId, _host.CaptureLobbyState());

            _lobbyMembers.Add(_host.HostClientId);

            _hasStarted = true;
        }
        catch
        {
            _transport.Stop();

            throw;
        }
    }

    public void Update()
    {
        ThrowIfDisposed();

        if (_isUpdating)
        {
            throw new InvalidOperationException("Server updates cannot be reentrant.");
        }

        _isUpdating = true;

        try
        {
            _transport.Update();

            if (_isStopping)
            {
                ProcessShutdown();

                return;
            }

            if (!IsRunning)
                return;

            ProcessAdmissionTimeouts();

            while (_localRequests.Count > 0
                && IsRunning)
            {
                var message = _localRequests.Dequeue();

                ProcessRequest(_host.HostClientId, message);
            }

            if (_localClient.CreateNextGameConfigurationRequest() is { } configurationRequest)
                SendLocal(configurationRequest);

            ProcessLocalSynchronization();
        }
        finally
        {
            _isUpdating = false;
        }
    }

    /// <summary>Changes host-controlled gameplay settings on the server's polling thread, between Update calls.</summary>
    public void UpdateGameSettings(IEnumerable<PlayerSlotDefinition> slots, LobbyGameConfiguration configuration,
        LobbyPlayerSelection? selection, Func<Lobby, GameController> controllerFactory)
    {
        ThrowIfDisposed();
        if (!IsRunning || _isStopping || _isUpdating)
            throw new InvalidOperationException("Game settings can only change on a running server between updates.");

        var state = _host.UpdateGameSettings(slots, configuration, selection, controllerFactory);
        Broadcast(new LobbyStateMessage(state));
    }

    public void SendLocal(object message)
    {
        ThrowIfDisposed();

        if (!IsRunning)
        {
            throw new InvalidOperationException("The multiplayer server is not running.");
        }

        if (message is null)
        {
            throw new ArgumentNullException(nameof(message));
        }

        // Round-trip the message so that local and
        // remote requests use the same serialization
        // and validation pipeline.

        var bytes = _serializer.Serialize(message);

        var decoded = _serializer.Deserialize(bytes);

        _localRequests.Enqueue(decoded);
    }

    public void DisconnectRemoteClient(ClientId clientId)
    {
        ThrowIfDisposed();

        if (!_remoteConnections.Contains(clientId))
            return;

        _transport.Disconnect(clientId);
    }

    #endregion

    #region Graceful Shutdown

    public void BeginStop(TimeSpan? timeout = null)
    {
        ThrowIfDisposed();

        if (!_hasStarted
            || !_transport.IsRunning
            || _isStopping)
        {
            return;
        }

        var shutdownTimeout = timeout ?? TimeSpan.FromSeconds(2);

        if (shutdownTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout));
        }

        _shutdownTimeout = shutdownTimeout;

        _isStopping = true;

        _shutdownTimer.Restart();

        CloseHost();

        ProcessShutdown();
    }

    private void CloseHost()
    {
        if (!_host.IsClosed)
        {
            var outgoing =
                _hostRouter.Disconnect(_host.HostClientId);

            Dispatch(outgoing);
        }

        _localClient.NotifyHostClosed();

        _localRequests.Clear();
    }

    private void ProcessShutdown()
    {
        if (!_isStopping)
            return;

        if (_remoteConnections.Count == 0
            || _shutdownTimer.Elapsed >= _shutdownTimeout)
        {
            CompleteStop();
        }
    }

    private void CompleteStop()
    {
        _localRequests.Clear();

        _lobbyMembers.Clear();

        _playerIdsByClient.Clear();

        _remoteConnections.Clear();

        _pendingAdmissions.Clear();

        _transport.Stop();

        _isStopping = false;

        _shutdownTimer.Reset();

        Stopped?.Invoke();
    }

    #endregion

    #region Connection and Admission

    private void OnClientConnected(ClientId clientId)
    {
        if (!IsRunning)
        {
            _transport.Disconnect(clientId);

            return;
        }

        if (!_remoteConnections.Add(clientId))
            return;

        _pendingAdmissions[clientId] = _clock.ElapsedMilliseconds;

        if (!TrySendRemote(clientId, new ConnectionAcceptedMessage(clientId)))
        {
            return;
        }

        RemoteClientConnected?.Invoke(clientId);
    }

    private void OnClientDisconnected(ClientId clientId, TransportDisconnectInfo info)
    {
        if (!_remoteConnections.Remove(clientId))
            return;

        _pendingAdmissions.Remove(clientId);

        var wasLobbyMember = _lobbyMembers.Remove(clientId);

        _playerIdsByClient.Remove(clientId);

        if (wasLobbyMember && !_host.IsClosed)
        {
            var outgoing = _hostRouter.Disconnect(clientId);

            Dispatch(outgoing);
        }

        RemoteClientDisconnected?.Invoke(clientId, info);
    }

    private void OnMessageReceived(ClientId clientId, ReadOnlyMemory<byte> bytes, DeliveryMode deliveryMode)
    {
        if (!IsRunning
            || !_remoteConnections.Contains(clientId)
            || !_transport.ConnectedClients.Contains(clientId))
        {
            return;
        }

        if (deliveryMode
            != DeliveryMode.ReliableOrdered)
        {
            RejectConnection(clientId, "Invalid protocol delivery mode.");

            return;
        }

        object message;

        try
        {
            message = _serializer.Deserialize(bytes);
        }
        catch (JsonException exception)
        {
            RejectConnection(clientId, $"Invalid network message: {exception.Message}");

            return;
        }

        ProcessRequest(clientId, message);
    }

    private void ProcessRequest(ClientId clientId, object message)
    {
        var isMember = _lobbyMembers.Contains(clientId);

        var isAdmissionRequest =
            message is JoinRequest
                or PlayerReconnectRequest
                or ReconnectSlotsRequest;

        if (!isMember && !isAdmissionRequest)
        {
            SendToClient(clientId, new ProtocolErrorMessage("Join or reconnect before sending requests."));

            return;
        }

        if (isMember && isAdmissionRequest)
        {
            SendToClient(clientId, new ProtocolErrorMessage("The client is already a lobby member."));

            return;
        }

        var outgoing =
            _hostRouter.Route(clientId, message);

        UpdateMembership(clientId, outgoing);

        Dispatch(outgoing);
    }

    private void UpdateMembership(ClientId senderId, IReadOnlyList<OutgoingMessage> outgoing)
    {
        foreach (var dispatch in outgoing)
        {
            if (dispatch.Audience
                    != MessageAudience.Client
                || dispatch.ClientId != senderId)
            {
                continue;
            }

            switch (dispatch.Message)
            {
                case PlayerJoinResult { IsSuccess: true, PlayerId: { } joinedPlayerId }:
                    RegisterLobbyMember(senderId, joinedPlayerId);
                    break;

                case PlayerReconnectResult { IsSuccess: true, PlayerId: { } reconnectedPlayerId }:
                    RegisterLobbyMember(senderId, reconnectedPlayerId);
                    break;

                case LobbyCommandResult
                {
                    IsSuccess: true,
                    State: { } state
                }:

                    var remainingPlayers = new HashSet<LobbyPlayerId>(state.Players.Select(player => player.Id));

                    var removedClients = _playerIdsByClient
                        .Where(entry =>
                            entry.Key != _host.HostClientId
                            && !remainingPlayers.Contains(entry.Value))
                        .Select(entry => entry.Key)
                        .ToArray();

                    foreach (var removedClientId in removedClients)
                    {
                        _lobbyMembers.Remove(removedClientId);

                        _playerIdsByClient.Remove(removedClientId);

                        _pendingAdmissions[removedClientId] = _clock.ElapsedMilliseconds;

                        if (removedClientId != senderId)
                        {
                            SendToClient(removedClientId, new PlayerKickedMessage("You were removed from the lobby by the host."));
                        }
                    }

                    break;
            }
        }
    }

    private void ProcessAdmissionTimeouts()
    {
        var now = _clock.ElapsedMilliseconds;

        var expiredConnections = _pendingAdmissions
            .Where(entry =>
                now - entry.Value
                    >= AdmissionTimeout.TotalMilliseconds)
            .Select(entry => entry.Key)
            .ToArray();

        foreach (var clientId in expiredConnections)
        {
            _pendingAdmissions.Remove(clientId);

            RejectConnection(clientId, "The client admission request timed out.");
        }
    }

    private readonly Dictionary<ClientId, LobbyPlayerId>
        _playerIdsByClient = new();

    #endregion

    #region Message Distribution

    private void Dispatch(IReadOnlyList<OutgoingMessage> outgoing)
    {
        foreach (var dispatch in outgoing)
        {
            switch (dispatch.Audience)
            {
                case MessageAudience.Client:

                    if (dispatch.ClientId is { } recipient)
                    {
                        SendToClient(recipient, dispatch.Message);
                    }

                    break;

                case MessageAudience.AllClients:

                    Broadcast(dispatch.Message);

                    break;

                case MessageAudience.AllExceptClient:

                    Broadcast(dispatch.Message, dispatch.ClientId);

                    break;

                default:

                    throw new InvalidOperationException("Unsupported message audience.");
            }
        }
    }

    private void RegisterLobbyMember(ClientId clientId, LobbyPlayerId playerId)
    {
        _lobbyMembers.Add(clientId);
        _pendingAdmissions.Remove(clientId);
        _playerIdsByClient[clientId] = playerId;
    }

    private void Broadcast(object message, ClientId? excludedClientId = null)
    {
        var recipients = _lobbyMembers.ToArray();
        byte[]? bytes = null;
        byte[] GetBytes() => bytes ??= _serializer.Serialize(message);

        foreach (var clientId in recipients)
        {
            if (clientId == excludedClientId)
                continue;

            SendSerializedToClient(clientId, GetBytes);
        }
    }

    private void SendToClient(ClientId clientId, object message)
    {
        SendSerializedToClient(clientId, () => _serializer.Serialize(message));
    }

    private void SendSerializedToClient(ClientId clientId, Func<byte[]> getBytes)
    {
        if (clientId == _host.HostClientId)
        {
            var decoded = _serializer.Deserialize(getBytes());
            _localRouter.Route(clientId, decoded);
            return;
        }

        TrySendSerializedRemote(clientId, getBytes);
    }

    private bool TrySendRemote(ClientId clientId, object message)
    {
        return TrySendSerializedRemote(clientId, () => _serializer.Serialize(message));
    }

    private bool TrySendSerializedRemote(ClientId clientId, Func<byte[]> getBytes)
    {
        if (!_remoteConnections.Contains(clientId))
            return false;

        if (!_transport.ConnectedClients.Contains(clientId))
            return false;

        try
        {
            var bytes = getBytes();

            _transport.Send(clientId, bytes, DeliveryMode.ReliableOrdered);

            return true;
        }
        catch (Exception exception)
            when (exception is JsonException
                || exception is ArgumentException
                || exception is InvalidOperationException)
        {
            RejectConnection(clientId, $"Unable to send message: {exception.Message}");

            return false;
        }
    }

    #endregion

    #region Synchronization and Disposal

    private void ProcessLocalSynchronization()
    {
        if (!_localClient.IsConnected
            || !_localClient.HasActiveGame)
        {
            return;
        }

        if (_localClient.RequiresSnapshot)
        {
            SendLocal(_localClient.CreateSnapshotRequest());
        }
        else if (_localClient.RequiresHistory)
        {
            SendLocal(_localClient.CreateHistoryRequest());
        }
    }

    private void RejectConnection(ClientId clientId, string reason)
    {
        NetworkError?.Invoke(reason);

        _transport.Disconnect(clientId);
    }

    private void OnTransportError(string error)
    {
        NetworkError?.Invoke(error);
    }

    public void Stop()
    {
        ThrowIfDisposed();

        if (!_hasStarted || !_transport.IsRunning)
            return;

        CloseHost();

        CompleteStop();
    }

    private void ThrowIfDisposed()
    {
        if (_isDisposed)
        {
            throw new ObjectDisposedException(nameof(MultiplayerServer));
        }
    }

    public void Dispose()
    {
        if (_isDisposed)
            return;

        try
        {
            Stop();
        }
        finally
        {
            _transport.ClientConnected
                -= OnClientConnected;

            _transport.ClientDisconnected
                -= OnClientDisconnected;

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
