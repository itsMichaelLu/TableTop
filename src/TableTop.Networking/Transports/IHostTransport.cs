using System;
using System.Collections.Generic;
using TableTop.Multiplayer.Identifiers;

namespace TableTop.Networking.Transports;

public interface IHostTransport : IDisposable
{
    bool IsRunning { get; }

    int LocalPort { get; }

    int MaximumMessageSizeBytes { get; }

    IReadOnlyCollection<ClientId> ConnectedClients { get; }

    event Action<ClientId>? ClientConnected;

    event Action<ClientId, TransportDisconnectInfo>?
        ClientDisconnected;

    event Action<ClientId, ReadOnlyMemory<byte>, DeliveryMode>?
        MessageReceived;

    event Action<string>? TransportError;

    void Start(int port);

    void Stop();

    void Update();

    void Send(ClientId clientId, ReadOnlyMemory<byte> message, DeliveryMode deliveryMode = DeliveryMode.ReliableOrdered);

    void Disconnect(ClientId clientId);

    bool SupportsDeliveryMode(DeliveryMode deliveryMode);
}
