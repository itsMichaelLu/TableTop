using System.Text;
using TableTop.Multiplayer.Identifiers;
using TableTop.Networking.LiteNetLib;
using TableTop.Networking.LiteNetLib.Configuration;
using TableTop.Networking.Tests.InMemory;
using TableTop.Networking.Transports;

using TableTop.Networking.Tests.Transports;

namespace TableTop.Networking.Tests.Helpers;

internal sealed class TransportTestContext
    : IDisposable
{
    public IHostTransport Host { get; }

    public IClientTransport Client { get; }

    public ClientId? ConnectedClientId
    { get; private set; }

    public List<ClientId> HostConnections
    { get; } = [];

    public List<ClientId> HostDisconnections
    { get; } = [];

    public List<TransportDisconnectInfo>
        ClientDisconnections
    { get; } = [];

    public List<(ClientId ClientId, ReadOnlyMemory<byte> Message, DeliveryMode Mode)> HostMessages
    { get; } = [];

    public List<(ReadOnlyMemory<byte> Message, DeliveryMode Mode)> ClientMessages
    { get; } = [];

    public int ClientConnectionCount
    { get; private set; }

    public TransportTestContext(TransportTests.TransportKind kind, int maximumMessageSizeBytes = 4 * 1024 * 1024)
    {
        switch (kind)
        {
            case TransportTests.TransportKind.InMemory:

                var pair = new InMemoryTransportPair(maximumMessageSizeBytes);

                Host = pair.Host;

                Client = pair.Client;

                break;

            case TransportTests.TransportKind.LiteNetLib:

                var options = new LiteNetLibTransportOptions
                    {
                        MaximumMessageSizeBytes = maximumMessageSizeBytes
                    };

                Host = new LiteNetLibHostTransport(options);

                Client = new LiteNetLibClientTransport(options);

                break;

            default:

                throw new ArgumentOutOfRangeException(nameof(kind));
        }

        Host.ClientConnected += clientId =>
        {
            ConnectedClientId = clientId;

            HostConnections.Add(clientId);
        };

        Host.ClientDisconnected += (clientId, info) =>
            {
                HostDisconnections.Add(clientId);
            };

        Client.Connected += () =>
        {
            ClientConnectionCount++;
        };

        Client.Disconnected += info =>
        {
            ClientDisconnections.Add(info);
        };

        Host.MessageReceived += (clientId, message, mode) =>
            {
                HostMessages.Add((clientId, message, mode));
            };

        Client.MessageReceived += (message, mode) =>
            {
                ClientMessages.Add((message, mode));
            };
    }

    public void Connect()
    {
        if (!Host.IsRunning)
        {
            // Let the operating system choose
            // an available port.

            Host.Start(0);
        }

        Client.Connect("127.0.0.1",
            Host.LocalPort);

        PumpUntil(() => Client.State
                    == TransportConnectionState.Connected && Host.ConnectedClients.Count == 1 && ConnectedClientId is not null);
    }

    public void Pump()
    {
        Host.Update();

        Client.Update();
    }

    public void PumpUntil(Func<bool> condition, int timeoutMilliseconds = 10000)
    {
        TestPolling.PumpUntil(Pump, condition, timeoutMilliseconds, "The expected transport event did not occur.");
    }

    public void Dispose()
    {
        Client.Dispose();

        Host.Dispose();
    }
}
