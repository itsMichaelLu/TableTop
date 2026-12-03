using System;

namespace TableTop.Networking.Transports;

public interface IClientTransport : IDisposable
{
    TransportConnectionState State { get; }

    int MaximumMessageSizeBytes { get; }

    event Action? Connected;

    event Action<TransportDisconnectInfo>? Disconnected;

    event Action<ReadOnlyMemory<byte>, DeliveryMode>?
        MessageReceived;

    event Action<string>? TransportError;

    void Connect(string address, int port);

    void Disconnect();

    void Update();

    void Send(ReadOnlyMemory<byte> message, DeliveryMode deliveryMode = DeliveryMode.ReliableOrdered);

    bool SupportsDeliveryMode(DeliveryMode deliveryMode);
}
