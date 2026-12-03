using System;
using System.Collections.Generic;
using System.Linq;
using global::LiteNetLib;
using TableTop.Multiplayer.Identifiers;
using TableTop.Networking.LiteNetLib.Configuration;
using TableTop.Networking.LiteNetLib.Internal;
using TableTop.Networking.Transports;

namespace TableTop.Networking.LiteNetLib;

public sealed class LiteNetLibHostTransport
    : IHostTransport
{
    private readonly LiteNetLibTransportOptions _options;

    private readonly EventBasedNetListener _listener;

    private readonly NetManager _manager;

    private readonly Dictionary<ClientId, NetPeer>
        _peersByClient = new();

    private readonly Dictionary<NetPeer, ClientId>
        _clientsByPeer = new();

    private readonly Queue<Action>
        _notifications = new();

    private bool _isDisposed;

    public bool IsRunning => _manager.IsRunning;

    public int LocalPort => IsRunning ? _manager.LocalPort : 0;

    public int MaximumMessageSizeBytes => _options.MaximumMessageSizeBytes;

    public IReadOnlyCollection<ClientId> ConnectedClients => _peersByClient.Keys.ToArray();

    public event Action<ClientId>? ClientConnected;

    public event Action<ClientId, TransportDisconnectInfo>?
        ClientDisconnected;

    public event Action<
        ClientId,
        ReadOnlyMemory<byte>,
        DeliveryMode>? MessageReceived;

    public event Action<string>? TransportError;

    public LiteNetLibHostTransport(LiteNetLibTransportOptions? options = null)
    {
        _options = options
            ?? new LiteNetLibTransportOptions();

        _options.Validate();

        _listener = new EventBasedNetListener();

        _manager = NetManagerFactory.Create(_listener, _options);

        _listener.ConnectionRequestEvent
            += OnConnectionRequest;

        _listener.PeerConnectedEvent
            += OnPeerConnected;

        _listener.PeerDisconnectedEvent
            += OnPeerDisconnected;

        _listener.NetworkReceiveEvent
            += OnNetworkReceive;

        _listener.NetworkErrorEvent
            += (endpoint, error) =>
            {
                var message = $"Network error at {endpoint}: {error}";

                _notifications.Enqueue(() => TransportError?.Invoke(message));
            };
    }

    #region Transport Operations

    public void Start(int port)
    {
        ThrowIfDisposed();

        if (port < 0 || port > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(port));
        }

        if (IsRunning)
        {
            throw new InvalidOperationException("The host transport is already running.");
        }

        if (!_manager.Start(port))
        {
            throw new InvalidOperationException($"Unable to start the host on port {port}.");
        }
    }

    public void Stop()
    {
        ThrowIfDisposed();

        StopInternal();
    }

    public void Update()
    {
        ThrowIfDisposed();

        if (IsRunning)
        {
            _manager.PollEvents();
        }

        while (_notifications.Count > 0)
        {
            var notification = _notifications.Dequeue();

            notification();
        }
    }

    public void Send(ClientId clientId, ReadOnlyMemory<byte> message, DeliveryMode deliveryMode = DeliveryMode.ReliableOrdered)
    {
        ThrowIfDisposed();

        if (!IsRunning)
        {
            throw new InvalidOperationException("The host transport is not running.");
        }

        if (!_peersByClient.TryGetValue(clientId, out var peer))
        {
            throw new InvalidOperationException("The client is not connected.");
        }

        TransportMessageValidator.ValidateOutgoing(message, MaximumMessageSizeBytes);

        var method =
            DeliveryModeMapper.ToLiteNetLib(deliveryMode);

        peer.Send(message.ToArray(), method);
    }

    public void Disconnect(ClientId clientId)
    {
        ThrowIfDisposed();

        if (!_peersByClient.TryGetValue(clientId, out var peer))
        {
            return;
        }

        RemovePeer(peer, "Disconnected by the host.");

        peer.Disconnect();
    }

    public bool SupportsDeliveryMode(DeliveryMode deliveryMode)
    {
        return DeliveryModeMapper.IsSupported(deliveryMode);
    }

    #endregion

    #region Peer and Message Events

    private void OnConnectionRequest(ConnectionRequest request)
    {
        if (_manager.ConnectedPeersCount
            >= _options.MaximumConnections)
        {
            request.Reject();

            return;
        }

        request.AcceptIfKey(_options.ConnectionKey);
    }

    private void OnPeerConnected(NetPeer peer)
    {
        if (_clientsByPeer.ContainsKey(peer))
            return;

        // Enforce the limit again in case multiple
        // requests were accepted before this callback.

        if (_peersByClient.Count
            >= _options.MaximumConnections)
        {
            peer.Disconnect();

            return;
        }

        var clientId = ClientId.New();

        _clientsByPeer.Add(peer, clientId);

        _peersByClient.Add(clientId, peer);

        _notifications.Enqueue(() => ClientConnected?.Invoke(clientId));
    }

    private void OnPeerDisconnected(NetPeer peer, DisconnectInfo info)
    {
        RemovePeer(peer, info.Reason.ToString());
    }

    private void OnNetworkReceive(NetPeer peer, NetPacketReader reader, byte channel, DeliveryMethod method)
    {
        if (!_clientsByPeer.TryGetValue(peer, out var clientId))
        {
            return;
        }

        if (!TransportMessageValidator.IsValidSize(reader.AvailableBytes, MaximumMessageSizeBytes))
        {
            RemovePeer(peer, "Invalid message size.");

            peer.Disconnect();

            return;
        }

        // Copy the data before LiteNetLib recycles
        // its internal packet reader.

        var message = reader.GetRemainingBytes();

        var deliveryMode =
            DeliveryModeMapper.FromLiteNetLib(method);

        _notifications.Enqueue(
            () =>
            {
                if (!_clientsByPeer.TryGetValue(peer, out var currentClientId) || currentClientId != clientId)
                {
                    return;
                }

                MessageReceived?.Invoke(clientId, message, deliveryMode);
            });
    }

    private void RemovePeer(NetPeer peer, string reason)
    {
        if (!_clientsByPeer.TryGetValue(peer, out var clientId))
        {
            return;
        }

        _clientsByPeer.Remove(peer);

        _peersByClient.Remove(clientId);

        var info = new TransportDisconnectInfo(reason);

        _notifications.Enqueue(() => ClientDisconnected?.Invoke(clientId, info));
    }

    #endregion

    #region Shutdown and Disposal

    private void StopInternal()
    {
        var peers = _clientsByPeer.Keys.ToArray();

        foreach (var peer in peers)
        {
            RemovePeer(peer, "The host transport stopped.");
        }

        if (_manager.IsRunning)
        {
            _manager.Stop();
        }

        _peersByClient.Clear();

        _clientsByPeer.Clear();
    }

    private void ThrowIfDisposed()
    {
        if (_isDisposed)
        {
            throw new ObjectDisposedException(nameof(LiteNetLibHostTransport));
        }
    }

    public void Dispose()
    {
        if (_isDisposed)
            return;

        StopInternal();

        _notifications.Clear();

        _isDisposed = true;
    }

    #endregion
}
