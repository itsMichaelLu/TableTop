using TableTop.Multiplayer.Identifiers;
using TableTop.Networking.Transports;

namespace TableTop.Networking.Tests.InMemory;

internal sealed class InMemoryTransportPair
{
    private readonly Queue<Action>
        _hostEvents = new();

    private readonly Queue<Action>
        _clientEvents = new();

    private ClientId? _clientId;

    private long _connectionGeneration;

    public IHostTransport Host { get; }

    public IClientTransport Client { get; }

    public InMemoryTransportPair(int maximumMessageSizeBytes = 4 * 1024 * 1024)
    {
        if (maximumMessageSizeBytes < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumMessageSizeBytes));
        }

        Host = new HostTransport(this, maximumMessageSizeBytes);

        Client = new ClientTransport(this, maximumMessageSizeBytes);
    }

    private static void Drain(Queue<Action> queue)
    {
        while (queue.Count > 0)
        {
            queue.Dequeue()();
        }
    }

    private static void ValidateMessage(ReadOnlyMemory<byte> message, int maximumSize)
    {
        if (message.IsEmpty || message.Length > maximumSize)
        {
            throw new ArgumentException("Invalid message size.",
                nameof(message));
        }
    }

    private static void ValidateDeliveryMode(DeliveryMode mode)
    {
        if (!Enum.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode));
        }
    }

    private void DisconnectPair(string reason)
    {
        if (_clientId is not { } clientId)
            return;

        _clientId = null;

        var host = (HostTransport)Host;

        var client = (ClientTransport)Client;

        client.SetDisconnected();

        var info = new TransportDisconnectInfo(reason);

        _hostEvents.Enqueue(() => host.RaiseDisconnected(clientId, info));

        var generation = _connectionGeneration;
        _clientEvents.Enqueue(() =>
        {
            if (generation == _connectionGeneration)
                client.RaiseDisconnected(info);
        });
    }

    #region Host Transport

    private sealed class HostTransport
        : IHostTransport
    {
        private readonly InMemoryTransportPair _pair;

        private bool _disposed;

        public bool IsRunning
        { get; private set; }

        public int LocalPort
        { get; private set; }

        public int MaximumMessageSizeBytes
        { get; }

        public IReadOnlyCollection<ClientId>
            ConnectedClients => _pair._clientId is { } id
                ? new[] { id }
                : Array.Empty<ClientId>();

        public event Action<ClientId>?
            ClientConnected;

        public event Action<ClientId, TransportDisconnectInfo>?
            ClientDisconnected;

        public event Action<ClientId, ReadOnlyMemory<byte>, DeliveryMode>?
            MessageReceived;

        public event Action<string>? TransportError
        {
            add { }
            remove { }
        }

        public HostTransport(InMemoryTransportPair pair, int maximumSize)
        {
            _pair = pair;

            MaximumMessageSizeBytes = maximumSize;
        }

        public void Start(int port)
        {
            ThrowIfDisposed();

            if (port < 0 || port > 65535)
            {
                throw new ArgumentOutOfRangeException(nameof(port));
            }

            if (IsRunning)
            {
                throw new InvalidOperationException("The host is already running.");
            }

            LocalPort = port == 0
                ? 6767
                : port;

            IsRunning = true;
        }

        public void Stop()
        {
            ThrowIfDisposed();

            _pair.DisconnectPair("The host stopped.");

            IsRunning = false;

            LocalPort = 0;
        }

        public void Update()
        {
            ThrowIfDisposed();

            Drain(_pair._hostEvents);
        }

        public void Send(ClientId clientId, ReadOnlyMemory<byte> message, DeliveryMode deliveryMode = DeliveryMode.ReliableOrdered)
        {
            ThrowIfDisposed();

            if (!IsRunning || _pair._clientId != clientId)
            {
                throw new InvalidOperationException("The client is not connected.");
            }

            ValidateMessage(message, MaximumMessageSizeBytes);

            ValidateDeliveryMode(deliveryMode);

            var copy = message.ToArray();

            var client = (ClientTransport)_pair.Client;

            _pair._clientEvents.Enqueue(() =>
                {
                    if (_pair._clientId == clientId && client.State == TransportConnectionState.Connected)
                        client.RaiseMessage(copy, deliveryMode);
                });
        }

        public void Disconnect(ClientId clientId)
        {
            ThrowIfDisposed();

            if (_pair._clientId == clientId)
            {
                _pair.DisconnectPair("Disconnected by the host.");
            }
        }

        public bool SupportsDeliveryMode(DeliveryMode mode)
        {
            return Enum.IsDefined(mode);
        }

        internal void RaiseConnected(ClientId clientId)
        {
            ClientConnected?.Invoke(clientId);
        }

        internal void RaiseDisconnected(ClientId clientId, TransportDisconnectInfo info)
        {
            ClientDisconnected?.Invoke(clientId, info);
        }

        internal void RaiseMessage(ClientId clientId, ReadOnlyMemory<byte> message, DeliveryMode mode)
        {
            MessageReceived?.Invoke(clientId, message, mode);
        }

        private void ThrowIfDisposed()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            Stop();

            _pair._hostEvents.Clear();

            _disposed = true;
        }
    }

    #endregion

    #region Client Transport

    private sealed class ClientTransport
        : IClientTransport
    {
        private readonly InMemoryTransportPair _pair;

        private bool _disposed;

        public TransportConnectionState State
        { get; private set; } = TransportConnectionState.Disconnected;

        public int MaximumMessageSizeBytes
        { get; }

        public event Action? Connected;

        public event Action<TransportDisconnectInfo>?
            Disconnected;

        public event Action<ReadOnlyMemory<byte>, DeliveryMode>? MessageReceived;

        public event Action<string>? TransportError
        {
            add { }
            remove { }
        }

        public ClientTransport(InMemoryTransportPair pair, int maximumSize)
        {
            _pair = pair;

            MaximumMessageSizeBytes = maximumSize;
        }

        public void Connect(string address, int port)
        {
            ThrowIfDisposed();

            if (string.IsNullOrWhiteSpace(address))
            {
                throw new ArgumentException("An address is required.",
                    nameof(address));
            }

            if (port < 1 || port > 65535)
            {
                throw new ArgumentOutOfRangeException(nameof(port));
            }

            if (State
                != TransportConnectionState.Disconnected)
            {
                throw new InvalidOperationException("The client is already connected.");
            }

            var generation = ++_pair._connectionGeneration;
            State = TransportConnectionState.Connecting;

            if (!_pair.Host.IsRunning || _pair.Host.LocalPort != port)
            {
                _pair._clientEvents.Enqueue(() =>
                    {
                        if (generation != _pair._connectionGeneration || State != TransportConnectionState.Connecting)
                            return;
                        SetDisconnected();

                        RaiseDisconnected(new TransportDisconnectInfo("Connection rejected."));
                    });

                return;
            }

            var clientId = ClientId.New();

            _pair._clientId = clientId;

            var host = (HostTransport)_pair.Host;

            _pair._hostEvents.Enqueue(() =>
                {
                    if (_pair._clientId == clientId)
                        host.RaiseConnected(clientId);
                });

            _pair._clientEvents.Enqueue(() =>
                {
                    if (_pair._clientId != clientId)
                        return;

                    State = TransportConnectionState.Connected;

                    Connected?.Invoke();
                });
        }

        public void Disconnect()
        {
            ThrowIfDisposed();

            if (_pair._clientId is not null)
            {
                _pair.DisconnectPair("Disconnected by the client.");
            }
            else if (State
                != TransportConnectionState.Disconnected)
            {
                SetDisconnected();
            }
        }

        public void Update()
        {
            ThrowIfDisposed();

            Drain(_pair._clientEvents);
        }

        public void Send(ReadOnlyMemory<byte> message, DeliveryMode deliveryMode = DeliveryMode.ReliableOrdered)
        {
            ThrowIfDisposed();

            if (State
                    != TransportConnectionState.Connected || _pair._clientId is not { } clientId)
            {
                throw new InvalidOperationException("The client is not connected.");
            }

            ValidateMessage(message, MaximumMessageSizeBytes);

            ValidateDeliveryMode(deliveryMode);

            var copy = message.ToArray();

            var host = (HostTransport)_pair.Host;

            _pair._hostEvents.Enqueue(() =>
                {
                    if (_pair._clientId == clientId)
                        host.RaiseMessage(clientId, copy, deliveryMode);
                });
        }

        public bool SupportsDeliveryMode(DeliveryMode mode)
        {
            return Enum.IsDefined(mode);
        }

        internal void SetDisconnected()
        {
            State = TransportConnectionState.Disconnected;
        }

        internal void RaiseDisconnected(TransportDisconnectInfo info)
        {
            Disconnected?.Invoke(info);
        }

        internal void RaiseMessage(ReadOnlyMemory<byte> message, DeliveryMode mode)
        {
            MessageReceived?.Invoke(message, mode);
        }

        private void ThrowIfDisposed()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            Disconnect();

            _pair._clientEvents.Clear();

            _disposed = true;
        }
    }
    #endregion
}
