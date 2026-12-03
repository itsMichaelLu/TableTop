using System;
using System.Collections.Generic;
using global::LiteNetLib;
using TableTop.Networking.LiteNetLib.Configuration;
using TableTop.Networking.LiteNetLib.Internal;
using TableTop.Networking.Transports;

namespace TableTop.Networking.LiteNetLib;

public sealed class LiteNetLibClientTransport
    : IClientTransport
{
    private readonly LiteNetLibTransportOptions _options;

    private readonly EventBasedNetListener _listener;

    private readonly NetManager _manager;

    private long _connectionGeneration;

    private readonly Queue<Action>
        _notifications = new();

    private NetPeer? _peer;

    private bool _isDisposed;

    public TransportConnectionState State
    {
        get;
        private set;
    } = TransportConnectionState.Disconnected;

    public int MaximumMessageSizeBytes => _options.MaximumMessageSizeBytes;

    public event Action? Connected;

    public event Action<TransportDisconnectInfo>?
        Disconnected;

    public event Action<
        ReadOnlyMemory<byte>,
        DeliveryMode>? MessageReceived;

    public event Action<string>? TransportError;

    public LiteNetLibClientTransport(LiteNetLibTransportOptions? options = null)
    {
        _options = options
            ?? new LiteNetLibTransportOptions();

        _options.Validate();

        _listener = new EventBasedNetListener();

        _manager = NetManagerFactory.Create(_listener, _options);

        _listener.PeerConnectedEvent
            += OnPeerConnected;

        _listener.PeerDisconnectedEvent
            += OnPeerDisconnected;

        _listener.NetworkReceiveEvent
            += OnNetworkReceive;

        _listener.ConnectionRequestEvent
            += request => request.Reject();

        _listener.NetworkErrorEvent
            += (endpoint, error) =>
            {
                var message = $"Network error at {endpoint}: {error}";

                _notifications.Enqueue(() => TransportError?.Invoke(message));
            };
    }

    #region Connection and Transmission

    public void Connect(string address, int port)
    {
        ThrowIfDisposed();

        if (string.IsNullOrWhiteSpace(address))
        {
            throw new ArgumentException("A remote address is required.", nameof(address));
        }

        if (port < 1 || port > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(port));
        }

        if (State != TransportConnectionState.Disconnected)
        {
            throw new InvalidOperationException("The client is already connected or connecting.");
        }

        _connectionGeneration++;

        if (!_manager.IsRunning && !_manager.Start())
        {
            throw new InvalidOperationException("Unable to start the client transport.");
        }

        State = TransportConnectionState.Connecting;

        try
        {
            _peer = _manager.Connect(address, port, _options.ConnectionKey);

            if (_peer is null)
            {
                throw new InvalidOperationException("Unable to initiate the connection.");
            }
        }
        catch
        {
            _peer = null;

            State = TransportConnectionState.Disconnected;

            _manager.Stop();

            throw;
        }
    }

    public void Disconnect()
    {
        ThrowIfDisposed();

        if (State
            == TransportConnectionState.Disconnected)
        {
            return;
        }

        if (State
            == TransportConnectionState.Disconnecting)
        {
            return;
        }

        State = TransportConnectionState.Disconnecting;

        var peer = _peer;

        CompleteDisconnect("Disconnected by the local client.");

        peer?.Disconnect();
    }

    public void Update()
    {
        ThrowIfDisposed();

        if (_manager.IsRunning)
        {
            _manager.PollEvents();
        }

        while (_notifications.Count > 0)
        {
            var notification = _notifications.Dequeue();

            notification();
        }
    }

    public void Send(ReadOnlyMemory<byte> message, DeliveryMode deliveryMode = DeliveryMode.ReliableOrdered)
    {
        ThrowIfDisposed();

        if (State
                != TransportConnectionState.Connected
            || _peer is null)
        {
            throw new InvalidOperationException("The client is not connected.");
        }

        TransportMessageValidator.ValidateOutgoing(message, MaximumMessageSizeBytes);

        var method =
            DeliveryModeMapper.ToLiteNetLib(deliveryMode);

        _peer.Send(message.ToArray(), method);
    }

    public bool SupportsDeliveryMode(DeliveryMode deliveryMode)
    {
        return DeliveryModeMapper.IsSupported(deliveryMode);
    }

    #endregion

    #region Transport Events

    private void OnPeerConnected(NetPeer peer)
    {
        if (!ReferenceEquals(peer, _peer)
            || State
                != TransportConnectionState.Connecting)
        {
            peer.Disconnect();

            return;
        }

        State = TransportConnectionState.Connected;

        var generation = _connectionGeneration;

        _notifications.Enqueue(
            () =>
            {
                if (generation != _connectionGeneration
                    || State != TransportConnectionState.Connected
                    || !ReferenceEquals(peer, _peer))
                {
                    return;
                }

                Connected?.Invoke();
            });
    }

    private void OnPeerDisconnected(NetPeer peer, DisconnectInfo info)
    {
        if (!ReferenceEquals(peer, _peer))
            return;

        CompleteDisconnect(info.Reason.ToString());
    }

    private void OnNetworkReceive(NetPeer peer, NetPacketReader reader, byte channel, DeliveryMethod method)
    {
        if (!ReferenceEquals(peer, _peer)
            || State
                != TransportConnectionState.Connected)
        {
            return;
        }

        if (!TransportMessageValidator.IsValidSize(reader.AvailableBytes, MaximumMessageSizeBytes))
        {
            CompleteDisconnect("Invalid message size.");

            peer.Disconnect();

            return;
        }

        var message = reader.GetRemainingBytes();

        var deliveryMode =
            DeliveryModeMapper.FromLiteNetLib(method);

        var generation = _connectionGeneration;

        _notifications.Enqueue(
            () =>
            {
                if (generation != _connectionGeneration
                    || State != TransportConnectionState.Connected
                    || !ReferenceEquals(peer, _peer))
                {
                    return;
                }

                MessageReceived?.Invoke(message, deliveryMode);
            });
    }

    private void CompleteDisconnect(string reason)
    {
        if (State
            == TransportConnectionState.Disconnected)
        {
            return;
        }

        _peer = null;

        State = TransportConnectionState.Disconnected;

        var info = new TransportDisconnectInfo(reason);

        var generation = _connectionGeneration;

        _notifications.Enqueue(
            () =>
            {
                if (generation != _connectionGeneration)
                    return;

                Disconnected?.Invoke(info);
            });
    }

    #endregion

    #region Disposal

    private void ThrowIfDisposed()
    {
        if (_isDisposed)
        {
            throw new ObjectDisposedException(nameof(LiteNetLibClientTransport));
        }
    }

    public void Dispose()
    {
        if (_isDisposed)
            return;

        if (_manager.IsRunning)
        {
            _manager.Stop();
        }

        _peer = null;

        State = TransportConnectionState.Disconnected;

        _notifications.Clear();

        _isDisposed = true;
    }

    #endregion
}
