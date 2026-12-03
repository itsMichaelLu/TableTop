using System.Text;
using TableTop.Multiplayer.Identifiers;
using TableTop.Networking.LiteNetLib;
using TableTop.Networking.LiteNetLib.Configuration;
using TableTop.Networking.Tests.InMemory;
using TableTop.Networking.Transports;

using TableTop.Networking.Tests.Helpers;

namespace TableTop.Networking.Tests.Transports;

using static TableTop.Networking.Tests.Transports.TransportTests;

public sealed class LiteNetLibTransportTests
{
    [Fact]
    public void LiteNetLib_IncorrectConnectionKey_IsRejected()
    {
        using var host = new LiteNetLibHostTransport(new LiteNetLibTransportOptions
                {
                    ConnectionKey = "CorrectKey"
                });

        using var client = new LiteNetLibClientTransport(new LiteNetLibTransportOptions
                {
                    ConnectionKey = "IncorrectKey"
                });

        var connected = false;

        var disconnected = false;

        client.Connected += () => connected = true;

        client.Disconnected += _ => disconnected = true;

        host.Start(0);

        client.Connect("127.0.0.1",
            host.LocalPort);

        TestPolling.PumpUntil(() => { host.Update(); client.Update(); }, () => disconnected, 10000, "The connection was not rejected.");

        Assert.False(connected);

        Assert.Empty(host.ConnectedClients);

        Assert.Equal(TransportConnectionState.Disconnected, client.State);
    }

    [Fact]
    public void LiteNetLib_MultipleClients_HaveUniqueIds()
    {
        using var host = new LiteNetLibHostTransport();

        using var first = new LiteNetLibClientTransport();

        using var second = new LiteNetLibClientTransport();

        host.Start(0);

        first.Connect("127.0.0.1",
            host.LocalPort);

        second.Connect("127.0.0.1",
            host.LocalPort);

        TestPolling.PumpUntil(() => { host.Update(); first.Update(); second.Update(); }, () => host.ConnectedClients.Count == 2 && first.State == TransportConnectionState.Connected && second.State == TransportConnectionState.Connected, 10000, "Both clients did not connect.");

        var ids = host.ConnectedClients.ToArray();

        Assert.Equal(2, ids.Length);

        Assert.NotEqual(ids[0], ids[1]);
    }

    [Fact]
    public void LiteNetLib_Send_TargetsCorrectClient()
    {
        using var host = new LiteNetLibHostTransport();

        using var first = new LiteNetLibClientTransport();

        using var second = new LiteNetLibClientTransport();

        var firstMessages = new List<string>();

        var secondMessages = new List<string>();

        first.MessageReceived += (message, mode) =>
            {
                firstMessages.Add(Encoding.UTF8.GetString(message.Span));
            };

        second.MessageReceived += (message, mode) =>
            {
                secondMessages.Add(Encoding.UTF8.GetString(message.Span));
            };

        host.MessageReceived += (clientId, message, mode) =>
            {
                // Echo the message to its sender.

                host.Send(clientId, message);
            };

        host.Start(0);

        first.Connect("127.0.0.1",
            host.LocalPort);

        second.Connect("127.0.0.1",
            host.LocalPort);

        void PumpUntil(Func<bool> condition) => TestPolling.PumpUntil(() => { host.Update(); first.Update(); second.Update(); }, condition, 10000, "The expected event did not occur.");

        PumpUntil(() => host.ConnectedClients.Count == 2 && first.State
                    == TransportConnectionState.Connected && second.State
                    == TransportConnectionState.Connected);

        first.Send(Encoding.UTF8.GetBytes("First"));

        second.Send(Encoding.UTF8.GetBytes("Second"));

        PumpUntil(() => firstMessages.Count == 1 && secondMessages.Count == 1);

        Assert.Equal("First",
            Assert.Single(firstMessages));

        Assert.Equal("Second",
            Assert.Single(secondMessages));
    }

    [Fact]
    public void LiteNetLib_MaximumConnections_IsEnforced()
    {
        using var host = new LiteNetLibHostTransport(new LiteNetLibTransportOptions
                {
                    MaximumConnections = 1
                });

        using var first = new LiteNetLibClientTransport();

        using var second = new LiteNetLibClientTransport();

        host.Start(0);

        first.Connect("127.0.0.1",
            host.LocalPort);

        void PumpUntil(Func<bool> condition) => TestPolling.PumpUntil(() => { host.Update(); first.Update(); second.Update(); }, condition, 10000, "The expected event did not occur.");

        PumpUntil(() => first.State
                    == TransportConnectionState.Connected && host.ConnectedClients.Count == 1);

        var secondRejected = false;

        second.Disconnected += _ => secondRejected = true;

        second.Connect("127.0.0.1",
            host.LocalPort);

        PumpUntil(() => secondRejected);

        Assert.Single(host.ConnectedClients);

        Assert.Equal(TransportConnectionState.Connected, first.State);

        Assert.Equal(TransportConnectionState.Disconnected, second.State);
    }

    [Fact]
    public void LiteNetLib_OversizedIncomingMessage_DisconnectsSender()
    {
        using var host = new LiteNetLibHostTransport(new LiteNetLibTransportOptions
                {
                    MaximumMessageSizeBytes = 128
                });

        using var client = new LiteNetLibClientTransport(new LiteNetLibTransportOptions
                {
                    MaximumMessageSizeBytes = 1024
                });

        var receivedCount = 0;

        var disconnected = false;

        host.MessageReceived += (_, _, _) => receivedCount++;

        host.ClientDisconnected += (_, _) => disconnected = true;

        host.Start(0);

        client.Connect("127.0.0.1",
            host.LocalPort);

        void PumpUntil(Func<bool> condition) => TestPolling.PumpUntil(() => { host.Update(); client.Update(); }, condition, 10000, "The expected event did not occur.");

        PumpUntil(() => client.State
                    == TransportConnectionState.Connected && host.ConnectedClients.Count == 1);

        client.Send(new byte[256]);

        PumpUntil(() => disconnected);

        Assert.Equal(0, receivedCount);

        Assert.Empty(host.ConnectedClients);
    }

    [Fact]
    public void LiteNetLib_ReliableUnordered_DeliversAllMessages()
    {
        using var context = new TransportTestContext(TransportKind.LiteNetLib);

        context.Connect();

        const int messageCount = 50;

        for (var i = 0; i < messageCount; i++)
        {
            context.Client.Send(BitConverter.GetBytes(i), DeliveryMode.ReliableUnordered);
        }

        context.PumpUntil(() => context.HostMessages.Count
                == messageCount);

        var received = context.HostMessages.Select(message => BitConverter.ToInt32(message.Message.Span)).OrderBy(value => value)
            .ToArray();

        Assert.Equal(Enumerable.Range(0, messageCount), received);

        Assert.All(context.HostMessages, message => Assert.Equal(DeliveryMode.ReliableUnordered, message.Mode));
    }
    [Fact]
    public void LiteNetLib_OversizedIncomingHostMessage_DisconnectsClient()
    {
        using var host = new LiteNetLibHostTransport(new LiteNetLibTransportOptions { MaximumMessageSizeBytes = 1024 });
        using var client = new LiteNetLibClientTransport(new LiteNetLibTransportOptions { MaximumMessageSizeBytes = 128 });
        var received = 0;
        var disconnected = false;
        client.MessageReceived += (_, _) => received++;
        client.Disconnected += _ => disconnected = true;
        void Pump() { host.Update(); client.Update(); }
        host.Start(0);
        client.Connect("127.0.0.1", host.LocalPort);
        TestPolling.PumpUntil(Pump, () => client.State == TransportConnectionState.Connected && host.ConnectedClients.Count == 1,
            10000, "Connection failed.");
        host.Send(host.ConnectedClients.Single(), new byte[256]);
        TestPolling.PumpUntil(Pump, () => disconnected, 10000, "Client did not disconnect.");
        Assert.Equal(0, received);
        Assert.Equal(TransportConnectionState.Disconnected, client.State);
    }

    [Fact]
    public void LiteNetLib_InvalidOptions_AreRejected()
    {
        var options = new LiteNetLibTransportOptions { MaximumMessageSizeBytes = 0 };
        Assert.Throws<ArgumentOutOfRangeException>(() => new LiteNetLibHostTransport(options));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LiteNetLibClientTransport(options));
    }
}
